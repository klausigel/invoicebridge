// SPDX-License-Identifier: AGPL-3.0-or-later
// Package selection is fixed at build time. CSV files and local settings cannot change it.
static class DesktopEdition
{
    // Only the neutral project observes the two Visual Studio launch profiles.
#if HASSFA || PILOT_TEST
    internal static readonly string? LaunchMode = null;
#else
    internal static readonly string? LaunchMode = Environment.GetEnvironmentVariable("INVOICEBRIDGE_LAUNCH_MODE") switch
    {
        null or "" => null,
        "Development" => "Development",
        "FirstRun" => "FirstRun",
        _ => throw new InvalidOperationException("Unbekanntes InvoiceBridge-Startprofil.")
    };
#endif

#if HASSFA
    internal static readonly IInvoiceProfile Format = new HassfaProfile();
#else
    internal static readonly IInvoiceProfile Format = new BeosysProfile();
#endif

#if HASSFA_ACCEPTANCE
    internal const string ConfigFolder = "InvoiceBridge-Hassfa-Abnahme";
#elif HASSFA_INTERNAL
    internal const string ConfigFolder = "InvoiceBridge-Hassfa-Intern";
#elif HASSFA
    internal const string ConfigFolder = "InvoiceBridge-Hassfa";
#elif PILOT_TEST
    internal const string ConfigFolder = "InvoiceBridge-Hassfa-Test";
#else
    internal static readonly string ConfigFolder = LaunchMode == null ? "InvoiceBridge" : "InvoiceBridge-Dev";
#endif

#if PILOT_TEST
    internal const string OutputFolder = "InvoiceBridge-TEST";
#elif HASSFA_INTERNAL
    internal const string OutputFolder = "InvoiceBridge-Hassfa-INTERN-TEST";
#else
    internal static readonly string OutputFolder = LaunchMode == "FirstRun"
        ? Path.Combine(ConfigFolder, "Erstinstallation") : ConfigFolder;
#endif

#if HASSFA || PILOT_TEST
    internal const string CompanyKey = "Hassfa";
#else
    internal const string CompanyKey = "Company";
#endif

#if HASSFA || PILOT_TEST
    internal const bool SupportsKig = false;
    internal static readonly string FormatLabel = Format.DisplayName;
#else
    internal const bool SupportsKig = true;
    internal const string FormatLabel = "Automatisch · BEOSYS oder KIG";
    static readonly IPdfProfile[] PdfProfiles = [Format, new KigProfile()];
#endif

    internal static string[] Inputs(string path, bool csv, int available)
    {
#if HASSFA || PILOT_TEST
        return [path];
#else
        if (csv) return [path];
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
        if (pdf.NumberOfPages <= 1) return [path];
        if (pdf.NumberOfPages > available)
            throw new InvalidDataException("Mit den Einzelseiten wären es mehr als 50 Rechnungen. Bitte den Stapel verkleinern.");
        if (pdf.IsEncrypted || pdf.Advanced.TryGetEmbeddedFiles(out _))
            throw new InvalidDataException("Bitte ein unverschlüsseltes Original ohne Anhänge wählen.");
        var inputs = new List<string>();
        for (int i = 1; i <= pdf.NumberOfPages; i++)
        {
            var page = pdf.GetPage(i);
            if (!Kig.InvoiceBridge.KigInvoice.Matches(page) || Format.Matches(page))
                throw new InvalidDataException("Mehrseitige Belege können nur mit einer vollständigen KIG-Rechnung pro Seite getrennt werden.");
            using var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
            builder.AddPage(pdf, i);
            var file = Path.Combine(Path.GetDirectoryName(path)!, $"page-{i}.pdf");
            var bytes = builder.Build();
            if (bytes.Length > 1048576) throw new InvalidDataException("Einzelseite größer als 1 MiB.");
            File.WriteAllBytes(file, bytes);
            inputs.Add(file);
        }
        return inputs.ToArray();
#endif
    }

    internal static IPdfProfile SelectPdf(string path, bool csv)
    {
#if HASSFA || PILOT_TEST
        return Format;
#else
        if (csv) return Format;
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
        if (pdf.NumberOfPages != 1)
            throw new InvalidDataException("Mehrseitige Belege werden noch nicht unterstützt.");
        if (pdf.IsEncrypted || pdf.Advanced.TryGetEmbeddedFiles(out _))
            throw new InvalidDataException("Bitte das unverschlüsselte Original ohne Anhänge oder eingebettete XML wählen.");
        var page = pdf.GetPage(1);
        var candidates = PdfProfiles.Where(profile => profile.Matches(page)).ToArray();
        return candidates.Length switch
        {
            1 => candidates[0],
            0 => throw new InvalidDataException("Dieses Rechnungslayout wird noch nicht unterstützt. Die Rechnung konnte keinem bekannten Profil zugeordnet werden."),
            _ => throw new InvalidDataException("Mehrere Rechnungsprofile passen. Bitte ein eindeutiges Original auswählen.")
        };
#endif
    }

    internal static string? Initialize(Review session)
    {
#if HASSFA
        return HassfaPackage.Initialize(session);
#elif PILOT_TEST
        return PilotTestProfile.Initialize(session);
#else
        return null;
#endif
    }

    internal static void VerifyCompany(LocalProfile profile)
    {
#if HASSFA
        if (profile != HassfaPackage.Current.Hassfa)
            throw new InvalidDataException("Stammdaten weichen vom Paket ab. Export gesperrt.");
#elif PILOT_TEST
        if (profile != PilotTestProfile.Seed)
            throw new InvalidDataException("TEST-Profil geändert. Export gesperrt.");
#endif
    }
}
