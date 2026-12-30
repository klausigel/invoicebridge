// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using s2industries.ZUGFeRD;
using Kig.InvoiceBridge;

// Layout 01 is the single supported BEOSYS template. The customer edition adds issuer verification.
class BeosysProfile : IInvoiceProfile
{
    public virtual string DisplayName => "BEOSYS · Layout 01";
    public string PdfFormat => "Einseitige Rechnungen · 19 % USt";
    public string CsvFormat => "CSV mit A-, B- und C-Zeilen · 10 Spalten";
    public virtual void VerifyHeader(RgbRaster page) { }
    public bool ValidTaxId(string taxId) => Regex.IsMatch(taxId, @"^[0-9]+/[0-9]+/[0-9]+$");
    public IReadOnlyList<ICsvInvoice> ParseCsv(byte[] bytes) => BeosysCsvInvoice.Parse(bytes);

    public string? ReadNumber(byte[] bytes)
    {
        using var pdf = PdfDocument.Open(bytes);
        if (pdf.NumberOfPages != 1 || pdf.IsEncrypted || pdf.Advanced.TryGetEmbeddedFiles(out _)) return null;
        var line = pdf.GetPage(1).Letters.Where(l => Math.Round(l.StartBaseLine.Y) == 650 && l.StartBaseLine.X >= 360)
            .OrderBy(l => l.StartBaseLine.X).ToArray();
        if (string.Concat(line.Where(l => l.StartBaseLine.X < 450).Select(l => l.Value)).Trim() != "Rechnung") return null;
        return string.Concat(line.Where(l => l.StartBaseLine.X >= 450).Select(l => l.Value)).Trim();
    }

    static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    static void Check(bool ok, string field)
    {
        if (!ok) throw new InvalidDataException("Nicht eindeutig oder widersprüchlich – " + field);
    }
    public bool Matches(UglyToad.PdfPig.Content.Page page)
    {
        string Label(int y) => string.Concat(page.Letters.Where(l =>
            Math.Round(l.StartBaseLine.Y) == y && l.StartBaseLine.X is >= 360 and < 450)
            .OrderBy(l => l.StartBaseLine.X).Select(l => l.Value)).Trim();
        return Label(627) == "Datum:" && Label(616).StartsWith("Bestell", StringComparison.Ordinal)
            && (Label(605) == "Bestelldatum:" || Label(594) == "Bestelldatum:");
    }

    public Invoice ReadPdf(string path, LocalProfile? company)
    {
        Check(new FileInfo(path).Length is > 0 and <= 1048576, "Dateigröße (max. 1 MiB)");
        var s = new Invoice { TaxPercent = 19m, Source = File.ReadAllBytes(path) };
        using var pdf = PdfDocument.Open(s.Source);
        if (pdf.NumberOfPages != 1) throw new InvalidDataException("Mehrseitige Belege werden noch nicht unterstützt.");
        if (pdf.IsEncrypted || pdf.Advanced.TryGetEmbeddedFiles(out _))
            throw new InvalidDataException("Bitte das unverschlüsselte Original ohne Anhänge oder eingebettete XML wählen.");
        var page = pdf.GetPage(1);
        // BEOSYS can place the article 0.22 pt above the position number across a rounding boundary.
        var positionLines = page.Letters.Where(l => l.StartBaseLine.Y is > 45 and < 480
            && l.StartBaseLine.X is >= 0 and < 105 && l.Value.Length == 1 && char.IsAsciiDigit(l.Value[0]))
            .Select(l => l.StartBaseLine.Y).Distinct().ToArray();
        var rows = page.Letters.GroupBy(l =>
        {
            var point = l.StartBaseLine;
            if (point.X is >= 190 and < 410 && point.Y is > 45 and < 480)
            {
                var matches = positionLines.Where(y => Math.Abs(y - point.Y) <= 0.25).Take(2).ToArray();
                Check(matches.Length < 2, "mehrdeutige Zeilenhöhe der Position");
                if (matches.Length == 1) return (int)Math.Round(matches[0]);
            }
            return (int)Math.Round(point.Y);
        })
            .ToDictionary(g => g.Key, g => g.OrderBy(l => l.StartBaseLine.X).ToArray());
        string Col(int y, int from = 0, int to = 600) => rows.TryGetValue(y, out var letters)
            ? string.Concat(letters.Where(l => l.StartBaseLine.X >= from && l.StartBaseLine.X < to).Select(l => l.Value)).Trim() : "";
        DateTime Day(string value) => DateTime.TryParseExact(value, "dd.MM.yyyy", De, DateTimeStyles.None, out var day)
            ? day : throw new InvalidDataException("Ungültiges Datum im Rechnungskopf oder Lieferschein.");
        if (Regex.IsMatch(page.Text, @"Gutschrift|Stornorechnung|Rechnungskorrektur", RegexOptions.IgnoreCase))
            throw new InvalidDataException("Gutschriften und Stornobelege werden noch nicht unterstützt.");
        if (Regex.IsMatch(page.Text, @"Rabatt|Nachlass|Preisabschlag", RegexOptions.IgnoreCase))
            throw new InvalidDataException("Rechnungen mit Rabatt oder Nachlass bitte separat bearbeiten.");
        decimal Money(string value)
        {
            Check(Regex.IsMatch(value, @"^\d{1,3}(?:\.\d{3})*,\d{2} €$"), "Eurobetrag");
            return decimal.Parse(value[..^2], De);
        }
        bool continuedOrder = Col(605,360,450) == "" && Col(605,450) != "" && Col(594,360,450) == "Bestelldatum:";
        Check(Col(650, 360, 450) == "Rechnung" && Col(627, 360, 450) == "Datum:" && (continuedOrder || Col(605, 360, 450) == "Bestelldatum:") &&
            Col(616, 360, 450).StartsWith("Bestell") && Col(42) == "1 / 1", "Rechnungskopf oder Seitenzahl. Bitte das einseitige Original im unterstützten Layout wählen.");
#if PILOT_TEST
        Check(Col(740) == PilotTestProfile.Seed.Name && !rows.Keys.Any(y => y > 685 && y != 740),
            "Aussteller im TEST-Rechnungskopf");
        Check(Col(550,360) == "" && Col(561,360,450) == "Steuernummer:" && Col(561,450) == PilotTestProfile.Seed.TaxId,
            "Steuernummer im TEST-Rechnungskopf");
#endif
        s.Number = Col(650, 450);
        Check(Regex.IsMatch(s.Number, @"^[0-9]{5}$"), "Rechnungsnummer");
        s.Date = Day(Col(627, 450));
        s.OrderLine = Col(616, 450);
        s.Order = s.OrderLine + (continuedOrder ? " " + Col(605,450) : "");
        s.Ordered = Day(Col(continuedOrder ? 594 : 605, 450));
        Check((Col(550,360,450) == "Steuernummer:") != (Col(561,360,450) == "Steuernummer:"),
            "Eindeutige Steuernummer im Rechnungskopf");
        s.TaxId = Col(550, 360, 450) == "Steuernummer:" ? Col(550, 450) : Col(561, 360, 450) == "Steuernummer:" ? Col(561, 450) : "";
        Check(s.OrderLine != "" && ValidTaxId(s.TaxId), "Bestellung oder Steuernummer");
        if (page.Text.Contains("Steuerbefreit", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Steuerbefreiter Beleg. Bitte Befreiungsgrund und Lieferland fachlich prüfen. Kein Export mit 19 %.");
        var address = new[] { 677, 665, 652, 640 }.Select(y => Col(y, 0, 350)).Where(x => x != "").ToArray();
        Check(address.Length >= 3 && Regex.IsMatch(address[^1], @"^\d{5} .+$"), "deutsche Empfängeranschrift");
        s.BuyerLine = address[0]; s.Buyer = string.Join(" ", address[..^2]);
        s.Street = address[^2]; s.Zip = address[^1][..5]; s.City = address[^1][6..];
        void Dispatch(string text)
        {
            var match = Regex.Match(text, @"^Lieferschein-Nr.: (\d+) vom (\d{2}\.\d{2}\.\d{4}) / .+ \(Leistungsdatum\)$");
            Check(match.Success && !s.Deliveries.Any(d => d.Number == match.Groups[1].Value), "Lieferschein und Leistungsdatum");
            s.Deliveries.Add((match.Groups[1].Value, Day(match.Groups[2].Value), text));
        }
        Dispatch(Col(480));
        s.Dispatch = s.Deliveries[0].Number; s.Delivery = s.Deliveries[0].Date;
        var refs = new[] { 594, 583, 572, 561 }.Where(y => Col(y, 360, 450) is not ("Steuernummer:" or "Bestelldatum:") && Col(y,360) != "").ToArray();
        foreach (int y in refs)
        {
            if (Col(y,360,450) == "Lieferanten-Nr.:") s.Supplier = Col(y,450);
            if (Col(y,360,450) == "Kunden-Nr.:") s.Customer = Col(y,450);
        }
        s.OtherReferences = refs.Where(y => Col(y,360,450) != "Lieferanten-Nr.:").Select(y => Col(y,360,450) + " " + Col(y,450)).ToArray();
        string pendingNote = "";
        int lastDispatchStart = 0;
        int state = 0;
        foreach (int y in rows.Keys.Where(y => y < 480 && y > 45).OrderDescending())
        {
            string row = Col(y), label = Col(y, 290, 410);
            if (row == "") continue;
            bool pricedLine = state == 0 && Regex.IsMatch(Col(y, 0, 105), @"^\d+$");
            Check(pendingNote == "" || pricedLine, "nach „Alternativ:“ muss unmittelbar eine bepreiste Position folgen");
            if (state == 0 && row == "Alternativ:" && Col(y, 0, 150) == row && s.Items.Count == lastDispatchStart)
                pendingNote = row;
            else if (state == 0 && row.StartsWith("Lieferschein-Nr.:"))
            {
                Check(s.Items.Count > lastDispatchStart, "Lieferschein ohne Position");
                lastDispatchStart = s.Items.Count;
                Dispatch(row);
            }
            else if (pricedLine)
            {
                var qty = Col(y, 105, 149);
                Check(Regex.IsMatch(qty, @"^[0-9]+(?:,[0-9]+)?$"), "Mengenangabe");
                var unit = Col(y, 149, 190);
                var code = unit switch
                {
                    "Stck" => QuantityCodes.H87,
                    "ea" => QuantityCodes.C62,
                    _ => throw new InvalidDataException("Nicht unterstützte Einheit in der Rechnungsposition.")
                };
                var item = new Item(Col(y, 0, 105), decimal.Parse(qty, De), unit, code, Col(y, 190, 410), Money(Col(y, 410, 490)), Money(Col(y, 490)))
                {
                    PositionNote = pendingNote
                };
                pendingNote = "";
                Check(item.Quantity > 0 && item.Article != "" && (!item.BillingUnit || item.Quantity == 1)
                    && Math.Round(item.Price * item.Quantity, 2, MidpointRounding.AwayFromZero) == item.Amount, "Position, Einheit oder Einzelpreis");
                item.DispatchText = s.Deliveries[^1].Text;
                s.Items.Add(item);
            }
            else if (state == 0 && s.Items.Count > 0 && Col(y, 0, 190) == "" && Col(y, 190, 205) != "" && !row.Contains('€'))
                s.Items[^1].Details.Add(row);
            else if (state == 0 && label == "Summe") { Check(Money(Col(y, 490)) == s.Items.Sum(i => i.Amount), "Zwischensumme"); state = 1; }
            else if (state == 1 && label == "Porto und Verpackung") { s.Freight = Money(Col(y, 490)); state = 2; }
            else if (state is 0 or 2 && label == "Rechnungsbetrag netto") { s.Net = Money(Col(y, 490)); state = 3; }
            else if (state == 3)
            {
                if (Regex.Matches(label, "%").Count != 1 || !Regex.IsMatch(label, @"(?<![\d.,])19\s*%"))
                    throw new InvalidDataException("Nur Rechnungen mit einheitlich 19 % Umsatzsteuer werden unterstützt.");
                s.Tax = Money(Col(y, 490));
                state = 4;
            }
            else if (state == 4 && label == "Rechnungsbetrag brutto") { s.Gross = Money(Col(y, 490)); state = 5; }
            else if (state == 5 && Col(y, 0, 170) == "Zahlungsbedingung:") { s.Terms = Col(y, 170); state = 6; }
            else if (state == 6 && Col(y, 0, 170) == ".") { s.Terms += "\n" + Col(y, 170); state = 7; }
            else Check(false, "unerwartete Zeile im Positions- oder Summenbereich");
        }
        Check(s.Items.Count > lastDispatchStart, "Lieferschein ohne Position");
        s.Reference = string.Join("\n", s.Deliveries.Select(d => d.Text));
        if (s.Deliveries.Count == 1) foreach (var item in s.Items) item.DispatchText = "";
        Check(state >= 6 && s.Terms != "" && s.Items.Count > 0 && s.Items.All(i => i.Details.Count > 0)
            && s.Items.DistinctBy(i => i.Id).Count() == s.Items.Count, "Positionen und Zahlungsbedingungen");
        Check(s.Items.Sum(i => i.Amount) + s.Freight == s.Net && Math.Round(s.Net * .19m, 2, MidpointRounding.AwayFromZero) == s.Tax && s.Net + s.Tax == s.Gross, "Nettosumme, Steuer oder Gesamtbetrag");
        return s;
    }
}
