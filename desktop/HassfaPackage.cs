// SPDX-License-Identifier: AGPL-3.0-or-later
#if HASSFA
using System.Security.Cryptography;
using System.Text.Json;
using Kig.InvoiceBridge;

sealed record HassfaPackage(LocalProfile Hassfa, string AccountHolder, string HeaderSha256)
{
    internal static HassfaPackage Current { get; private set; } = null!;

    internal static string? Initialize(Review session)
    {
        session.RequirePreset = true;
        try
        {
            using var stream = typeof(HassfaPackage).Assembly.GetManifestResourceStream("InvoiceBridge.Profile")
                ?? throw new InvalidDataException();
            Current = JsonSerializer.Deserialize<HassfaPackage>(stream) ?? throw new InvalidDataException();
            var seed = Current.Hassfa;
            if (seed is null || seed.Name != Current.AccountHolder || string.IsNullOrWhiteSpace(seed.TaxId)
                || Current.HeaderSha256 is not { Length: 64 } || !Current.HeaderSha256.All(char.IsAsciiHexDigit))
                throw new InvalidDataException();
            seed.Validate(seed.TaxId);
            if (!File.Exists(session.SettingsPath)) seed.Create(session.SettingsPath);
            if (LocalProfile.Load(session.SettingsPath) == seed) return null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or JsonException or ArgumentException or InvalidOperationException) { }
        return "Die Stammdaten fehlen, sind ungültig oder weichen vom Paket ab. Nichts überschrieben. Export gesperrt. Bitte das Profil mit KIG Software Solutions prüfen.";
    }

    internal static void VerifyHeader(RgbRaster page)
    {
        // Full-width top sixth of the rendered page, above the recipient block.
        var band = page.Data.AsSpan(0, page.Width * 3 * (page.Height / 6));
        if (page.Height < 6 || !band.ContainsAnyExcept((byte)255)
            || Convert.ToHexString(SHA256.HashData(band)) != Current.HeaderSha256)
            throw new InvalidDataException("Aussteller im Rechnungskopf stimmt nicht mit dem freigegebenen Briefkopf überein.");
    }
}
#endif
