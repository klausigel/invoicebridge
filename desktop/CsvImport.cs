// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

record CsvMatch(string Path, ICsvInvoice Invoice);

sealed partial class Review
{
    readonly Dictionary<Guid, CsvMatch> matches = new();
    string SourceFile => Path.Combine(Path.GetDirectoryName(FolderFile)!, "source.json");

    internal string SourceFolder()
    {
        try
        {
            if (File.Exists(SourceFile))
                return JsonSerializer.Deserialize<FolderSetting>(File.ReadAllBytes(SourceFile))?.Path ?? "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return "";
    }

    static void CheckSourceDirectory(string path)
    {
        var folder = new DirectoryInfo(path);
        if (!folder.Exists)
            throw new InvalidDataException("PDF-Ordner nicht erreichbar. Bitte Pfad, Netzwerk und Leserechte prüfen.");
        // A dedicated share can be the source. Never scan an entire drive or its administrative share.
        if (folder.Parent == null && (!path.StartsWith(@"\\", StringComparison.Ordinal) ||
            Regex.IsMatch(path, @"^\\\\[^\\]+\\[A-Za-z]\$\\?$")))
            throw new InvalidDataException("Bitte einen Rechnungsordner statt eines ganzen Laufwerks wählen.");
        for (var dir = folder; dir != null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Bitte einen Rechnungsordner ohne Verknüpfungen wählen.");
        // Listing must work, even for an empty folder. No write probe on the source.
        using var entries = folder.EnumerateFileSystemInfos().GetEnumerator();
        entries.MoveNext();
    }

    static async Task<string> SourcePath(string? value, bool choosing = false)
    {
        try { return await CheckFolder(FolderPath(value), FolderUse.Source, choosing); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { throw new InvalidDataException("PDF-Ordner nicht lesbar. Bitte Netzwerk und Leserechte prüfen."); }
    }

    internal async Task<IResult> SaveSource(FolderSetting data)
    {
        var path = await SourcePath(data.Path, choosing: true);
        Directory.CreateDirectory(Path.GetDirectoryName(SourceFile)!);
        var tmp = SourceFile + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(new FolderSetting(path)));
            File.Move(tmp, SourceFile, true);
        }
        finally { File.Delete(tmp); }
        return Results.Json(new { path });
    }

    internal static Task<IResult> Browse()
    {
        var done = new TaskCompletionSource<IResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var dialog = new FolderBrowserDialog { Description = "Ordner mit den Originalrechnungen auswählen",
                    UseDescriptionForTitle = true, ShowNewFolderButton = false };
                using var owner = new Form { TopMost = true, ShowInTaskbar = false, Opacity = 0 };
                owner.Show();
                done.SetResult(Results.Json(new { path = dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : "" }));
            }
            catch { done.SetException(new InvalidDataException("Bitte den Ordnerpfad aus dem Explorer einfügen.")); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    // Only the header is read during lookup. Re-open the selected original through
    // the same invoice, profile and letterhead checks used for manual uploads.
    static byte[]? ReadOriginal(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 1048576) return null;
        // Avoid individual PDF seek operations over SMB.
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal Task<IResult> Match(Selection selection, HttpRequest request)
    {
        if (!matches.Remove(selection.Id, out var match))
            throw new InvalidDataException("Bitte CSV erneut auswählen.");
        return Read(request, true, match);
    }

    internal async Task<IResult> Import(HttpRequest request)
    {
        Reset();
        if (request.ContentLength is not (> 0 and <= 1048576)) throw new InvalidDataException("Bitte eine CSV bis 1 MiB auswählen.");
        using var input = new MemoryStream();
        await request.Body.CopyToAsync(input, request.HttpContext.RequestAborted);
        var invoices = Format.ParseCsv(input.ToArray());
        var source = SourceFolder();
        if (string.IsNullOrWhiteSpace(source))
            throw new InvalidDataException("Bitte den Ordner mit den Original-PDFs festlegen.");
        var folder = await SourcePath(source);
        var found = invoices.Select(x => x.Number).Distinct().ToDictionary(n => n, _ => new List<string>());
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseInsensitive };
        int count = 0, skipped = 0;
        using var scan = CancellationTokenSource.CreateLinkedTokenSource(request.HttpContext.RequestAborted);
        var token = scan.Token;
        var stall = TimeSpan.FromSeconds(30);
        scan.CancelAfter(stall);
        void Search()
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.pdf", options))
            {
                token.ThrowIfCancellationRequested();
                scan.CancelAfter(stall);
                if (++count > 5000) throw new InvalidDataException("Mehr als 5.000 PDFs. Bitte einen kleineren Rechnungsordner wählen.");
                string? number;
                try
                {
                    var bytes = ReadOriginal(file);
                    number = bytes == null ? null : Format.ReadNumber(bytes);
                }
                catch (Exception e) when (e is not IOException and not UnauthorizedAccessException and not OutOfMemoryException)
                { skipped++; continue; }
                if (number != null && found.TryGetValue(number, out var paths)) paths.Add(file);
            }
        }
        // Only publish matches from a complete scan. A blocked SMB call can outlive the request.
        try { await Task.Run(Search, token).WaitAsync(token); }
        catch (OperationCanceledException) when (!request.HttpContext.RequestAborted.IsCancellationRequested)
        { throw new InvalidDataException("Die PDF-Suche antwortet nicht. Bitte Netzwerk prüfen und die CSV erneut auswählen."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { throw new InvalidDataException("Rechnungsordner nicht vollständig lesbar. Bitte Netzwerk und Leserechte prüfen."); }
        var entries = invoices.Select(x =>
        {
            var paths = found[x.Number];
            var id = Guid.NewGuid();
            var error = invoices.Count(y => y.Number == x.Number) != 1 ? "Nummer mehrfach in der CSV. Bitte Export korrigieren." :
                paths.Count == 0 ? "Kein passendes Original gefunden. Bitte PDF-Ordner prüfen." :
                paths.Count > 1 ? "Mehrere Originale mit dieser Nummer gefunden. Bitte Ordner eingrenzen." : "";
            if (error == "") matches.Add(id, new(paths.Single(), x));
            return new { id, x.Number, error };
        }).ToArray();
        return Results.Json(new { entries, skipped });
    }
}
