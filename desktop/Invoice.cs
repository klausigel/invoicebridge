// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Xml.Linq;
using s2industries.ZUGFeRD;
using Kig.InvoiceBridge;

record Seller(string Name, string Street, string Zip, string City, PaymentDetails Account, AccountBook? Book = null, string? VatId = null);
record Item(string Id, decimal Quantity, string Unit, QuantityCodes UnitCode, string Article, decimal Price, decimal Amount)
{
    public bool BillingUnit => UnitCode == QuantityCodes.C62;
    public string DispatchText { get; set; } = "";
    public string PositionNote { get; init; } = "";
    public string Description => (PositionNote == "" ? "" : PositionNote + "\n") + string.Join("\n", Details.Prepend("Einheit: " + Unit).Concat(DispatchText == "" ? [] : new[] { DispatchText }));
    public List<string> Details { get; } = [];
}
class Invoice
{
    internal string OrderLine = "", OutputName = "", Customer = "", BuyerLine = "";
    internal List<(string Number, DateTime Date, string Text)> Deliveries = [];
    internal virtual string DeliveryDates => string.Join(", ", Deliveries.Select(d => d.Date.ToString("dd.MM.yyyy")).Distinct());
    internal string[] OtherReferences = [];
    internal string Supplier = "", Number = "", Buyer = "", Street = "", Zip = "", City = "", TaxId = "", Order = "", Dispatch = "", Reference = "", Terms = "";
    internal DateTime Date, Ordered, Delivery;
    internal decimal Net, Tax, Gross, Freight;
    internal List<Item> Items = [];
    internal byte[] Source = [];
    internal required decimal TaxPercent { get; init; }

    internal virtual PaymentDetails? PrintedAccount => null;
    internal virtual void VerifySeller(Seller seller) { }

    internal virtual void VerifyXml(XDocument doc, Seller seller)
    {
        var s = this;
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
    }

    internal virtual void Write(string path, Seller seller)
    {
        var doc = InvoiceDescriptor.CreateInvoice(Number, Date, CurrencyCodes.EUR);
        doc.Type = InvoiceType.Invoice;
        // A missing buyer-assigned supplier number must not become a fictitious
        // number. Use the verified fiscal identifier as an unqualified seller ID.
        doc.SetSeller(seller.Name, seller.Zip, seller.City, seller.Street, CountryCodes.DE, id: Supplier == "" ? TaxId : Supplier);
        doc.AddSellerTaxRegistration(TaxId, TaxRegistrationSchemeID.FC);
        doc.SetBuyer(Buyer, Zip, City, Street, CountryCodes.DE);
        doc.SetBuyerOrderReferenceDocument(Order, Ordered);
        if (Deliveries.Count == 1) doc.SetDeliveryNoteReferenceDocument(Dispatch, Delivery);
        // BT-72 records completion. Keep all original references and dates per line.
        doc.ActualDeliveryDate = Deliveries.Max(d => d.Date);
        foreach (var delivery in Deliveries) doc.AddNote(delivery.Text);
        foreach (var note in OtherReferences) doc.AddNote(note);
        doc.AddNote($"Bestellung {Order} vom {Ordered:dd.MM.yyyy}");
        doc.AddTradePaymentTerms(Terms);
        var bank = seller.Account;
        bank.Validate(seller.Name, true);
        doc.SetPaymentMeans(PaymentMeansTypeCodes.SEPACreditTransfer);
        doc.AddCreditorFinancialAccount(bank.Iban, bank.Bic, name: bank.Beneficiary);
        foreach (var i in Items)
            doc.AddTradeLineItem(lineID: i.Id, name: i.Details[0], description: i.Description, sellerAssignedID: i.Article,
                netUnitPrice: i.Price, unitCode: i.UnitCode, unitQuantity: 1, billedQuantity: i.Quantity,
                lineTotalAmount: i.Amount, taxType: TaxTypes.VAT, categoryCode: TaxCategoryCodes.S, taxPercent: TaxPercent);
        if (Freight > 0) doc.AddTradeCharge(null, CurrencyCodes.EUR, Freight, "Porto und Verpackung", TaxTypes.VAT, TaxCategoryCodes.S, TaxPercent);
        doc.AddApplicableTradeTax(Net, TaxPercent, Tax, TaxTypes.VAT, TaxCategoryCodes.S);
        doc.SetTotals(lineTotalAmount: Net - Freight, chargeTotalAmount: Freight, allowanceTotalAmount: 0, taxBasisAmount: Net, taxTotalAmount: Tax, grandTotalAmount: Gross, totalPrepaidAmount: 0, duePayableAmount: Gross, roundingAmount: 0);
        doc.Save(path, ZUGFeRDVersion.Version23, Profile.Comfort);
        Kig.InvoiceBridge.Program.RemoveUtf8Bom(path);
    }
}
