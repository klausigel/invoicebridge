// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

sealed record BeosysCsvInvoice(string[] Header, List<string[]> Lines, string[] Total) : ICsvInvoice
{
    public string Number => Header[2];
    static InvalidDataException Bad(string reason) => new("CSV: " + reason);
    internal static List<BeosysCsvInvoice> Parse(byte[] bytes)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { throw Bad("Bitte den Export als UTF-8 speichern."); }
        if (text.Any(c => char.IsControl(c) && c is not '\n' and not '\r')) throw Bad("Ungültige Zeichen.");
        using var parser = new TextFieldParser(new StringReader(text));
        parser.SetDelimiters(",");
        var result = new List<BeosysCsvInvoice>();
        string[] Next()
        {
            var n = parser.LineNumber;
            try
            {
                if (parser.ReadFields() is { Length: 10 } row) return row;
            }
            catch (MalformedLineException) { }
            throw Bad($"Zeile {n} ist unvollständig. Bitte den unveränderten Export mit zehn Spalten verwenden.");
        }
        while (!parser.EndOfData)
        {
            if (result.Count == 50) throw Bad("Bitte höchstens 50 Rechnungen je Export auswählen.");
            var a = Next();
            if (a[0] != "A" || a[1] != "I" || !Regex.IsMatch(a[2], @"^[0-9]{5}$") || a.Skip(8).Any(x => x != ""))
                throw Bad("Rechnungskopf fehlt oder ist unbekannt. Bitte den Export mit A-, B- und C-Zeilen wählen.");
            var lines = new List<string[]>();
            var row = Next();
            while (row[0] == "B")
            {
                lines.Add(row);
                row = Next();
            }
            if (row[0] != "C" || lines.Count == 0 || row.Skip(4).Any(x => x != ""))
                throw Bad("Positionen oder Abschlusszeile fehlen. Bitte den Export neu erstellen.");
            result.Add(new(a, lines, row));
        }
        if (result.Count == 0) throw Bad("Keine Rechnungen gefunden.");
        return result;
    }

    public void Verify(Invoice pdf)
    {
        static void Check(bool ok, string field)
        {
            if (!ok) throw new InvalidDataException("CSV und PDF stimmen nicht überein: " + field + ". Bitte Original und Export prüfen.");
        }
        static decimal Value(string value)
        {
            if (!Regex.IsMatch(value, @"^[0-9]+(?:\.[0-9]{1,6})?$") ||
                !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                throw Bad("Ungültige Zahl. Bitte die unveränderte CSV verwenden.");
            return number;
        }
        Check(Number == pdf.Number, "Rechnungsnummer");
        Check(Header[3] == pdf.Date.ToString("dd.MM.yyyy"), "Rechnungsdatum");
        Check(Header[4] == pdf.OrderLine || Header[4] == pdf.Order, "Bestellung");
        Check(Header[5] == pdf.BuyerLine && Header[7] != "" && Header[7] == pdf.Customer, "Empfänger oder Kundennummer");
        Check(Header[6].Split(',', StringSplitOptions.TrimEntries).SequenceEqual(pdf.Deliveries.Select(d => d.Number)), "Lieferscheine");
        Check(Lines.Count == pdf.Items.Count, "Anzahl der Positionen");
        for (int i = 0; i < Lines.Count; ++i)
        {
            var b = Lines[i];
            var item = pdf.Items[i];
            Check(b[1] == item.Id && b[2] == item.Article && b[3] == item.Details[0] && b[4] == item.Unit,
                $"Artikel, Bezeichnung oder Einheit in Position {i+1}");
            Check(Value(b[5]) == item.Quantity && Value(b[6]) == item.Price && Value(b[7]) == item.Amount,
                $"Menge oder Betrag in Position {i+1}");
            // The export rounds exact half cents in both directions. Totals must match exactly.
            var lineTax = Value(b[9]);
            Check(Value(b[8]) == 19 && lineTax == Math.Round(lineTax, 2) && Math.Abs(lineTax - item.Amount * .19m) <= .005m,
                $"Umsatzsteuer in Position {i+1}");
        }
        Check(Value(Total[1]) == pdf.Net, "Netto einschließlich Versandkosten");
        Check(Value(Total[2]) == pdf.Tax, "Umsatzsteuer");
        Check(Value(Total[3]) == pdf.Gross, "Gesamtbetrag");
    }
}
