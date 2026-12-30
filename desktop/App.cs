// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

static class App
{
    static async Task Main(string[] args)
    {
        AppContext.SetSwitch("InvoiceBridge.FastLocalTools", true);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "Production"
        });
        builder.Logging.ClearProviders();
        if (builder.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any())
            throw new InvalidOperationException("Nur lokale Ausführung möglich.");
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, 0);
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 1024 * 1024;
        });
        await using var app = builder.Build();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        string origin = "";
        var session = new Review();
        using var firstRun = DesktopEdition.LaunchMode == "FirstRun" ? new TemporaryConfiguration() : null;
        if (firstRun != null) session.SettingsPath = firstRun.SettingsPath;
        var conflict = DesktopEdition.Initialize(session);
        long lastSeen = Environment.TickCount64;
        using var gate = new SemaphoreSlim(1);
        app.Use(async (ctx, next) =>
        {
            var req = ctx.Request;
            if (req.Path == "/local/view" || req.Path == "/local/view/page")
                ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = 10 * 1024 * 1024;
            var headers = ctx.Response.Headers;
            headers.CacheControl = "no-store";
            headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            headers["Referrer-Policy"] = "no-referrer";
            headers.XContentTypeOptions = "nosniff";
            if ("http://" + req.Host != origin) { ctx.Response.StatusCode = 403; return; }
            if (!req.Path.StartsWithSegments("/local")) { await next(ctx); return; }
            if (req.Method != "POST" || req.Headers.Origin != origin || req.Headers["X-InvoiceBridge"] != token)
            { ctx.Response.StatusCode = 403; return; }
            Interlocked.Exchange(ref lastSeen, Environment.TickCount64);
            if (req.Path == "/local/ping") { ctx.Response.StatusCode = 204; return; }
#if PILOT_TEST || HASSFA
            if (conflict != null && req.Path != "/local/exit" && req.Path != "/local/first-run")
            {
                ctx.Response.StatusCode = 409;
                await ctx.Response.WriteAsJsonAsync(new { error = conflict });
                return;
            }
#endif
            if (!gate.Wait(0)) { ctx.Response.StatusCode = 409; return; }
            try { await next(ctx); }
            catch (Exception e) when (!ctx.Response.HasStarted)
            {
                ctx.Response.StatusCode = 400;
                await ctx.Response.WriteAsJsonAsync(new { error = Review.Error(e) });
            }
            finally { Interlocked.Exchange(ref lastSeen, Environment.TickCount64); gate.Release(); }
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapPost("/local/first-run", () => Results.Json(new
        {
            launchMode = DesktopEdition.LaunchMode,
            format = DesktopEdition.FormatLabel,
            pdfFormat = session.Format.PdfFormat,
            csvFormat = session.Format.CsvFormat,
            conflict,
            source = conflict == null ? session.SourceFolder() : "",
#if HASSFA
            setup = false, customer = true
#elif PILOT_TEST
            setup = false, pilot = true
#else
            setup = !session.TestMode && !File.Exists(session.SettingsPath)
#endif
        }));
#if !HASSFA && !PILOT_TEST
        app.MapPost("/local/profile", (ProfileInput data) => session.Profile(data));
        app.MapPost("/local/settings/sample", (HttpRequest request) => session.Sample(request));
        app.MapPost("/local/settings/profile", (ProfileInput data) => session.SaveSettings(data));
#endif
        using var validator = new BatchValidator();
        app.MapPost("/local/view", (HttpRequest request, Guid? batch) =>
            Viewer.Open(request, validator: validator, batch: batch));
        app.MapPost("/local/view/end", () => { validator.Stop(); return Results.NoContent(); });
        app.MapPost("/local/view/page", (HttpRequest request, int number) => Viewer.Open(request,number));
        app.MapPost("/local/settings", () => session.Settings());
        app.MapPost("/local/settings/output", (FolderSetting data) => session.RememberFolder(data));
        app.MapPost("/local/source/save", (FolderSetting data) => session.SaveSource(data));
        app.MapPost("/local/source/browse", () => Review.Browse());
        app.MapPost("/local/csv", (HttpRequest request) => session.Import(request));
        app.MapPost("/local/match", (Selection selection, HttpRequest request) => session.Match(selection, request));
        app.MapPost("/local/read", (HttpRequest request) => session.Read(request));
        app.MapPost("/local/reset", () => session.Reset());
        app.MapPost("/local/append", (HttpRequest request) => session.Read(request, true));
        app.MapPost("/local/batch", (Guid[] ids, HttpContext ctx) => session.Batch(ids, ctx));
        app.MapPost("/local/folder", (Destination data) => session.Folder(data));
        app.MapPost("/local/open", (Selection data) => session.OpenFolder(data));
        app.MapPost("/local/save", (Selection data) => session.Save(data));
        app.MapPost("/local/exit", () => { app.Lifetime.StopApplication(); return Results.NoContent(); });
        await app.StartAsync();
        origin = app.Urls.Single();

        bool usePipe = true;
        // The integration runner supplies a private pipe and an isolated output directory.
#if PILOT_TEST || HASSFA
#if HASSFA && !HASSFA_ACCEPTANCE && !HASSFA_INTERNAL
        const string pipeMode = "--local-session";
#else
        const string pipeMode = "--pilot-check";
#endif
        if (args is [pipeMode, var directory] && Console.IsInputRedirected && Console.IsOutputRedirected && Directory.Exists(directory) &&
            Directory.EnumerateFileSystemEntries(directory).All(p => (Path.GetFileName(p) is "output.json" or "source.json") && File.Exists(p)))
        {
            session.TestFolderFile = Path.Combine(directory, "output.json");
#else
        // Exercise the real launch profiles through the same private integration pipe.
        bool checkLaunch = args is ["--profile-check"];
        if (checkLaunch && (DesktopEdition.LaunchMode == null || !Console.IsInputRedirected || !Console.IsOutputRedirected))
            return;
        if (args is ["--browser-test" or "--preset-test" or "--setup-test", var directory] && Console.IsInputRedirected && Console.IsOutputRedirected && Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            session.RequirePreset = args[0] == "--preset-test";
            session.TestMode = args[0] == "--browser-test";
            if (!session.TestMode)
            {
                var scratch = Directory.CreateTempSubdirectory("InvoiceBridge-profile-");
                session.SettingsPath = Path.Combine(scratch.FullName, "test-profile.json");
                app.Lifetime.ApplicationStopped.Register(() => scratch.Delete(true));
                if (session.RequirePreset) File.Copy(firstRun?.SettingsPath ?? LocalProfile.SettingsPath, session.SettingsPath, false);
            }
#endif
            session.StandardOutput = session.Output = Path.GetFullPath(directory);
            if (session.TestFolderFile != null) session.LoadOutput();
        }
#if !HASSFA && !PILOT_TEST
        else if (checkLaunch) session.LoadOutput();
#endif
        else
        {
            session.LoadOutput();
            Process.Start(new ProcessStartInfo(origin + "/#" + token) { UseShellExecute = true });
            usePipe = false;
        }
        if (usePipe)
        {
            token = Console.ReadLine() ?? "";
            if (token.Length != 64 || !token.All(char.IsAsciiHexDigit)) return;
            Console.WriteLine(origin);
        }
        using var timer = new System.Threading.Timer(_ =>
        {
            if (gate.CurrentCount == 1 && Environment.TickCount64 - Interlocked.Read(ref lastSeen) > 180000)
                app.Lifetime.StopApplication();
        }, null, 30000, 30000);
        await app.WaitForShutdownAsync();
    }
}
