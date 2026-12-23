// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Kig.InvoiceBridge;
using Bridge = Kig.InvoiceBridge.Program;

static class Pipeline
{
    internal static ToolPaths Tools()
    {
        var installed = Path.Combine(AppContext.BaseDirectory, "tools");
        if (Directory.Exists(installed)) return Resolve(installed, @"java\bin\java.exe");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, ".tools"))) root = root.Parent;
        if (root == null) throw new InvalidDataException("Lokaler Werkzeugordner .tools fehlt.");
        return Resolve(Path.Combine(root.FullName, ".tools"), @"temurin-jre21.0.13\jdk-21.0.13+9-jre\bin\java.exe");
    }

    static ToolPaths Resolve(string t, string java)
    {
        return new(Path.Combine(t, java),
            Path.Combine(t, @"ghostscript-10.08.0\bin\gswin64c.exe"), Path.Combine(t, @"ghostscript-10.08.0\iccprofiles\default_rgb.icc"),
            Path.Combine(t, "Mustang-CLI-2.26.0.jar"), Path.Combine(t, @"verapdf\bin\cli-1.30.3.jar"));
    }
    // Preserve all offsets in the classic trailer and uncompressed XMP.
    static void Patch(byte[] bytes, string pattern, Func<Match, string> replace)
    {
        var hits = Regex.Matches(Encoding.Latin1.GetString(bytes), pattern);
        if (hits.Count != 1) throw new InvalidDataException("Unerwartete PDF-Metadaten.");
        var hit = hits[0];
        var value = replace(hit);
        if (value.Length != hit.Length) throw new InvalidOperationException();
        Encoding.Latin1.GetBytes(value).CopyTo(bytes, hit.Index);
    }
    internal static async Task<byte[]> Convert(Invoice s, Seller seller, Action<string> progress)
    {
        var t = Tools();
        var temp = Directory.CreateTempSubdirectory("InvoiceBridge-");
        try
        {
            string P(string name) => Path.Combine(temp.FullName, name);
            var xml = P("factur-x.xml");
            progress("CII");
            s.Write(xml, seller);
            if (!Bridge.CheckSchema(t.Mustang, xml)) throw new InvalidDataException("CII-Schema ungültig.");
            progress("EN 16931");
            if (!await Bridge.CheckMustangAsync(t.Java, t.Mustang, xml, P("xml"), default)) throw new InvalidDataException("EN 16931 ungültig.");
            var bytes = s.Source.ToArray();
            Patch(bytes, @"/Info\s+\d+\s+0\s+R", m => new string(' ', m.Length));
            File.WriteAllBytes(P("input.pdf"), bytes);
            progress("PDF/A-3b und Hybridstruktur");
            var result = await Bridge.CombineChecked(t, P("input.pdf"), xml, temp.FullName, progress, default, path =>
            {
                var data = File.ReadAllBytes(path);
                Patch(data, @"pdfaid:conformance(?:>U<|=""U"")", m => m.Value.Replace("U", "B"));
                File.WriteAllBytes(path, data);
            });
            var doc = XDocument.Load(P("extracted.xml"));
            decimal Amount(string field) => (decimal)doc.Descendants().Last(e => e.Name.LocalName == field);
            if (Amount("TaxBasisTotalAmount") != s.Net || Amount("TaxTotalAmount") != s.Tax || Amount("GrandTotalAmount") != s.Gross ||
                Amount("DuePayableAmount") != s.Gross || Amount("LineTotalAmount") != s.Net - s.Freight ||
                (s.Freight > 0 && Amount("ChargeTotalAmount") != s.Freight))
                throw new InvalidDataException("XML-Beträge weichen ab.");
            bool Has(string field, string value) => doc.Descendants().Any(e => e.Name.LocalName == field && e.Value == value);
            var party = doc.Descendants().Single(e => e.Name.LocalName == "SellerTradeParty");
            bool SellerField(string field, string value) => party.Descendants().Any(e => e.Name.LocalName == field && e.Value == value);
            if (!SellerField("Name",seller.Name) || !SellerField("LineOne",seller.Street) ||
                !SellerField("PostcodeCode",seller.Zip) || !SellerField("CityName",seller.City) ||
                !SellerField("ID",s.TaxId) || (seller.Account.Bic.Length > 0 && !Has("BICID",seller.Account.Bic)))
                throw new InvalidDataException("Aussteller oder Bankangaben im XML weichen vom Profil ab.");
            var lines = doc.Descendants().Where(e => e.Name.LocalName == "IncludedSupplyChainTradeLineItem").ToArray();
            if (lines.Length != s.Items.Count || !lines.Zip(s.Items).All(pair =>
            {
                bool Same(string field, string expected) => pair.First.Descendants().Any(n => n.Name.LocalName == field && n.Value == expected);
                return Same("LineID", pair.Second.Id) && Same("SellerAssignedID", pair.Second.Article) &&
                    Same("Description", pair.Second.Description) &&
                    (decimal)pair.First.Descendants().Single(n => n.Name.LocalName == "LineTotalAmount") == pair.Second.Amount;
            })) throw new InvalidDataException("XML-Positionen oder Lieferscheinzuordnung weichen ab.");
            if (!Has("ID", s.Number) || !Has("DateTimeString", s.Date.ToString("yyyyMMdd")) ||
               !doc.Descendants().Where(e => e.Name.LocalName == "ActualDeliverySupplyChainEvent").Descendants().Any(e => e.Name.LocalName == "DateTimeString" && e.Value == s.Deliveries.Max(d => d.Date).ToString("yyyyMMdd")) || !Has("IssuerAssignedID", s.Order) ||
               s.Deliveries.Any(d => !Has("Content", d.Text)) || !Has("Description", s.Terms) || !Has("IBANID", seller.Account.Iban))
                throw new InvalidDataException("XML-Referenzen oder Zahlungsdaten weichen ab.");
            using (var pdf = UglyToad.PdfPig.PdfDocument.Open(result))
            {
                if (pdf.NumberOfPages != 1 || !pdf.GetPage(1).Text.Contains(s.Number))
                    throw new InvalidDataException("Rechnungsnummer nicht mehr als Text lesbar.");
            }
            progress("Bildvergleich");
            File.WriteAllBytes(P("original.pdf"), s.Source);
            await Task.WhenAll(
                Bridge.Render(t, P("original.pdf"), P("a.ppm"), "original", default),
                Bridge.Render(t, result, P("b.ppm"), "final", default));
            new PaymentDetails("", "", "", "").VerifyRendered(P("a.ppm"), P("b.ppm"), 0, "", false, false);
            return File.ReadAllBytes(result);
        }
        finally { temp.Delete(true); }
    }
}
