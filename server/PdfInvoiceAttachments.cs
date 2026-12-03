// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IO.Compression;
using System.Xml;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokens;

internal static class PdfInvoiceAttachments
{
    const int MaxBytes = 1024 * 1024;
    internal readonly record struct Result(ReadOnlyMemory<byte>? Xml, bool Ambiguous = false);

    internal static Result Read(PdfDocument pdf)
    {
        var catalog = pdf.Structure.Catalog.CatalogDictionary;
        var streams = new HashSet<IndirectReference>();
        var visited = new HashSet<DictionaryToken>(ReferenceEqualityComparer.Instance);
        if (Get(catalog, "Names") is { } names &&
            Get(As<DictionaryToken>(names), "EmbeddedFiles") is { } tree)
            VisitTree(As<DictionaryToken>(tree), 0);
        if (Get(catalog, "AF") is { } associated)
            foreach (var spec in As<ArrayToken>(associated).Data)
                AddSpec(As<DictionaryToken>(Resolve(spec)), null);

        if (streams.Count == 0) return default;
        if (streams.Count > 1) return new(null, Ambiguous: true);
        var stream = As<StreamToken>(pdf.Structure.GetObject(streams.Single()).Data);
        var xml = Decode(stream);
        // Check before invoking any external validator and before payment extraction.
        using var buffer = new MemoryStream(xml);
        using var reader = XmlReader.Create(buffer, new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBytes
        });
        while (reader.Read()) { }
        return new(xml);

        IToken? Resolve(IToken? value) => value switch {
            IndirectReferenceToken reference => pdf.Structure.GetObject(reference.Data)?.Data ?? throw InvalidAttachment(),
            NullToken => null,
            _ => value
        };
        IToken? Get(DictionaryToken dictionary, string key) =>
            dictionary.Data.TryGetValue(key, out var value) ? Resolve(value) : null;

        void VisitTree(DictionaryToken node, int depth)
        {
            if (depth > 32 || !visited.Add(node) || visited.Count > 4096) throw InvalidAttachment();
            if (Get(node, "Names") is { } values)
            {
                var pairs = As<ArrayToken>(values);
                if (pairs.Length % 2 != 0) throw InvalidAttachment();
                for (var i = 0; i < pairs.Length; i += 2)
                    AddSpec(As<DictionaryToken>(Resolve(pairs[i + 1])), FileName(Resolve(pairs[i])));
            }
            if (Get(node, "Kids") is { } children)
                foreach (var child in As<ArrayToken>(children).Data)
                    VisitTree(As<DictionaryToken>(Resolve(child)), depth + 1);
        }

        void AddSpec(DictionaryToken spec, string? index)
        {
            var file = FileName(Get(spec, "F"));
            var unicode = FileName(Get(spec, "UF"));
            // The key indexes the entry. Only use it when the FileSpec has no filename.
            if (!IsXml(unicode ?? file ?? index) && !IsXml(file)) return;
            if (file != null && unicode != null && IsXml(file) != IsXml(unicode)) throw InvalidAttachment();
            var embedded = As<DictionaryToken>(Get(spec, "EF"));
            var f = StreamReference(embedded, "F");
            var uf = StreamReference(embedded, "UF");
            if (f.HasValue && uf.HasValue && !f.Value.Equals(uf.Value)) throw InvalidAttachment();
            streams.Add(uf ?? f ?? throw InvalidAttachment());
        }
    }

    static byte[] Decode(StreamToken stream)
    {
        if (stream.Data.Length > MaxBytes) throw InvalidAttachment();
        if (!stream.StreamDictionary.Data.TryGetValue("Filter", out var filter)) return stream.Data.ToArray();
        if (filter is ArrayToken { Length: 1 } filters) filter = filters[0];
        if (filter is NameToken { Data: "FlateDecode" or "Fl" } &&
            !stream.StreamDictionary.Data.ContainsKey("DecodeParms"))
        {
            using var input = new MemoryStream(stream.Data.ToArray());
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            var output = new byte[MaxBytes + 1];
            var count = zlib.ReadAtLeast(output, output.Length, false);
            return count <= MaxBytes ? output.AsSpan(0, count).ToArray() : throw InvalidAttachment();
        }
        var decoded = stream.Decode(DefaultFilterProvider.Instance);
        return decoded.Length <= MaxBytes ? decoded.ToArray() : throw InvalidAttachment();
    }

    static IndirectReference? StreamReference(DictionaryToken dictionary, string key) =>
        dictionary.Data.TryGetValue(key, out var value) && value is not NullToken
            ? As<IndirectReferenceToken>(value).Data : null;

    static string? FileName(IToken? token) => token switch {
        null => null,
        StringToken name => name.Data,
        HexToken name => name.Data,
        _ => throw InvalidAttachment()
    };

    static bool IsXml(string? name) => name?.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) == true;
    static T As<T>(IToken? token) where T : class, IToken => token as T ?? throw InvalidAttachment();
    static InvalidDataException InvalidAttachment() => new("Ungültige Einbettung des Rechnungs-XML.");
}
