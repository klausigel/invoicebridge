// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Kig.InvoiceBridge;
using Bridge = Kig.InvoiceBridge.Program;

record ProfileInput(Guid Id, string Name, string Street, string Zip, string City, string Iban, string? Bic, string? TaxId = null);
record Selection(Guid Id);
record Destination(Guid Id, string Path);

sealed partial class Review
{
    readonly Dictionary<Guid, Invoice> documents = new();
    readonly Dictionary<string, Guid> numbers = new();
    readonly HashSet<string> conflicts = new();

    internal IResult Reset()
    {
        matches.Clear();
        documents.Clear();
        numbers.Clear();
        conflicts.Clear();
        return Results.NoContent();
    }
    Seller? seller;
    string? verifiedTaxId;
    static readonly string DefaultOutput = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
#if HASSFA_ACCEPTANCE
        "InvoiceBridge-Hassfa-Abnahme",
#elif HASSFA_INTERNAL
        "InvoiceBridge-Hassfa-INTERN-TEST",
#elif HASSFA
        "InvoiceBridge-Hassfa",
#elif PILOT_TEST
        "InvoiceBridge-TEST",
#else
        "InvoiceBridge",
#endif
        "Ausgabe");
    internal string Output = DefaultOutput;

    internal static string Error(Exception e) => e switch
    {
        InvalidDataException d when d.Source is "InvoiceBridge.Desktop" or "invoicebridge" => d.Message,
        Bridge.ToolFailure f => "Die Prüfung ist bei „" + f.Stage + "“ fehlgeschlagen.",
        UnauthorizedAccessException => "Kein Schreibzugriff. Bitte einen anderen Zielordner wählen.",
        IOException => "Datei oder Ordner nicht verfügbar. Bitte den Zielordner prüfen.",
        _ => "Dieses PDF lässt sich nicht verarbeiten. Bitte eine einseitige Haßfa-Originalrechnung wählen."
    };

    internal async Task<IResult> Read(HttpRequest request, bool append = false, CsvMatch? match = null)
    {
        if (!append) Reset();
        if (documents.Count >= 50) throw new InvalidDataException("Maximal 50 Rechnungen je Stapel.");
        if (match != null || request.ContentType == "application/pdf" && request.ContentLength is > 0 and <= 1048576)
        {
            var temp = Directory.CreateTempSubdirectory("InvoiceBridge-");
            try
            {
                string pdf = Path.Combine(temp.FullName, "source.pdf"), ppm = Path.Combine(temp.FullName, "preview.ppm");
                if (match != null)
                {
                    // A share may disappear between lookup and preview. A late read must never write to the temp folder.
                    byte[]? originalBytes;
                    var token = request.HttpContext.RequestAborted;
                    try
                    {
                        originalBytes = await Task.Run(() => ReadOriginal(match.Path), token)
                            .WaitAsync(TimeSpan.FromSeconds(30), token);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException)
                    {
                        throw new InvalidDataException("Original-PDF nicht mehr lesbar. Bitte Netzwerk und Leserechte prüfen und CSV erneut auswählen.");
                    }
                    if (originalBytes == null) throw new InvalidDataException("Original fehlt oder ist größer als 1 MiB.");
                    await File.WriteAllBytesAsync(pdf, originalBytes, token);
                }
                else await using (var stream = File.Create(pdf)) await request.Body.CopyToAsync(stream, request.HttpContext.RequestAborted);
                Invoice s;
                try { s = Invoice.Read(pdf); }
                catch (InvalidDataException) { throw; }
                catch { throw new InvalidDataException("Diese Datei ist keine lesbare Haßfa-Originalrechnung."); }
                match?.Invoice.Verify(s);
                await Bridge.Render(Pipeline.Tools(), pdf, ppm, "Vorschau", request.HttpContext.RequestAborted);
                var raster = RgbRaster.Open(ppm);
#if HASSFA
                HassfaPackage.VerifyHeader(raster);
#endif
                var original = match != null ? Path.GetFileName(match.Path) : Uri.UnescapeDataString(request.Headers["X-Original-Name"].ToString());
                var stem = Path.GetFileNameWithoutExtension(original);
                if (string.IsNullOrWhiteSpace(stem) || original.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !original.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || original.Length > 253)
                    throw new InvalidDataException("Ungültiger oder zu langer PDF-Dateiname. Bitte die Datei umbenennen.");
                s.OutputName = stem + "-E" + Path.GetExtension(original);
                var preview = raster.ToPng();
                var preset = TestMode ? null : LocalProfile.Read(s.TaxId, SettingsPath);
                if (RequirePreset && preset == null) throw new InvalidDataException("Kein lokales Profil vorhanden.");
                if (documents.Count > 0)
                {
                    if (documents.Values.First().TaxId != s.TaxId)
                        throw new InvalidDataException("Abweichende Steuernummer. Bitte separat verarbeiten.");
                    if (configured != (preset != null) || (configured && seller != preset))
                        throw new InvalidDataException("Stammdaten geändert. Bitte Stapel neu laden.");
                }
                if (numbers.TryGetValue(s.Number, out var first))
                {
                    if (!documents[first].Source.AsSpan().SequenceEqual(s.Source)) conflicts.Add(s.Number);
                    return Results.Json(new { duplicate = first, conflict = conflicts.Contains(s.Number), s.Number });
                }
                if (documents.Values.Any(x => StringComparer.OrdinalIgnoreCase.Equals(x.OutputName, s.OutputName)))
                    throw new InvalidDataException("Gleicher Dateiname im Stapel. Bitte die Datei umbenennen.");
                if (preset != null || configured)
                {
                    seller = preset;
                    verifiedTaxId = preset == null ? null : s.TaxId;
                }
                configured = preset != null;
                var id = Guid.NewGuid();
                documents.Add(id, s);
                numbers.Add(s.Number, id);
                return Results.Json(new
                {
                    id,
                    preview,
                    s.Number,
                    s.Buyer,
                    s.Street,
                    s.Zip,
                    s.City,
                    s.TaxId,
                    s.Supplier,
                    s.Order,
                    s.Reference,
                    s.OtherReferences,
                    s.Terms,
                    date = s.Date.ToString("d"),
                    ordered = s.Ordered.ToString("d"),
                    delivery = s.DeliveryDates, original,
                    s.Items,
                    s.Net,
                    s.Gross,
                    s.Tax,
                    s.Freight,
                    profile = verifiedTaxId == s.TaxId ? seller?.Name : null,
                    preset = preset == null ? null : new { preset.Street, preset.Zip, preset.City, preset.Account.Iban, preset.Account.Bic },
                    folderError,
                    folder = Output
                });
            }
            finally { temp.Delete(true); }
        }
        throw new InvalidDataException("Bitte eine PDF bis 1 MiB wählen.");
    }

    Invoice Selected(Guid key) => documents.TryGetValue(key, out var doc) ? doc : throw new InvalidDataException("Bitte Rechnung erneut auswählen.");

    internal IResult Profile(ProfileInput data)
    {
        var s = Selected(data.Id);
        if (configured)
        {
            var profile = new LocalProfile(data.Name.Trim(), data.Street.Trim(), data.Zip.Trim(), data.City.Trim(),
                s.TaxId, Regex.Replace(data.Iban, @"\s", "").ToUpperInvariant(), data.Bic?.Trim().ToUpperInvariant() ?? "");
            seller = profile.Update(SettingsPath, seller!);
            return Results.Json(new { seller.Name, preset = new { seller.Street, seller.City, seller.Zip, seller.Account.Iban, seller.Account.Bic } });
        }
        if (new[] { data.Name, data.Street, data.Zip, data.City, data.Iban }.Any(string.IsNullOrWhiteSpace) ||
            !Regex.IsMatch(data.Zip.Trim(), @"^[0-9]{5}$"))
            throw new InvalidDataException("Bitte vollständige Anschrift und fünfstellige PLZ eintragen.");
        var name = data.Name.Trim();
        var account = new PaymentDetails(Regex.Replace(data.Iban, @"\s", "").ToUpperInvariant(), name, "", "");
        account.Validate(name, true);
        if (TestMode && !account.Iban.EndsWith(new string('0', 18))) throw new InvalidDataException("Im Testmodus nur Testdaten verwenden.");
        if (account.Iban.Substring(4, 8) == "00000000" && !TestMode)
            throw new InvalidDataException("Bitte eine echte, geprüfte Bankverbindung verwenden.");
        seller = new Seller(name, data.Street.Trim(), data.Zip.Trim(), data.City.Trim(), account);
        verifiedTaxId = s.TaxId;
        return Results.Json(new { name });
    }
    internal string SettingsPath = LocalProfile.SettingsPath;
    internal bool TestMode = false;
    internal bool RequirePreset;
    bool configured;

    internal async Task<IResult> Folder(Destination destination)
    {
        Selected(destination.Id);
        if (!TestMode) return await RememberFolder(new FolderSetting(destination.Path));
        var path = await CheckFolder(FolderPath(destination.Path), FolderUse.WriteOutput, choosing: true);
        Output = path;
        folderError = null;
        return Results.Json(new { folder = Output });
    }

    async Task PrepareOutput(bool writable)
    {
        if (folderError != null) throw new InvalidDataException(folderError);
        await CheckFolder(Output, writable ? FolderUse.WriteOutput : FolderUse.OpenOutput);
    }

    internal async Task<IResult> OpenFolder(Selection selection)
    {
        Selected(selection.Id);
        await PrepareOutput(writable: false);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Output) { UseShellExecute = true });
        return Results.NoContent();
    }

    internal async Task<IResult> Save(Selection selection) =>
        Results.Json(new { name = await Export(selection.Id) });

    async Task<string> Export(Guid key)
    {
        var s = Selected(key);
        if (conflicts.Contains(s.Number)) throw new InvalidDataException("Widersprüchliche Rechnungsnummer.");
        if (seller == null || verifiedTaxId != s.TaxId)
            throw new InvalidDataException("Bitte Aussteller und Zielordner festlegen.");
        if (configured && LocalProfile.Read(s.TaxId, SettingsPath) != seller)
            throw new InvalidDataException("Stammdaten geändert. Bitte Rechnung neu auswählen.");
        var name =
#if PILOT_TEST || HASSFA_INTERNAL
            "TEST-" +
#endif
            s.OutputName;
        await PrepareOutput(writable: true);
        var path = Path.Combine(Output, name);
        if (File.Exists(path)) throw new InvalidDataException("Die Zieldatei existiert bereits. Bitte einen anderen Ordner wählen.");
        var bytes = await Pipeline.Convert(s, seller, _ => { });
        if (configured && LocalProfile.Read(s.TaxId, SettingsPath) != seller)
            throw new InvalidDataException("Stammdaten während der Prüfung geändert. Bitte Rechnung neu laden.");
        string? part = null;
        try
        {
            var tmp = Path.Combine(Output, Guid.NewGuid() + ".tmp");
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                part = tmp;
                await file.WriteAsync(bytes);
            }
            File.Move(tmp, path, false);
            part = null;
            return name;
        }
        finally { if (part != null) File.Delete(part); }
    }

    // The existing session gate stays locked for the whole batch. Only the two
    // conversion workers read this snapshot. Only the coordinator writes HTTP.
    internal async Task Batch(Guid[] ids, HttpContext context)
    {
        if (ids.Length is < 1 or > 50 || ids.Distinct().Count() != ids.Length)
            throw new InvalidDataException("Ungültige Stapelauswahl.");
        foreach (var key in ids) Selected(key);
        var response = context.Response;
        response.ContentType = "application/x-ndjson";
        async Task Report(Guid id, string state, string message)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new { id, state, message });
            await response.WriteAsync(json + "\n", context.RequestAborted);
            await response.Body.FlushAsync(context.RequestAborted);
        }

        var pending = new Queue<Guid>(ids);
        var running = new Dictionary<Task<string>, Guid>();
        try
        {
            while (pending.Count > 0 || running.Count > 0)
            {
                while (running.Count < 2 && pending.TryDequeue(out var key))
                {
                    context.RequestAborted.ThrowIfCancellationRequested();
                    await Report(key, "running", "Wird geprüft …");
                    running.Add(Export(key), key);
                }
                var finished = await Task.WhenAny(running.Keys);
                var id = running[finished];
                running.Remove(finished);
                string name;
                try { name = await finished; }
                catch (Exception e) { await Report(id, "error", Error(e)); continue; }
                await Report(id, "saved", name);
            }
        }
        finally
        {
            // A disconnected tab must not release the session during a write.
            foreach (var task in running.Keys)
                try { await task; } catch { /* Response no longer available. */ }
        }
    }
}
