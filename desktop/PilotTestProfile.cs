// SPDX-License-Identifier: AGPL-3.0-or-later
#if PILOT_TEST
static class PilotTestProfile
{
    internal static readonly LocalProfile Seed = new("InvoiceBridge TEST", "Testweg 1", "12345", "Teststadt",
        "000/000/00000", "DE" + (98 - 131400 % 97).ToString("00") + new string('0', 18), "TESTDE00XXX");

    internal static string? Initialize(Review session)
    {
        session.RequirePreset = true;
        try
        {
            if (!File.Exists(session.SettingsPath))
                Seed.Create(session.SettingsPath);
            if (LocalProfile.Load(session.SettingsPath) == Seed) return null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Fail closed without exposing the profile or a user path.
        }
        return "Das vorhandene Profil weicht ab oder kann nicht gelesen werden. Keine Daten überschrieben. Export gesperrt. Bitte das TEST-Profil mit KIG Software Solutions prüfen und die App neu starten.";
    }
}
#endif
