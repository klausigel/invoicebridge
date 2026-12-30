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
            StandardOutput = Output = FolderPath(stored?.Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        {
            folderError = "Der gespeicherte Ausgabeordner ist nicht verfügbar. Bitte in den Einstellungen neu festlegen.";
        }
    }

    // Restoring a saved path must never wait for the file server.
    static string FolderPath(string? value)
    {
        var path = value?.Trim().Trim('"').Replace('/', '\\') ?? "";
        var unc = path.StartsWith(@"\\", StringComparison.Ordinal);
        var parts = unc ? path[2..].Split('\\') : [];
        if (unc ? parts.Length < 2 || parts[0] is "." or ".." || parts[0].Contains('@') ||
                  parts[1] is "." or ".." || parts.Take(2).Any(string.IsNullOrWhiteSpace)
                : !Regex.IsMatch(path, @"^[A-Za-z]:\\"))
            throw new InvalidDataException(@"Bitte einen vollständigen Ordnerpfad wie C:\Ausgabe oder \\Server\Freigabe eingeben.");
        if (path[(unc ? 2 : 3)..].IndexOfAny(['*','?',':','"','<','>','|']) >= 0 || path.Any(char.IsControl))
            throw new InvalidDataException("Ungültiger Ordnerpfad. Bitte den Pfad aus dem Explorer übernehmen.");
        return Path.GetFullPath(path);
    }

    [System.Runtime.InteropServices.DllImport("mpr.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int WNetGetConnection(string localName, System.Text.StringBuilder remoteName, ref int length);

    enum FolderUse { Source, OpenOutput, WriteOutput }

    static async Task<string> CheckFolder(string path, FolderUse use, bool choosing = false)
    {
        try
        {
            return await Task.Run(() =>
            {
                var target = path;
                if (!target.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    var type = new DriveInfo(target[..1]).DriveType;
                    if (type == DriveType.Network && choosing)
                    {
                        // Persist the actual share so remapping this drive cannot redirect later exports.
                        int length = 32768;
                        var remote = new System.Text.StringBuilder(length);
                        if (WNetGetConnection(target[..2], remote, ref length) != 0)
                            throw new InvalidDataException(@"Netzlaufwerk nicht erreichbar. Bitte \\Server\Freigabe eingeben.");
                        target = FolderPath(Path.Combine(remote.ToString(), target[3..]));
                    }
                    else if (type != DriveType.Fixed)
                        throw new InvalidDataException("Laufwerk nicht verfügbar oder geändert. Bitte den Ordner neu wählen.");
                }
                if (use == FolderUse.Source)
                {
                    CheckSourceDirectory(target);
                    return target;
                }
                if (target == DefaultOutput) Directory.CreateDirectory(target);
                if (!Directory.Exists(target))
                    throw new InvalidDataException("Ausgabeordner nicht erreichbar. Bitte Pfad, Netzwerk und Zugriffsrechte prüfen.");
                if (use == FolderUse.WriteOutput) CheckWritable(target);
                return target;
            }).WaitAsync(TimeSpan.FromSeconds(8));
        }
        catch (TimeoutException)
        {
            throw new InvalidDataException("Der Ordner antwortet nicht. Bitte Netzwerk prüfen und erneut versuchen.");
        }
    }

    static void CheckWritable(string folder)
    {
        var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        using var probe = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        probe.WriteByte(0);
    }

    internal async Task<IResult> RememberFolder(FolderSetting data)
    {
        if (TestMode) throw new InvalidDataException("Im Testmodus gesperrt.");
        var path = await CheckFolder(FolderPath(data.Path), FolderUse.WriteOutput, choosing: true);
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

#if !HASSFA && !PILOT_TEST
    internal async Task<IResult> Sample(HttpRequest request)
    {
        if (TestMode || File.Exists(SettingsPath) || displayed != null || revision == Guid.Empty)
            throw new InvalidDataException("Musterrechnungen sind nur vor der ersten Einrichtung verfügbar.");
        if (request.ContentType != "application/pdf" || request.ContentLength is not (> 0 and <= 1048576))
            throw new InvalidDataException("Bitte eine einzelne Original-PDF bis 1 MiB auswählen.");
        var temp = Directory.CreateTempSubdirectory("InvoiceBridge-sample-");
        try
        {
            var path = Path.Combine(temp.FullName, "sample.pdf");
            await using (var stream = File.Create(path)) await request.Body.CopyToAsync(stream, request.HttpContext.RequestAborted);
            var format = DesktopEdition.SelectPdf(path, false);
            if (format is KigProfile)
            {
                var draft = Kig.InvoiceBridge.KigInvoice.ReadSample(path)
                    ?? throw new InvalidDataException("Bitte eine vollständige KIG-Einzelrechnung wählen.");
                return Results.Json(new { format = format.DisplayName, name = draft.Seller, street = draft.SellerStreet,
                    zip = draft.SellerPostcode, city = draft.SellerCity, taxId = draft.FiscalNumber, draft.VatId,
                    account = new BankEntry("", draft.Payment.Iban, draft.Payment.Bic, true) });
            }
            var invoice = format.ReadPdf(path, null);
            // The address block is the buyer. Never use it to populate the issuer.
            return Results.Json(new { format = format.DisplayName, invoice.TaxId });
        }
        catch (Kig.InvoiceBridge.BridgeException e) { throw new InvalidDataException(e.Message); }
        finally { temp.Delete(true); }
    }
#endif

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
        return Results.Json(new { revision, supportsKig = DesktopEdition.SupportsKig, profile = displayed, accounts = displayed?.Entries(), folder = StandardOutput, defaultFolder = DefaultOutput,
            folderError, missing = tools, version = typeof(Review).Assembly.GetName().Version!.ToString(3) });
    }

    void VerifyCompanyChange(LocalProfile profile)
    {
        if (documents.Count == 0) return;
        var next = profile.Validate(profile.TaxId);
        foreach (var document in documents.Values) document.VerifySeller(next);
    }

    internal IResult SaveSettings(ProfileInput data)
    {
        if (TestMode || revision == Guid.Empty || data.Id != revision)
            throw new InvalidDataException("Bitte Einstellungen erneut öffnen.");
        var tax = displayed?.TaxId ?? data.TaxId?.Trim() ?? "";
        if (documents.Values.Any(s => s.TaxId != tax))
            throw new InvalidDataException("Steuernummer passt nicht zu den ausgewählten Rechnungen.");
        if (displayed == null && !data.Confirmed)
            throw new InvalidDataException("Bitte Firmendaten und Konten vor dem Speichern bestätigen.");
        var vat = string.IsNullOrWhiteSpace(data.VatId) ? null : data.VatId.Trim().ToUpperInvariant();
        var edited = new LocalProfile(data.Name.Trim(), data.Street.Trim(), data.Zip.Trim(), data.City.Trim(),
            tax, Accounts: data.Accounts ?? [], VatId: vat);
        VerifyCompanyChange(edited);
        var next = displayed == null ? edited.Create(SettingsPath) : edited.Update(SettingsPath, displayed.Validate(displayed.TaxId));
        displayed = edited;
        revision = Guid.NewGuid();
        if (documents.Count > 0) { seller = next; configured = true; verifiedTaxId = tax; }
        return Results.Json(new { revision, next.Name, taxId = tax, preset = new { next.Street, next.Zip, next.City, next.Account.Iban, next.Account.Bic } });
    }
}
