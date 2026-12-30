// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using System.Xml;
using Kig.InvoiceBridge;
using Microsoft.AspNetCore.Http;
using UglyToad.PdfPig;
using Bridge = Kig.InvoiceBridge.Program;

static class Viewer
{
    record Check(string Name, string State, string[] Messages);
    static string Explain(string value)
    {
        if (value.Contains("schema validation fails", StringComparison.OrdinalIgnoreCase))
        {
            var line = Regex.Match(value, @"lineNumber:\s*(\d+)");
            return "Die XML-Struktur entspricht nicht dem Rechnungsschema." +
                (line.Success ? $" Bitte Zeile {line.Groups[1].Value} prüfen." : "");
        }
        var match = Regex.Match(value, @"\b(?:BR|PEPPOL|UBL|CII|XR|SCH)-[A-Z0-9-]{1,48}\b");
        var code = match.Value;
        var hint = code switch
        {
            "BR-01" => "Die Profilkennung fehlt.",
            "BR-02" => "Die Rechnungsnummer fehlt.",
            "BR-03" => "Das Rechnungsdatum fehlt.",
            "BR-05" => "Die Rechnungswährung fehlt.",
            "BR-06" => "Der Name des Ausstellers fehlt.",
            "BR-07" => "Der Name des Empfängers fehlt.",
            "BR-16" => "Mindestens eine Rechnungsposition ist erforderlich.",
            "BR-CO-10" => "Die Summe der Positionsbeträge stimmt nicht.",
            "BR-CO-13" => "Nettosumme, Zuschläge und Nachlässe passen nicht zusammen.",
            "BR-CO-14" => "Die Steuerbeträge ergeben eine andere Steuer-Gesamtsumme.",
            "BR-CO-15" => "Netto und Steuer ergeben nicht den Bruttobetrag.",
            "BR-CO-16" => "Zahlbetrag, Brutto, Vorauszahlungen oder Rundung stimmen nicht überein.",
            "BR-CO-17" => "Der Steuerbetrag passt nicht zu Steuersatz und Bemessungsgrundlage.",
            "BR-CO-25" => "Fälligkeit oder Zahlungsbedingungen fehlen.",
            "PEPPOL-EN16931-R008" => "Die XML enthält mindestens ein leeres Element.",
            "PEPPOL-EN16931-R001" => "Die Kennung des Geschäftsprozesses fehlt.",
            "PEPPOL-EN16931-R020" => "Die elektronische Adresse des Verkäufers fehlt.",
            "PEPPOL-EN16931-R010" => "Die elektronische Adresse des Käufers fehlt.",
            "BR-DE-15" => "Die Käuferreferenz (BT-10) fehlt.",
            "BR-DE-21" => "Die Profilkennung (BT-24) entspricht nicht dem empfohlenen Format für XRechnung.",
            "BR-DE-2" => "Die Kontaktangaben des Verkäufers (BG-6) fehlen.",
            "BR-DE-TMP-32" => "Ein Leistungsdatum oder Leistungszeitraum wird empfohlen.",
            _ => Regex.Replace(value.Split(" from /")[0], @"\s+", " ").Trim()
        };
        return (code.Length == 0 || hint.Contains(code) ? "" : code + " · ") + hint[..Math.Min(360, hint.Length)];
    }

    static async Task<Check> Rules(ToolPaths tools, string file, string name, CancellationToken token, BatchValidator? validator = null, Guid? batch = null)
    {
        try
        {
            var result = validator != null && batch is Guid id && id != Guid.Empty
                ? await validator.Check(tools, file, id, token) : null;
            var (report, failed) = result ?? await Bridge.ValidationReport(tools.Java,
                ["-Dstdout.encoding=UTF-8", "-Dfile.encoding=UTF-8", "-jar", tools.Mustang, "--action", "validate", "--source", file, "--disable-file-logging"], file + ".check", token);
            var results = report.Descendants().Where(x => x.Name.LocalName == "summary").Select(x => (string?)x.Attribute("status")).ToArray();
            var messages = report.Descendants().Where(x => x.Name.LocalName is "error" or "fatal" or "warning" or "notice")
                .OrderBy(x => x.Name.LocalName is "error" or "fatal" ? 0 : 1).Select(x => Explain(x.Value)).Distinct().Take(12).ToArray();
            if (results.Contains("invalid") || report.Descendants().Any(x => x.Name.LocalName is "error" or "fatal")) return new(name, "bad", messages.Length > 0 ? messages : ["Die Datei erfüllt die Formatregeln nicht."]);
            if (!failed && results.Length > 0 && results.All(x => x == "valid")) return new(name, "ok", messages);
        }
        catch (Exception) when (!token.IsCancellationRequested) { }
        return new(name, "unknown", ["Kein vollständiger Prüfbericht. Bitte lokale Prüfwerkzeuge unter Einstellungen prüfen und erneut versuchen."]);
    }

    static async Task<Check> Archive(ToolPaths tools, string file, CancellationToken token)
    {
        const string name = "PDF/A-3b · veraPDF";
        try
        {
            var result = await Bridge.CheckPdfAAsync(tools, file, Path.GetDirectoryName(file)!, token);
            return result.Valid ? new(name, "ok", []) : new(name, "bad", ["Das PDF erfüllt die geprüften Archivierungsregeln für PDF/A-3b nicht."]);
        }
        catch (Exception) when (!token.IsCancellationRequested) { return new(name, "unknown", ["Die PDF/A-Prüfung konnte nicht abgeschlossen werden."]); }
    }

    internal static async Task<IResult> Open(HttpRequest request, int? page = null, BatchValidator? validator = null, Guid? batch = null)
    {
        var token = request.HttpContext.RequestAborted;
        var temp = Directory.CreateTempSubdirectory("InvoiceBridge-view-");
        try
        {
            if (request.ContentLength is not (> 0 and <= 10485760)) throw new InvalidDataException("Bitte eine Datei bis 10 MiB wählen.");
            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, token);
            byte[] xml = buffer.ToArray();
            var pdfPath = Path.Combine(temp.FullName, "invoice.pdf");
            var xmlPath = Path.Combine(temp.FullName, "invoice.xml");
            var pages = 0;
            bool pdf = xml.AsSpan().StartsWith("%PDF-"u8);
            if (pdf)
            {
                using var document = PdfDocument.Open(xml);
                if (document.IsEncrypted) throw new InvalidDataException("Bitte ein unverschlüsseltes Original wählen.");
                pages = document.NumberOfPages;
                if (page is int n)
                {
                    if (n < 1 || n > pages) throw new InvalidDataException("Seite nicht vorhanden.");
                    var sheet = document.GetPage(n);
                    if (sheet.Width > 1600 || sheet.Height > 1600) throw new InvalidDataException("Die Seite ist zu groß für die Vorschau.");
                    File.WriteAllBytes(pdfPath, xml);
                    var ppm = Path.Combine(temp.FullName, "page.ppm");
                    await Bridge.Render(Pipeline.Tools(), pdfPath, ppm, "Seitenansicht", token, n);
                    return Results.Json(new { image = RgbRaster.Open(ppm).ToPng() });
                }
                var embedded = PdfInvoiceAttachments.Read(document);
                if (embedded.Ambiguous) throw new InvalidDataException("Mehrere XML-Anhänge gefunden. Bitte die eindeutige Rechnungs-XML einzeln prüfen.");
                if (embedded.Xml == null) throw new InvalidDataException("Dieses PDF enthält keine Rechnungs-XML. Für eigene Ausgangsrechnungen wähle „Erstellen“.");
                File.WriteAllBytes(pdfPath, xml);
                xml = embedded.Xml.Value.ToArray();
            }
            else if (page != null || xml.Length > 1048576) throw new InvalidDataException("Bitte eine XML bis 1 MiB oder ein PDF bis 10 MiB wählen.");
            var invoice = InvoiceView.Parse(xml);
            File.WriteAllBytes(xmlPath, xml);
            var tools = Pipeline.Tools();
            var tasks = new List<Task<Check>> { Rules(tools, xmlPath, "Rechnungsdaten · Mustang", token, validator, batch) };
            if (pdf)
            {
                tasks.Add(Rules(tools, pdfPath, "ZUGFeRD-Hybrid · Mustang", token));
                tasks.Add(Archive(tools, pdfPath, token));
            }
            var checks = await Task.WhenAll(tasks);
            var qr = checks.All(c => c.State == "ok") ? invoice.Qr() : null;
            return Results.Json(new { invoice, pages, checks, qr, attachment = pdf ? xml : null });
        }
        catch (XmlException e) { return Results.BadRequest(new { error = $"XML nicht lesbar (Zeile {e.LineNumber}). Bitte das unveränderte Original prüfen." }); }
        catch (InvalidDataException e) when (e.Source == "InvoiceBridge.Desktop") { return Results.BadRequest(new { error = e.Message }); }
        catch (Exception) when (!token.IsCancellationRequested) { return Results.BadRequest(new { error = page == null ? "Datei nicht lesbar. Bitte eine unverschlüsselte Originalrechnung als PDF oder XML wählen." : "Diese Seite kann nicht dargestellt werden." }); }
        finally { temp.Delete(true); }
    }
}
