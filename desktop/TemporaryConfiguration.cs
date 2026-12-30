// SPDX-License-Identifier: AGPL-3.0-or-later

// Never reuse a previous simulation, even after an interrupted debugging session.
sealed class TemporaryConfiguration : IDisposable
{
    readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("InvoiceBridge-first-run-");
    internal string SettingsPath => Path.Combine(directory.FullName, "appsettings.json");

    public void Dispose()
    {
        // Only remove this run's settings. A user may have picked this directory for exports.
        try
        {
            foreach (var name in new[] { "appsettings.json", "source.json", "output.json" })
                File.Delete(Path.Combine(directory.FullName, name));
            directory.Delete(recursive: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
