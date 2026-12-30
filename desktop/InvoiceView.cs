// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Kig.InvoiceBridge;

sealed class InvoiceView
{
    const string Cii = "urn:un:unece:uncefact:data:standard:";
    const string Ubl = "urn:oasis:names:specification:ubl:schema:xsd:";
    static readonly XNamespace R = Cii + "CrossIndustryInvoice:100", A = Cii + "ReusableAggregateBusinessInformationEntity:100",
        U = Cii + "UnqualifiedDataType:100", B = Ubl + "CommonBasicComponents-2", G = Ubl + "CommonAggregateComponents-2";
    static string V(XElement? x) => x?.Value.Trim() ?? "";
    static string Date(string v) => DateOnly.TryParseExact(v, ["yyyyMMdd", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var date) ? date.ToString("dd.MM.yyyy") : v;
    static string Join(params string[] fields) => string.Join(" ", fields.Where(s => s.Length > 0));
    static IEnumerable<XElement> Many(XElement? parent, XName name) => parent?.Elements(name) ?? [];
    record Party(string Name, string Street, string City, string Country, string Vat, string Contact);
    record Item(string Name, string Detail, string Quantity, string Unit, string Price, string Rate, string Amount);
    record Account(string Code, string Holder, string Iban, string Bic)
    {
        public bool Invalid
        {
            get
            {
                var id = Iban.Replace(" ", "").ToUpperInvariant();
                if (!id.StartsWith("DE", StringComparison.Ordinal) && !id.StartsWith("NL", StringComparison.Ordinal)) return false;
                try { new PaymentDetails(id, Holder, Bic.ToUpperInvariant(), "").Validate(Holder, true); }
                catch (InvalidDataException) { return true; }
                return false;
            }
        }
    }
    public string Syntax { get; }
    public string Profile { get; }
    public string Number { get; }
    public string Issued { get; }
    public string DueDate { get; }
    public string Currency { get; }
    public string Type { get; }
    public string Order { get; }
    public string BuyerReference { get; }
    public string Delivery { get; }
    public string Reference { get; }
    public string Terms { get; }
    public string[] Notes { get; }
    public string Net { get; }
    public string Tax { get; }
    public string Gross { get; }
    public string Due { get; }
    public string Paid { get; }
    public string Charges { get; }
    public string Discount { get; }
    public object Seller { get; }
    public object Buyer { get; }
    public object[] Items { get; }
    public object[] Taxes { get; }
    public object[] Accounts { get; }
    public string Guide { get; }
    public bool OtherPayee { get; }
    public bool ConflictingReferences { get; }
    public bool ConflictingDates { get; }
    public bool CreditNote { get; }
    readonly bool unambiguous;

    internal static InvoiceView Parse(byte[] xml)
    {
        using var stream = new MemoryStream(xml);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 1048576
        });
        while (reader.Read())
            if (reader.Depth > 64 || reader.NodeType == XmlNodeType.ProcessingInstruction)
                throw new InvalidDataException("Diese XML enthält nicht unterstützte Anweisungen oder zu viele Ebenen.");
        stream.Position = 0;
        using var safe = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var root = XElement.Load(safe);
        if (root.Name != R + "CrossIndustryInvoice" && root.Name != XName.Get("Invoice", Ubl + "Invoice-2") &&
            root.Name != XName.Get("CreditNote", Ubl + "CreditNote-2"))
            throw new InvalidDataException("Keine unterstützte E-Rechnung. Bitte CII- oder UBL-Rechnungsdaten auswählen.");
        return new(root);
    }

    InvoiceView(XElement root)
    {
        bool cii = root.Name.Namespace == R, credit = root.Name.LocalName == "CreditNote";
        if (cii)
        {
            Syntax = "CII";
            Guide = V(root.Element(R + "ExchangedDocumentContext")?.Element(A + "GuidelineSpecifiedDocumentContextParameter")?.Element(A + "ID"));
            var head = root.Element(R + "ExchangedDocument");
            var trade = root.Element(R + "SupplyChainTradeTransaction");
            var agreement = trade?.Element(A + "ApplicableHeaderTradeAgreement");
            var settlement = trade?.Element(A + "ApplicableHeaderTradeSettlement");
            var total = settlement?.Element(A + "SpecifiedTradeSettlementHeaderMonetarySummation");
            var terms = settlement?.Element(A + "SpecifiedTradePaymentTerms");
            Number = V(head?.Element(A + "ID"));
            Type = V(head?.Element(A + "TypeCode"));
            Issued = Date(V(head?.Element(A + "IssueDateTime")?.Element(U + "DateTimeString")));
            DueDate = Date(V(terms?.Element(A + "DueDateDateTime")?.Element(U + "DateTimeString")));
            Delivery = Date(V(trade?.Element(A + "ApplicableHeaderTradeDelivery")?.Element(A + "ActualDeliverySupplyChainEvent")?.Element(A + "OccurrenceDateTime")?.Element(U + "DateTimeString")));
            Currency = V(settlement?.Element(A + "InvoiceCurrencyCode"));
            Order = V(agreement?.Element(A + "BuyerOrderReferencedDocument")?.Element(A + "IssuerAssignedID"));
            BuyerReference = V(agreement?.Element(A + "BuyerReference"));
            Reference = V(settlement?.Element(A + "PaymentReference"));
            Terms = string.Join("\n", Many(settlement, A + "SpecifiedTradePaymentTerms").Select(t => V(t.Element(A + "Description"))));
            Notes = Many(head, A + "IncludedNote").Select(n => V(n.Element(A + "Content"))).ToArray();
            string Sum(string key) => V(total?.Element(A + key));
            Net = Sum("TaxBasisTotalAmount"); Gross = Sum("GrandTotalAmount"); Due = Sum("DuePayableAmount");
            Paid = Sum("TotalPrepaidAmount"); Charges = Sum("ChargeTotalAmount"); Discount = Sum("AllowanceTotalAmount");
            Tax = V(Many(total, A + "TaxTotalAmount").FirstOrDefault(t => (string?)t.Attribute("currencyID") == Currency) ?? total?.Element(A + "TaxTotalAmount"));
            Party ReadParty(XElement? x)
            {
                var address = x?.Element(A + "PostalTradeAddress");
                return new(V(x?.Element(A + "Name")), Join(V(address?.Element(A + "LineOne")), V(address?.Element(A + "LineTwo")), V(address?.Element(A + "LineThree"))),
                    Join(V(address?.Element(A + "PostcodeCode")), V(address?.Element(A + "CityName"))), V(address?.Element(A + "CountryID")),
                    V(Many(x, A + "SpecifiedTaxRegistration").Elements(A + "ID").FirstOrDefault(t => (string?)t.Attribute("schemeID") == "VA")),
                    V(x?.Element(A + "DefinedTradeContact")?.Element(A + "EmailURIUniversalCommunication")?.Element(A + "URIID")));
            }
            Seller = ReadParty(agreement?.Element(A + "SellerTradeParty")); Buyer = ReadParty(agreement?.Element(A + "BuyerTradeParty"));
            Items = Many(trade, A + "IncludedSupplyChainTradeLineItem").Select(line =>
            {
                var product = line.Element(A + "SpecifiedTradeProduct");
                var quantity = line.Element(A + "SpecifiedLineTradeDelivery")?.Element(A + "BilledQuantity");
                var detail = line.Element(A + "SpecifiedLineTradeSettlement");
                return new Item(V(product?.Element(A + "Name")), V(product?.Element(A + "Description")), V(quantity), (string?)quantity?.Attribute("unitCode") ?? "",
                    V(line.Element(A + "SpecifiedLineTradeAgreement")?.Element(A + "NetPriceProductTradePrice")?.Element(A + "ChargeAmount")),
                    V(detail?.Element(A + "ApplicableTradeTax")?.Element(A + "RateApplicablePercent")),
                    V(detail?.Element(A + "SpecifiedTradeSettlementLineMonetarySummation")?.Element(A + "LineTotalAmount")));
            }).ToArray();
            Taxes = Many(settlement, A + "ApplicableTradeTax").Select(t => new { rate = V(t.Element(A + "RateApplicablePercent")), basis = V(t.Element(A + "BasisAmount")), amount = V(t.Element(A + "CalculatedAmount")), reason = V(t.Element(A + "ExemptionReason")) }).ToArray();
            Accounts = Many(settlement, A + "SpecifiedTradeSettlementPaymentMeans").Select(t =>
            {
                var account = t.Element(A + "PayeePartyCreditorFinancialAccount");
                return new Account(V(t.Element(A + "TypeCode")), V(account?.Element(A + "AccountName")), V(account?.Element(A + "IBANID")),
                    V(t.Element(A + "PayeeSpecifiedCreditorFinancialInstitution")?.Element(A + "BICID")));
            }).ToArray();
            OtherPayee = settlement?.Element(A + "PayeeTradeParty") != null;
            ConflictingDates = Many(settlement, A + "SpecifiedTradePaymentTerms")
                .Elements(A + "DueDateDateTime").Elements(U + "DateTimeString").Select(V).Distinct().Skip(1).Any();
            ConflictingReferences = Many(settlement, A + "PaymentReference").Select(V).Distinct().Skip(1).Any();
            unambiguous = root.Descendants(A + "IBANID").Count() == 1 && !OtherPayee;
        }
        else
        {
            Syntax = "UBL";
            Guide = V(root.Element(B + "CustomizationID"));
            Number = V(root.Element(B + "ID"));
            Type = V(root.Element(B + (credit ? "CreditNoteTypeCode" : "InvoiceTypeCode")));
            Issued = Date(V(root.Element(B + "IssueDate")));
            Currency = V(root.Element(B + "DocumentCurrencyCode"));
            var means = root.Element(G + "PaymentMeans");
            DueDate = Date(V(root.Element(B + "DueDate") ?? means?.Element(B + "PaymentDueDate")));
            Delivery = Date(V(root.Element(G + "Delivery")?.Element(B + "ActualDeliveryDate")));
            Order = V(root.Element(G + "OrderReference")?.Element(B + "ID"));
            BuyerReference = V(root.Element(B + "BuyerReference"));
            Reference = V(means?.Element(B + "PaymentID"));
            Terms = string.Join("\n", root.Elements(G + "PaymentTerms").Elements(B + "Note").Select(V));
            Notes = root.Elements(B + "Note").Select(V).ToArray();
            var total = root.Element(G + "LegalMonetaryTotal");
            string Sum(string key) => V(total?.Element(B + key));
            Net = Sum("TaxExclusiveAmount"); Gross = Sum("TaxInclusiveAmount"); Due = Sum("PayableAmount");
            Paid = Sum("PrepaidAmount"); Charges = Sum("ChargeTotalAmount"); Discount = Sum("AllowanceTotalAmount");
            var taxes = root.Elements(G + "TaxTotal").FirstOrDefault(t => (string?)t.Element(B + "TaxAmount")?.Attribute("currencyID") == Currency);
            Tax = V(taxes?.Element(B + "TaxAmount"));
            Party ReadParty(string role)
            {
                var x = root.Element(G + role)?.Element(G + "Party");
                var address = x?.Element(G + "PostalAddress");
                return new(V(x?.Element(G + "PartyLegalEntity")?.Element(B + "RegistrationName") ?? x?.Element(G + "PartyName")?.Element(B + "Name")),
                    Join(V(address?.Element(B + "StreetName")), V(address?.Element(B + "AdditionalStreetName")), V(address?.Element(G + "AddressLine")?.Element(B + "Line"))),
                    Join(V(address?.Element(B + "PostalZone")), V(address?.Element(B + "CityName"))), V(address?.Element(G + "Country")?.Element(B + "IdentificationCode")),
                    V(Many(x, G + "PartyTaxScheme").FirstOrDefault(t => V(t.Element(G + "TaxScheme")?.Element(B + "ID")) == "VAT")?.Element(B + "CompanyID")),
                    V(x?.Element(G + "Contact")?.Element(B + "ElectronicMail")));
            }
            Seller = ReadParty("AccountingSupplierParty"); Buyer = ReadParty("AccountingCustomerParty");
            Items = root.Elements(G + (credit ? "CreditNoteLine" : "InvoiceLine")).Select(line =>
            {
                var item = line.Element(G + "Item");
                var quantity = line.Element(B + (credit ? "CreditedQuantity" : "InvoicedQuantity"));
                return new Item(V(item?.Element(B + "Name")), V(item?.Element(B + "Description")), V(quantity), (string?)quantity?.Attribute("unitCode") ?? "",
                    V(line.Element(G + "Price")?.Element(B + "PriceAmount")), V(item?.Element(G + "ClassifiedTaxCategory")?.Element(B + "Percent")), V(line.Element(B + "LineExtensionAmount")));
            }).ToArray();
            Taxes = Many(taxes, G + "TaxSubtotal").Select(t => new { rate = V(t.Element(G + "TaxCategory")?.Element(B + "Percent")), basis = V(t.Element(B + "TaxableAmount")), amount = V(t.Element(B + "TaxAmount")), reason = V(t.Element(G + "TaxCategory")?.Element(B + "TaxExemptionReason")) }).ToArray();
            Accounts = root.Elements(G + "PaymentMeans").Select(t =>
            {
                var account = t.Element(G + "PayeeFinancialAccount");
                return new Account(V(t.Element(B + "PaymentMeansCode")), V(account?.Element(B + "Name")), V(account?.Element(B + "ID")), V(account?.Element(G + "FinancialInstitutionBranch")?.Element(B + "ID")));
            }).ToArray();
            OtherPayee = root.Element(G + "PayeeParty") != null;
            ConflictingDates = root.Elements(B + "DueDate").Concat(root.Elements(G + "PaymentMeans")
                .Elements(B + "PaymentDueDate")).Select(V).Distinct().Skip(1).Any();
            ConflictingReferences = root.Elements(G + "PaymentMeans").Elements(B + "PaymentID").Select(V).Distinct().Skip(1).Any();
            unambiguous = !credit && !OtherPayee && root.Descendants(G + "PayeeFinancialAccount").Elements(B + "ID").Count() == 1;
        }
        CreditNote = credit || Type == "381";
        if (ConflictingDates) DueDate = "";
        if (ConflictingReferences) Reference = "";
        Profile = Guide.Contains("xrechnung", StringComparison.OrdinalIgnoreCase) ? "XRechnung" : Syntax + "-Rechnung";
    }

    internal byte[]? Qr()
    {
        if (!unambiguous || ConflictingDates || ConflictingReferences || Type != "380" || Currency != "EUR" || Accounts is not [Account a] ||
            a.Code is not ("58" or "30") || a.Holder.Length == 0 || Reference.Length == 0 ||
            !decimal.TryParse(Due, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)) return null;
        try
        {
            var payment = new PaymentDetails(a.Iban, a.Holder, a.Bic, "");
            var matrix = PaymentDetails.EncodeQr(payment.Payload(amount, Reference, true));
            var rgb = new byte[matrix.Width * matrix.Width * 3];
            for (int y = 0; y < matrix.Width; y++)
                for (int x = 0; x < matrix.Width; x++)
                    if (!matrix[x, y]) Array.Fill(rgb, (byte)255, (y * matrix.Width + x) * 3, 3);
            return new RgbRaster(matrix.Width, matrix.Width, rgb).ToPng();
        }
        catch (InvalidDataException) { return null; }
    }
}
