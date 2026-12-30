// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Kig.InvoiceBridge;

sealed record BankEntry(string Label, string Iban, string Bic, bool IsDefault);

// Seller equality is also the concurrency check before and after each export.
sealed class AccountBook(BankEntry[] entries) : IEquatable<AccountBook>
{
    public IReadOnlyList<BankEntry> Entries { get; } = Array.AsReadOnly(entries);
    public bool Equals(AccountBook? other) => other != null && Entries.SequenceEqual(other.Entries);
    public override bool Equals(object? other) => Equals(other as AccountBook);
    public override int GetHashCode() => Entries.Count;
}

sealed record LocalProfile(string Name, string Street, string Zip, string City, string TaxId, string? Iban = null, string? Bic = null, string? SecondIban = null, string? SecondBic = null, BankEntry[]? Accounts = null, string? VatId = null)
{

    internal static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KIG",
        DesktopEdition.ConfigFolder,
        "config", "appsettings.json");

    internal static Seller? Read(string invoiceTaxId, string path) => Load(path)?.Validate(invoiceTaxId);

    // 1.1 used the same key for the neutral edition and the personalized package.
    // Keep an existing file in its original format. Never choose between conflicting records.
    static string CompanyKey(JsonElement root)
    {
        var keys = root.EnumerateObject().Where(p => p.Name is "Company" or "Hassfa").ToArray();
        if (keys.Length != 1 || (DesktopEdition.CompanyKey != "Company" && keys[0].Name != DesktopEdition.CompanyKey))
            throw new InvalidDataException("Firmendaten fehlen oder sind mehrfach vorhanden. Bitte die Konfiguration prüfen.");
        return keys[0].Name;
    }

    internal static LocalProfile? Load(string path)
    {
        LocalProfile profile;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(path));
            profile = json.RootElement.GetProperty(CompanyKey(json.RootElement)).Deserialize<LocalProfile>()
                ?? throw new JsonException();
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("Lokale appsettings.json nicht lesbar. Bitte die Firmendaten prüfen.");
        }

        return profile;
    }

    internal BankEntry[] Entries()
    {
        if (Accounts != null)
        {
            if (new[] { Iban, Bic, SecondIban, SecondBic }.Any(v => !string.IsNullOrWhiteSpace(v)))
                throw new InvalidDataException("Kontodaten liegen in zwei Formaten vor. Bitte Konfiguration prüfen.");
            return Accounts;
        }
        var entries = new List<BankEntry> { new("", Iban ?? "", Bic ?? "", true) };
        if (!string.IsNullOrWhiteSpace(SecondIban) || !string.IsNullOrWhiteSpace(SecondBic))
            entries.Add(new("", SecondIban ?? "", SecondBic ?? "", false));
        return entries.ToArray();
    }

    internal Seller Validate(string invoiceTaxId)
    {
        if (TaxId != invoiceTaxId)
            throw new InvalidDataException("Die Steuernummer dieser Rechnung passt nicht zu den hinterlegten Firmendaten.");
        if (new[] {Name, Street, City, Zip, TaxId}.Any(string.IsNullOrWhiteSpace) || !Regex.IsMatch(Zip, @"^[0-9]{5}$"))
            throw new InvalidDataException("Bitte Firmendaten und fünfstellige PLZ prüfen.");
        if (!string.IsNullOrEmpty(VatId) && !Regex.IsMatch(VatId, @"^DE[0-9]{9}$"))
            throw new InvalidDataException("Bitte die USt-IdNr. mit DE und neun Ziffern eingeben.");
        DesktopEdition.VerifyCompany(this);
        var entries = Entries();
        if (entries.Any(e => e == null) || entries.Count(e => e.IsDefault) != 1)
            throw new InvalidDataException("Bitte genau ein Standardkonto auswählen.");
        var seen = new HashSet<string>();
        var normalized = new List<BankEntry>();
        foreach (var e in entries)
        {
            var iban = Regex.Replace(e.Iban ?? "", @"\s", "").ToUpperInvariant();
            var bic = (e.Bic ?? "").Trim().ToUpperInvariant();
            new PaymentDetails(iban, Name.Trim(), bic, "").Validate(Name.Trim());
#if !PILOT_TEST && !HASSFA_INTERNAL
            if (iban.Substring(4,8) == "00000000")
                throw new InvalidDataException("Testkonto in den Firmendaten nicht zulässig.");
#endif
            if (!seen.Add(iban)) throw new InvalidDataException("Diese IBAN ist mehrfach eingetragen.");
            normalized.Add(new((e.Label ?? "").Trim(), iban, bic, e.IsDefault));
        }
        var main = normalized.Single(e => e.IsDefault);
        return new Seller(Name.Trim(), Street.Trim(), Zip, City.Trim(),
            new PaymentDetails(main.Iban, Name.Trim(), main.Bic, ""), new AccountBook(normalized.ToArray()), VatId);
    }

    static readonly JsonSerializerOptions Storage = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    internal Seller Create(string path)
    {
        var next = Validate(TaxId);
        if (!DesktopEdition.Format.ValidTaxId(TaxId))
            throw new InvalidDataException("Steuernummer bitte mit den beiden Schrägstrichen wie im Rechnungskopf eingeben.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, LocalProfile> { [DesktopEdition.CompanyKey] = this }, Storage));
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
            if (expected == next && Load(path)?.Accounts != null) return expected;
            var root = JsonNode.Parse(original)!.AsObject();
            var fields = root[root.ContainsKey("Company") ? "Company" : "Hassfa"]!.AsObject();
            foreach (var key in new[] { "VatId", "Iban", "Bic", "SecondIban", "SecondBic" }) fields.Remove(key);
            foreach (var pair in JsonSerializer.SerializeToNode(this, Storage)!.AsObject())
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
