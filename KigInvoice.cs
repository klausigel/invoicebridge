// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace Kig.InvoiceBridge;

// HTTP retains the original commission template. Desktop allows one priced item with continuations.
internal static class KigInvoice
{
    static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    const string Money = @"(?:[0-9]{1,9}|[0-9]{1,3}(?:\.[0-9]{3}){1,2}),[0-9]{2}";
    const string Bank = @"^Kontoinhaber:\s*(?<holder>.+?)\s*·\s*IBAN:\s*(?<iban>(?:NL|DE)[0-9]{2}[ A-Z0-9]+?)\s*·\s*BIC:\s*(?<bic>[A-Z]{4}(?:NL|DE)[A-Z0-9]{2}(?:[A-Z0-9]{3})?)$";
    const string Immediate = "Der Rechnungsbetrag ist sofort fällig. Bitte überweisen Sie den Betrag auf folgendes Konto:";

    internal static bool Matches(Page page) => BodyOffset(page, page.GetWords().ToArray(), true) != null;

    static int? BodyOffset(Page page, Word[] words, bool desktop)
    {
        bool Label(string pattern, double top, double bottom) => Lines(words.Where(w =>
            w.BoundingBox.Left >= 50 && w.BoundingBox.Right <= 560 &&
            page.Height - w.BoundingBox.Top >= top && page.Height - w.BoundingBox.Bottom <= bottom))
            .Any(line => Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        // The short recipient block moves the entire invoice body up one line.
        // Match all three anchors together, never individual widened search windows.
        bool Fits(int dy) => Label(@"^Rechnungsnr\s*\.", 305 + dy, 330 + dy) &&
            Label(@"^Anzahl\s+Artikel", 373 + dy, 403 + dy) &&
            Label(@"^Nettobetrag\s+in\s+EUR", 442 + dy, (desktop ? 670 : 465) + dy);
        bool regular = Fits(0), compact = desktop && Fits(-20);
        return regular == compact ? null : regular ? 0 : -20;
    }

    internal static Program.Snapshot? Read(string file, PaymentDetails payment, bool authorized,
        bool desktop = false, IReadOnlyList<PaymentDetails>? accounts = null) =>
        ReadCore(file, payment, authorized, desktop, accounts, false);

    // Draft only. Never used by the conversion path.
    internal static Program.Snapshot? ReadSample(string file) =>
        ReadCore(file, null, true, true, null, true);

    static Program.Snapshot? ReadCore(string file, PaymentDetails? payment, bool authorized,
        bool desktop, IReadOnlyList<PaymentDetails>? accounts, bool sample)
    {
        PdfDocument pdf;
        try { pdf = PdfDocument.Open(file); }
        catch { return null; }
        using (pdf)
        {
            if (pdf.NumberOfPages < 1) return null;
            var page = pdf.GetPage(1);
            var words = page.GetWords().ToArray();
            string[] Rows(double l, double t, double r, double b) => Lines(words.Where(w =>
                w.BoundingBox.Left >= l && w.BoundingBox.Right <= r &&
                page.Height - w.BoundingBox.Top >= t && page.Height - w.BoundingBox.Bottom <= b));
            if (BodyOffset(page, words, desktop) is not int dy) return null;
            if (!authorized) throw new BridgeException(14, "Diese Rechnungsvorlage ist dem angemeldeten Mandanten nicht zugeordnet.");
            if (pdf.NumberOfPages != 1)
                throw Bad("Die KIG-Datei enthält mehrere Seiten. Bitte eine einzelne Rechnung hochladen.");
            if (Math.Abs(page.Width - 595) > 1 || Math.Abs(page.Height - 842) > 1 ||
                pdf.Advanced.TryGetEmbeddedFiles(out var embedded) && embedded.Count != 0)
                throw Bad("Unterstützt wird eine normale einseitige KIG-PDF ohne eingebettete Dateien.");

            string One(double l, double t, double r, double b, string area)
            {
                var rows = Rows(l, t, r, b);
                if (rows.Length != 1) throw Bad("Der Bereich „" + area + "“ ist nicht eindeutig.");
                return rows[0];
            }
            Match Match(string pattern, string text, string area)
            {
                var result = Regex.Match(text, pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
                if (!result.Success) throw Bad("Der Bereich „" + area + "“ entspricht nicht der KIG-Einzelvorlage.");
                return result;
            }
            decimal Amount(string value) => decimal.Parse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, German);
            (string Postal, string City) City(string line, bool explicitCountry)
            {
                var m = Match((explicitCountry ? @"^DE(?:\s*[-–]\s*|\s+)" : "^") + @"([0-9]{5})\s+([^\d]+)$", line, "Anschrift");
                return (m.Groups[1].Value, m.Groups[2].Value);
            }

            var number = Match(@"^Rechnungsnr\s*\.\s*:\s*([0-9]{8}-[0-9]{5})$", One(55,304+dy,565,329+dy,"Rechnungsnummer"),"Rechnungsnummer").Groups[1].Value;
            if (!Rows(55,280+dy,150,309+dy).Any(line => line == "Rechnung") ||
                !DateTime.TryParseExact(One(470,280+dy,565,309+dy,"Rechnungsdatum"), "dd.MM.yyyy",
                    German, DateTimeStyles.None, out var date))
                throw Bad("Das Rechnungsdatum ist nicht eindeutig.");
            var printedReference = Match(@"^Referenz\s*:\s*(.{1,200})$", One(55,325+dy,565,362+dy,"Referenz"),"Referenz").Groups[1].Value;
            var sender = One(55,139,566,165,"Absender").Split('·', StringSplitOptions.TrimEntries);
            var footerRows = Rows(55,769,575,821);
            if (desktop && footerRows.Length != 2) throw Bad("Die Fußzeile muss Aussteller und Steuernummer eindeutig enthalten.");
            var footer = (desktop ? footerRows[0] : One(55,769,575,793,"Aussteller im Fußbereich")).Split('·', StringSplitOptions.TrimEntries);
            if (sender.Length != 3 || footer.Length != 3 ||
                !string.Equals(sender[0], footer[0], StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(StreetKey(sender[1]), StreetKey(footer[1]), StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(sender[2], footer[2], StringComparison.OrdinalIgnoreCase))
                throw Bad("Aussteller oder Anschrift sind nicht eindeutig zugeordnet.");
            var (sellerPost, sellerCity) = City(sender[2], false);
            var buyer = Rows(55,162,390,250);
            if (desktop ? buyer.Length is < 3 or > 5 || (dy != 0 && buyer.Length != 3) : buyer is not ["Firma", "NetProof GmbH", _, _])
                throw Bad("Die Empfängeranschrift entspricht nicht der unterstützten KIG-Einzelvorlage.");
            var (buyerPost, buyerCity) = City(buyer[^1], true);
            var buyerName = string.Join(" ", buyer[..^2].Skip(buyer[0] == "Firma" ? 1 : 0));
            if (buyerName.Length == 0 || !buyerName.Any(char.IsLetter) || !buyer[^2].Any(char.IsLetter))
                throw Bad("Name oder Straße des Empfängers fehlt.");

            var heading = string.Join(' ', Rows(55,377+dy,565,400+dy));
            Match(@"^Anzahl Artikel Einzelpreis\s*/\s*EUR Gesamtpreis\s*/\s*EUR$", heading, "Positionskopf");
            // Identify the boundaries by their printed labels. Never treat a price as a continuation.
            var rows = Groups(words).Select(row => new {
                Text = string.Join(" ", row.Select(w => w.Text)),
                Top = row.Min(w => page.Height - w.BoundingBox.Top),
                Bottom = row.Max(w => page.Height - w.BoundingBox.Bottom)
            }).ToArray();
            int Anchor(string prefix)
            {
                var indices = Enumerable.Range(0,rows.Length).Where(i =>
                    rows[i].Text.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).ToArray();
                if (indices.Length != 1) throw Bad("Die Angabe „" + prefix + "“ fehlt oder ist mehrfach vorhanden.");
                return indices[0];
            }
            int summary = desktop ? Anchor("Nettobetrag in EUR") : 0;
            if (desktop && (summary + 8 != rows.Length || Anchor("zzgl.") != summary+1 ||
                Anchor("Rechnungsbetrag in EUR") != summary+2 || Anchor(Immediate) != summary+3 ||
                Anchor("Kontoinhaber:") != summary+4 || Anchor("Umsatzsteuer-Identifikationsnummer") != summary+5))
                throw Bad("Summen, Zahlung und Fußzeile sind nicht eindeutig zugeordnet.");
            var boundary = desktop ? rows[summary].Top - 1 : 439;
            if (desktop && (Anchor("Rechnungsnr.") >= Anchor("Anzahl Artikel") ||
                summary <= Anchor("Anzahl Artikel") + 1))
                throw Bad("Rechnungskopf und Positionsblock sind nicht eindeutig.");
            var body = Rows(55,398+dy,565,boundary);
            if (desktop && words.Any(w => page.Height-w.BoundingBox.Top >= 398+dy && page.Height-w.BoundingBox.Bottom <= boundary &&
                    (w.BoundingBox.Left < 55 || w.BoundingBox.Right > 565 ||
                     (page.Height-w.BoundingBox.Top >= 420+dy && (w.BoundingBox.Left < 95 || w.BoundingBox.Right > 393)))))
                throw Bad("Zusätzliche Position oder abweichende Zahlungsangabe. Bitte den Beleg prüfen.");
            if (desktop ? body.Length != summary - Anchor("Anzahl Artikel") - 1 : body.Length != 2) throw Bad(desktop ? "Erwartet wird genau eine bepreiste Position." : "Erwartet wird genau eine Position mit dem ausgewiesenen Erlösanteil.");
            var quantity = Match(@"^([1-9][0-9]{0,5})$", One(55,399+dy,94,420+dy,"Menge"),"Menge");
            var item = One(96,399+dy,392,422+dy,"Artikel");
            var price = Amount(Match("^"+Money+"$", One(396,399+dy,488,422+dy,"Einzelpreis"),"Einzelpreis").Value);
            var line = Amount(Match("^"+Money+"$", One(495,399+dy,565,422+dy,"Positionsbetrag"),"Positionsbetrag").Value);
            var description = desktop ? string.Join(" ",body.Skip(1)) : Match(@"^50\s*% vom Verkaufserlös$", body[1], "Erlösanteil").Value;
            if (desktop && Regex.IsMatch(item, @"(?i)\b(?:Leistungsdatum|Lieferdatum)\b"))
                throw Bad("Datumsangabe im Artikelnamen ist nicht eindeutig.");
            var delivery = desktop ? ServiceDate(description) : null;
            decimal Total(string pattern, int offset, string area) =>
                Amount(Match(pattern + @"\s*:\s*(" + Money + ")$", desktop ? rows[summary+offset].Text : One(300,445+15*offset,565,466+15*offset,area),area).Groups[1].Value);
            var net = Total(@"^Nettobetrag in EUR",0,"Netto");
            var tax = Total(@"^zzgl\.\s*19\s*%\s*Mwst\.",1,"Umsatzsteuer");
            var gross = Total(@"^Rechnungsbetrag in EUR",2,"Brutto");
            var count = decimal.Parse(quantity.Value,CultureInfo.InvariantCulture);
            if (price <= 0 || count * price != line || line != net ||
                decimal.Round(net * .19m,2,MidpointRounding.AwayFromZero) != tax || net + tax != gross)
                throw Bad("Positionsbetrag, Umsatzsteuer oder Rundung stimmen nicht überein.");
            if ((desktop ? rows[summary+3].Text : One(50,511,575,535,"Fälligkeit")) != Immediate)
                throw Bad("Die Fälligkeit oder Zahlungsart ist nicht eindeutig.");
            if (!desktop && (Rows(50,495,575,511).Length != 0 || Rows(50,592,575,769).Any(row =>
                    Regex.IsMatch(row, @"(?i)Leistungs(?:datum|zeit|zeitraum)|Lieferdatum|\b(?:bezahlt|Vorauszahlung)\b"))))
                throw Bad("Eine zusätzliche Leistungs- oder Zahlungsaussage wird in dieser Vorlage nicht unterstützt.");

            double bankTop = desktop ? rows[summary+4].Top - 0.1 : 531;
            double bankBottom = desktop ? rows[summary+4].Bottom + 0.1 : 555;
            var bankWords = words.Where(w => page.Height-w.BoundingBox.Top >= bankTop && page.Height-w.BoundingBox.Bottom <= bankBottom).ToArray();
            bool AcrossBank(PdfRectangle b) => page.Height-b.Top < bankBottom && page.Height-b.Bottom > bankTop;
            if (bankWords.Any(w => w.Letters.Any(l => l.RenderingMode is TextRenderingMode.Neither or TextRenderingMode.NeitherClip)) ||
                page.GetImages().Any(img => AcrossBank(img.BoundingBox)) ||
                page.Paths.Any(path => path.IsFilled && path.GetBoundingRectangle() is {} bounds && AcrossBank(bounds)))
                throw Bad("Der KIG-Bankblock muss sichtbar und eindeutig als Text vorliegen.");
            var bankLine = One(50,bankTop,575,bankBottom,"Bankverbindung");
            var printed = Match(Bank, bankLine, "Bankverbindung");
            var allText = string.Join('\n', Lines(words));
            if (Regex.Matches(allText, @"\b(?:IBAN|BIC|SWIFT|Kontoinhaber)\s*:", RegexOptions.IgnoreCase).Count != 3 ||
                Regex.Matches(allText, @"(?<!\w)(?:NL[0-9]{2}(?:\s*[A-Z0-9]){14}|DE[0-9]{2}(?:\s*[0-9]){18})(?!\w)",RegexOptions.IgnoreCase).Count != 1)
                throw Bad("Mehrere oder unklare Bankangaben gefunden.");
            var iban = string.Concat(printed.Groups["iban"].Value.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
            var bic = printed.Groups["bic"].Value.ToUpperInvariant();
            var holder = printed.Groups["holder"].Value;
            if (sample) payment = new PaymentDetails(iban, holder, bic, "");
            else if (desktop) payment = accounts?.SingleOrDefault(a => a.Iban == iban);
            if (payment == null || (!desktop && !iban.StartsWith("NL",StringComparison.Ordinal)) ||
                !string.Equals(holder, sender[0], StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(holder, payment.Beneficiary, StringComparison.OrdinalIgnoreCase) ||
                iban != payment.Iban || BicComparisonKey(bic) != BicComparisonKey(payment.Bic))
                throw new BridgeException(15, "Die lesbare Bankverbindung oder der Kontoinhaber widerspricht dem KIG-Profil.");
            var visiblePayment = payment with { Iban = iban, Bic = bic, Beneficiary = sender[0] };
            visiblePayment.Validate(sender[0]);
            var vat = Match(@"^Umsatzsteuer-Identifikationsnummer\s*:\s*(DE[0-9]{9})$",
                desktop ? rows[summary+5].Text : One(50,557,575,582,"Umsatzsteuer-ID"),"Umsatzsteuer-ID").Groups[1].Value;
            var fiscal = Match(@"\bSteuernummer\s*:\s*([0-9]{2}/[0-9]{3}/[0-9]{5})$",
                desktop ? footerRows[1] : One(55,791,575,815,"Steuernummer"),"Steuernummer").Groups[1].Value;

            return new Program.Snapshot(number, date, delivery, sender[0], footer[1], sellerPost, sellerCity, vat,
                buyerName, buyer[^2], buyerPost, buyerCity, item, description, count, price, line, 19, net, tax, gross,
                "Sofort fällig per Überweisung.", new(), visiblePayment)
            {
                DueDate = date, PrintedReference = printedReference, FiscalNumber = fiscal
            };
        }
    }

    static DateTime? ServiceDate(string description)
    {
        // Only a single, explicit trailing date is supported. Preserve the printed text.
        var suffix = Regex.Match(description, @";\s*Leistungsdatum\s*:\s*([0-9]{2}\.[0-9]{2}\.[0-9]{4})$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var rest = suffix.Success ? description[..suffix.Index] : description;
        if (Regex.IsMatch(rest, @"(?i)\d+,\d{2}\s*(?:€|EUR)|\b(?:Skonto|Rabatt|Vorauszahlung|bezahlt|Lieferdatum)\b"))
            throw Bad("Zusätzliche Position oder abweichende Zahlungsangabe. Bitte den Beleg prüfen.");
        if (rest.Contains("Leistungsdatum", StringComparison.OrdinalIgnoreCase))
            throw Bad("Das Leistungsdatum ist nicht eindeutig. Bitte die Artikelbeschreibung prüfen.");
        if (!suffix.Success) return null;
        if (!DateTime.TryParseExact(suffix.Groups[1].Value, "dd.MM.yyyy", German, DateTimeStyles.None, out var date))
            throw Bad("Das angegebene Leistungsdatum ist ungültig.");
        return date;
    }

    static string BicComparisonKey(string bic) =>
        bic.Length == 11 && bic.EndsWith("XXX", StringComparison.Ordinal) ? bic[..8] : bic;

    internal static string StreetKey(string street) =>
        Regex.Replace(street, @"(?:str\.|straße)(?=\s+[0-9])", "strasse", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static string[] Lines(IEnumerable<Word> words) =>
        Groups(words).Select(row => string.Join(" ",row.Select(w => w.Text))).ToArray();

    static IEnumerable<Word[]> Groups(IEnumerable<Word> words)
    {
        var rows = new List<List<Word>>();
        foreach (var word in words.OrderByDescending(w => w.BoundingBox.Bottom))
        {
            var row = rows.FirstOrDefault(r => Math.Abs(r[0].BoundingBox.Bottom - word.BoundingBox.Bottom) < 3.1);
            if (row == null) rows.Add([word]);
            else row.Add(word);
        }
        return rows.Select(r => r.OrderBy(w => w.BoundingBox.Left).ToArray());
    }
    static BridgeException Bad(string message) => new(11, message);
}
