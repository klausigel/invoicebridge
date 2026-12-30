// SPDX-License-Identifier: AGPL-3.0-or-later
using Kig.InvoiceBridge;
using System.Diagnostics;
using System.Text;
using System.Xml.Linq;

// App serializes local requests. Share the JVM only within the current selection.
// A fresh validator reads each file. No invoice or report cache.
sealed class BatchValidator : IDisposable
{
    Process? worker;
    DirectoryInfo? scratch;
    Guid selection;
    bool disabled;
    int count;

    public async Task<(XElement Report, bool Failed)?> Check(ToolPaths tools, string path, Guid batch, CancellationToken token)
    {
        if (selection != batch)
        {
            Stop();
            selection = batch;
            disabled = !File.Exists(Path.Combine(AppContext.BaseDirectory, "InvoiceBatch.class"));
            count = 0;
        }
        if (disabled) return null;
        if (++count > 50) { Stop(); return null; }
        try
        {
            worker ??= Start(tools);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            var id = Guid.NewGuid().ToString("N");
            var request = id + " " + Convert.ToBase64String(Encoding.UTF8.GetBytes(path));
            await worker.StandardInput.WriteLineAsync(request.AsMemory(), timeout.Token);
            var line = await worker.StandardOutput.ReadLineAsync(timeout.Token);
            if (line == null) throw new EndOfStreamException();
            var parts = line.Split(' ', 3);
            if (parts.Length != 3 || parts[0] != id || parts[1] is not ("ok" or "failed"))
                throw new InvalidDataException("Ungültige Prüfantwort.");
            var report = XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(parts[2])));
            return (report, parts[1] == "failed");
        }
        catch (Exception ex)
        {
            Stop();
            disabled = true;
            token.ThrowIfCancellationRequested();
            // Fall back to the CLI only when the process couldn't supply a report.
            if (ex is IOException or System.ComponentModel.Win32Exception) return null;
            throw;
        }
    }

    Process Start(ToolPaths tools)
    {
        scratch = Directory.CreateTempSubdirectory("InvoiceBridge-check-");
        var info = new ProcessStartInfo(tools.Java)
        {
            WorkingDirectory = scratch.FullName, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = Encoding.ASCII, StandardOutputEncoding = Encoding.ASCII
        };
        foreach (var key in new[] { "TMP", "TEMP", "TMPDIR" }) info.Environment[key] = scratch.FullName;
        info.Environment.Remove("JDK_JAVA_OPTIONS");
        foreach (var arg in new[] { "-XX:TieredStopAtLevel=1", "-Xmx768m", "-DFILE_APPENDER_ENABLED=false",
            "-Djava.io.tmpdir=" + scratch.FullName, "-Dfile.encoding=UTF-8", "-Dstdout.encoding=UTF-8",
            "-cp", AppContext.BaseDirectory + Path.PathSeparator + tools.Mustang, "InvoiceBatch" })
            info.ArgumentList.Add(arg);
        var process = Process.Start(info) ?? throw new IOException();
        _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        return process;
    }

    public void Dispose() => Stop();

    internal void Stop()
    {
        if (worker != null)
        {
            using var process = worker;
            worker = null;
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
                process.WaitForExit();
            }
        }
        scratch?.Delete(true);
        scratch = null;
    }
}
