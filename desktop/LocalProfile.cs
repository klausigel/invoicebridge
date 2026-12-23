// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Kig.InvoiceBridge;

sealed record LocalProfile(string Name, string Street, string Zip, string City, string TaxId, string Iban, string Bic)
{

    internal static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KIG",
#if HASSFA_ACCEPTANCE
        "InvoiceBridge-Hassfa-Abnahme",
#elif HASSFA_INTERNAL
        "InvoiceBridge-Hassfa-Intern",
#elif HASSFA
        "InvoiceBridge-Hassfa",
#elif PILOT_TEST
        "InvoiceBridge-Hassfa-Test",
#else
        "InvoiceBridge",
#endif
        "config", "appsettings.json");

    internal static Seller? Read(string invoiceTaxId, string path) => Load(path)?.Validate(invoiceTaxId);

    internal static LocalProfile? Load(string path)
    {
        LocalProfile profile;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(path));
            profile = json.RootElement.GetProperty("Hassfa").Deserialize<LocalProfile>()
                ?? throw new JsonException();
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("Lokale appsettings.json nicht lesbar. Bitte das Haßfa-Profil prüfen.");
        }

        return profile;
    }

    internal Seller Validate(string invoiceTaxId)
    {
        if (TaxId != invoiceTaxId)
            throw new InvalidDataException("Die Steuernummer dieser Rechnung passt nicht zum Haßfa-Profil.");
        if (new[] {Name, Street, City, Zip, Iban, Bic}.Any(string.IsNullOrWhiteSpace)
            || !Regex.IsMatch(Zip, @"^[0-9]{5}$"))
            throw new InvalidDataException("Das Haßfa-Profil in appsettings.json ist unvollständig.");
        var account = new PaymentDetails(Regex.Replace(Iban, @"\s", "").ToUpperInvariant(),
            Name.Trim(), Bic.Trim().ToUpperInvariant(), "");
        account.Validate(account.Beneficiary);
#if HASSFA
        if (this != HassfaPackage.Current.Hassfa)
            throw new InvalidDataException("Stammdaten weichen vom Paket ab. Export gesperrt.");
#endif
#if PILOT_TEST
        if (this != PilotTestProfile.Seed)
            throw new InvalidDataException("TEST-Profil geändert. Export gesperrt.");
#elif !HASSFA_INTERNAL
        if (account.Iban.Substring(4,8) == "00000000")
            throw new InvalidDataException("Testkonto im Haßfa-Profil nicht zulässig.");
#endif
        return new Seller(account.Beneficiary, Street.Trim(), Zip, City.Trim(), account);
    }

    internal Seller Create(string path)
    {
        var next = Validate(TaxId);
        if (!Regex.IsMatch(TaxId, @"^[0-9]+/[0-9]+/[0-9]+$"))
            throw new InvalidDataException("Steuernummer bitte mit den beiden Schrägstrichen wie im Rechnungskopf eingeben.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new { Hassfa = this }, new JsonSerializerOptions { WriteIndented = true }));
            if (Read(TaxId, temp) != next) throw new InvalidDataException("Profil konnte nicht geprüft werden.");
            File.Move(temp, path, false);
            return next;
        }
        finally { File.Delete(temp); }
    }

    internal Seller Update(string path, Seller expected)
    {
        var next = Validate(TaxId);
        using var guard = new Mutex(false, @"Local\Kig.InvoiceBridge.Profile");
        try { if (!guard.WaitOne(TimeSpan.FromSeconds(2))) throw new IOException(); }
        catch (AbandonedMutexException) { /* Re-read the on-disk profile below. */ }
        try
        {
            var original = File.ReadAllBytes(path);
            if (Read(TaxId, path) != expected)
                throw new InvalidDataException("Stammdaten zwischenzeitlich geändert. Bitte Rechnung neu auswählen.");
            if (expected == next) return expected;
            var root = JsonNode.Parse(original)!.AsObject();
            var fields = root["Hassfa"]!.AsObject();
            foreach (var pair in JsonSerializer.SerializeToNode(this)!.AsObject())
                fields[pair.Key] = pair.Value?.DeepClone();
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(root, new JsonSerializerOptions { WriteIndented = true }));
                if (Read(TaxId, temp) != next || !original.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
                    throw new InvalidDataException("Speichern abgebrochen. Bitte Stammdaten neu laden.");
                File.Replace(temp, path, null);
                return next;
            }
            finally { File.Delete(temp); }
        }
        finally { guard.ReleaseMutex(); }
    }
}
