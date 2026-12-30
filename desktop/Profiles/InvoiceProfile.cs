// SPDX-License-Identifier: AGPL-3.0-or-later
using Kig.InvoiceBridge;

// Select the layout from independent markers before parsing. Never retry a rejected invoice
// under another profile. A CSV import always stays bound to its own PDF format.
interface IPdfProfile
{
    string DisplayName { get; }
    bool Matches(UglyToad.PdfPig.Content.Page page);
    Invoice ReadPdf(string path, LocalProfile? company);
    void VerifyHeader(RgbRaster page);
}

interface IInvoiceProfile : IPdfProfile
{
    string PdfFormat { get; }
    string CsvFormat { get; }
    string? ReadNumber(byte[] bytes);
    IReadOnlyList<ICsvInvoice> ParseCsv(byte[] bytes);
    bool ValidTaxId(string taxId);
}

interface ICsvInvoice
{
    string Number { get; }
    void Verify(Invoice pdf);
}
