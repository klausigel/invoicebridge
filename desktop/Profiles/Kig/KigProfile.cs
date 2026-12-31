// SPDX-License-Identifier: AGPL-3.0-or-later
#if !HASSFA && !PILOT_TEST
using System.Xml.Linq;
using Kig.InvoiceBridge;
using s2industries.ZUGFeRD;
using Bridge = Kig.InvoiceBridge.Program;

sealed class KigProfile : IPdfProfile
{
    public string DisplayName => "KIG · Einzelrechnung";
    public bool Matches(UglyToad.PdfPig.Content.Page page) => KigInvoice.Matches(page);
    public void VerifyHeader(RgbRaster page) { } // The KIG reader checks the printed sender, footer and bank block.

    public Invoice ReadPdf(string path, LocalProfile? company)
    {
        if (company == null)
            throw new InvalidDataException("KIG-Rechnung erkannt. Bitte zuerst die bestätigten Firmendaten unter Einstellungen speichern und die PDF erneut auswählen.");
        var seller = company.Validate(company.TaxId);
        Bridge.Snapshot data;
        try
        {
            data = KigInvoice.Read(path, seller.Account, authorized: true, desktop: true, accounts: seller.Book!.Entries.Select(e =>
                new PaymentDetails(e.Iban, seller.Name, e.Bic, "")).ToArray())
                ?? throw new InvalidDataException("Die KIG-Einzelrechnung konnte nicht gelesen werden.");
        }
        catch (BridgeException e) { throw new InvalidDataException(e.Message); }
        if (seller.VatId != null && seller.VatId != data.VatId) throw new InvalidDataException("USt-IdNr. der KIG-Rechnung weicht ab.");
        if (data.FiscalNumber != company.TaxId || data.SellerPostcode != seller.Zip ||
            !string.Equals(data.SellerCity, seller.City, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(KigInvoice.StreetKey(data.SellerStreet), KigInvoice.StreetKey(seller.Street), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Steuernummer oder Anschrift der KIG-Rechnung weicht von den Firmendaten ab.");

        var item = new Item("1", data.Quantity, "Stück", QuantityCodes.H87, "", data.Price, data.LineNet);
        item.Details.AddRange([data.ItemName, data.Description]);
        return new KigDocument(data, seller)
        {
            Number = data.Number, Date = data.Date, TaxId = data.FiscalNumber,
            Buyer = data.Buyer, Street = data.BuyerStreet, Zip = data.BuyerPostcode, City = data.BuyerCity,
            Reference = "Referenz: " + data.PrintedReference, OtherReferences = ["USt-IdNr. " + data.VatId],
            Items = [item], Net = data.Net, Tax = data.Tax, Gross = data.Gross, TaxPercent = data.Rate,
            Terms = data.Terms, Source = File.ReadAllBytes(path)
        };
    }

    // Use the existing KIG writer and reference checks. Only show a service date explicitly printed in the item.
    sealed class KigDocument(Bridge.Snapshot data, Seller verified) : Invoice
    {
        internal override string DeliveryDates => data.Delivery?.ToString("dd.MM.yyyy") ?? "";
        internal override PaymentDetails PrintedAccount => data.Payment;
        internal override void VerifySeller(Seller seller)
        {
            if (seller != verified)
                throw new InvalidDataException("Firmendaten geändert. Bitte die KIG-Rechnung erneut einlesen.");
        }

        internal override void Write(string path, Seller seller)
        {
            VerifySeller(seller);
            Bridge.WriteXml(data, path);
        }

        internal override void VerifyXml(XDocument doc, Seller seller)
        {
            VerifySeller(seller);
            Bridge.CheckXml(data, doc);
            var buyer = doc.Descendants().Single(e => e.Name.LocalName == "BuyerTradeParty");
            bool BuyerHas(string field, string value) => buyer.Descendants().Single(e => e.Name.LocalName == field).Value == value;
            if (!BuyerHas("LineOne", data.BuyerStreet) || !BuyerHas("PostcodeCode", data.BuyerPostcode) ||
                !BuyerHas("CityName", data.BuyerCity))
                throw new InvalidDataException("Empfängeranschrift im XML weicht ab.");
            var party = doc.Descendants().Single(e => e.Name.LocalName == "SellerTradeParty");
            bool Has(string field, string value) => party.Descendants().Any(e => e.Name.LocalName == field && e.Value == value);
            if (!Has("ID", data.VatId) || !Has("ID", TaxId) || !Has("LineOne", data.SellerStreet) ||
                !Has("PostcodeCode", data.SellerPostcode) || !Has("CityName", data.SellerCity))
                throw new InvalidDataException("KIG-Ausstellerdaten im XML weichen ab.");
        }
    }
}
#endif
