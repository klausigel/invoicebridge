// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

record FolderSetting(string Path);

sealed partial class Review
{
    internal string? TestFolderFile { get; set; }
    string FolderFile => TestFolderFile ?? Path.Combine(Path.GetDirectoryName(SettingsPath)!, "output.json");
    string? folderError;
    internal string StandardOutput = DefaultOutput;
    LocalProfile? displayed;
    Guid revision;

    internal void LoadOutput()
    {
        try
        {
            if (!File.Exists(FolderFile)) return;
            var stored = JsonSerializer.Deserialize<FolderSetting>(File.ReadAllBytes(FolderFile));
            StandardOutput = Output = LocalFolder(stored?.Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        {
            folderError = "Der gespeicherte Ausgabeordner ist nicht verfügbar. Bitte in den Einstellungen neu festlegen.";
        }
    }

    static string LocalFolder(string? value)
    {
        var path = value?.Trim().Trim('"');
        if (string.IsNullOrEmpty(path) || !Regex.IsMatch(path, @"^[A-Za-z]:[\\/]") ||
            new DriveInfo(path[..1]).DriveType != DriveType.Fixed || !Directory.Exists(path))
            throw new InvalidDataException("Bitte den vollständigen Pfad eines vorhandenen lokalen Ordners eingeben.");
        return Path.GetFullPath(path);
    }

    static void CheckWritable(string folder)
    {
        var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        using var probe = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        probe.WriteByte(0);
    }

    internal IResult RememberFolder(FolderSetting data)
    {
        if (TestMode) throw new InvalidDataException("Im Testmodus gesperrt.");
        if (data.Path == DefaultOutput) Directory.CreateDirectory(DefaultOutput);
        var path = LocalFolder(data.Path);
        CheckWritable(path);
        Directory.CreateDirectory(Path.GetDirectoryName(FolderFile)!);
        var temp = FolderFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new FolderSetting(path)));
            File.Move(temp, FolderFile, true);
        }
        finally { File.Delete(temp); }
        StandardOutput = Output = path;
        folderError = null;
        return Results.Json(new { folder = path });
    }

    internal IResult Settings()
    {
        displayed = TestMode ? null : LocalProfile.Load(SettingsPath);
        revision = Guid.NewGuid();
        var tools = new List<string>();
        try
        {
            var t = Pipeline.Tools();
            foreach (var (name, file) in new[] { ("Java",t.Java), ("Ghostscript",t.Ghostscript),
                ("ICC",t.IccProfile), ("Mustang",t.Mustang), ("veraPDF",t.VeraPdf) })
                if (!File.Exists(file)) tools.Add(name);
        }
        catch (InvalidDataException) { tools.Add("Werkzeugordner"); }
        return Results.Json(new { revision, profile = displayed, folder = StandardOutput, defaultFolder = DefaultOutput,
            folderError, missing = tools, version = typeof(Review).Assembly.GetName().Version!.ToString(3) });
    }

    internal IResult SaveSettings(ProfileInput data)
    {
        if (TestMode || revision == Guid.Empty || data.Id != revision)
            throw new InvalidDataException("Bitte Einstellungen erneut öffnen.");
        var tax = displayed?.TaxId ?? data.TaxId?.Trim() ?? "";
        if (documents.Values.Any(s => s.TaxId != tax))
            throw new InvalidDataException("Steuernummer passt nicht zu den ausgewählten Rechnungen.");
        var edited = new LocalProfile(data.Name.Trim(), data.Street.Trim(), data.Zip.Trim(), data.City.Trim(),
            tax, Regex.Replace(data.Iban, @"\s", "").ToUpperInvariant(), data.Bic?.Trim().ToUpperInvariant() ?? "");
        var next = displayed == null ? edited.Create(SettingsPath) : edited.Update(SettingsPath, displayed.Validate(displayed.TaxId));
        displayed = edited;
        if (documents.Count > 0) { seller = next; configured = true; verifiedTaxId = tax; }
        return Results.Json(new { next.Name, taxId = tax, preset = new { next.Street, next.Zip, next.City, next.Account.Iban, next.Account.Bic } });
    }
}
