using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using ShareShield.Capture;
using ShareShield.Core;

namespace StageLab;

/// <summary>
/// Shares the covered stage through a real browser, using a temporary profile and a local page.
/// The browser picks the window by its title, just like a person would.
/// </summary>
internal static class BrowserTest
{
    private static readonly string[] Browsers =
    [
        @"%ProgramFiles%\Google\Chrome\Application\chrome.exe",
        @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe",
    ];

    public static async Task<int> Run(Options o)
    {
        int seconds = o.Get("seconds", 15);
        string browser = Environment.ExpandEnvironmentVariables(Browsers[o.Get("browser", 0)]);
        string profile = Path.Combine(Path.GetTempPath(), "StageLab-" + Guid.NewGuid().ToString("N"));
        var ready = new TaskCompletionSource<PixelRect>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = new CancellationTokenSource();
        var windows = new Thread(() => HostWindows(ready, stop.Token));
        windows.Start();
        var clockAt = await ready.Task;
        int port = 47000 + Environment.ProcessId % 1000;
        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        _ = Serve(server);

        var start = new ProcessStartInfo(browser) { UseShellExecute = false };
        foreach (string arg in new[]
        {
            "--user-data-dir=" + profile, "--remote-debugging-port=0", "--no-first-run", "--no-default-browser-check", "--disable-component-update", "--disable-background-networking", "--disable-extensions",
            "--disable-features=OptimizationGuideModelDownloading,OptimizationHints,Translate,CalculateNativeWinOcclusion",
            "--disable-sync", "--lang=en-US", o.Has("auto") ? "--auto-select-window-capture-source-by-title=" + o.Get("title", "ShareShield Stage") : "--no-pings", "--window-size=520,420", "--window-position=20,20",
            "--disable-backgrounding-occluded-windows", "--app=http://localhost:" + port + "/",
        }) start.ArgumentList.Add(arg);
        if (o.Has("features")) start.ArgumentList.Add(o.Get("features", ""));
        using var process = Process.Start(start)!;
        try
        {
            Console.WriteLine("Browser started.");
            string target = await FindPage(profile, port);
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(new Uri(target), default);
            while (await Evaluate(socket, "typeof start") != "function") await Task.Delay(100);
            await Evaluate(socket, o.Get("title", "") == "Lab A" ? "start(0,0,900)" : $"start({clockAt.X},{clockAt.Y},{clockAt.Width})");
            Console.WriteLine("Picker: " + (o.Has("auto") ? Wait() : Picker.Choose(process.Id, "ShareShield Stage")));
            await Task.Delay(2500);
            await Task.Delay(3000);
            string before = await Evaluate(socket, "JSON.stringify(result)");
            if (before.Contains("\"frames\":0")) { Console.WriteLine("Sharing did not start: " + before); return 1; }
            await Evaluate(socket, "result.ages=[];result.frames=0;result.stamps=0");
            var perSecond = new List<int>();
            Load.Start();
            for (int i = 0, seen = 0; i < seconds; i++)
            {
                await Task.Delay(1000);
                int total = int.Parse(await Evaluate(socket, "result.stamps"), CultureInfo.InvariantCulture);
                perSecond.Add(total - seen);
                seen = total;
            }
            Console.WriteLine("New pictures in each second: " + string.Join(' ', perSecond) + $", computer busy {Load.Percent():0}%");
            var result = JsonDocument.Parse(await Evaluate(socket, "JSON.stringify(result)")).RootElement;
            int stamps = result.GetProperty("stamps").GetInt32();
            var ages = result.GetProperty("ages").EnumerateArray().Select(a => a.GetInt32()).Order().ToList();
            Console.WriteLine($"{Path.GetFileNameWithoutExtension(browser)}: {result.GetProperty("width")} x {result.GetProperty("height")}, " +
                $"{result.GetProperty("frames").GetInt32() / (double)seconds:0.0} frames/s, {stamps / (double)seconds:0.0} new pictures/s");
            if (ages.Count > 0) Console.WriteLine($"Window to browser page: median {ages[ages.Count / 2]} ms, 95% under {ages[ages.Count * 95 / 100]} ms");
            Console.WriteLine($"Secret pixels: {result.GetProperty("secret")} in {result.GetProperty("scans")} full scans, error: {result.GetProperty("error")}");
            bool ok = stamps / (double)seconds > 15 && result.GetProperty("secret").GetInt32() == 0 && ages[ages.Count / 2] < 1000;
            if (!ok) Console.WriteLine("At start: " + before[..Math.Min(300, before.Length)]);
            Console.WriteLine(ok ? "OK" : "NOT OK");

            return ok ? 0 : 1;
        }
        finally
        {
            stop.Cancel();
            windows.Join();
            process.Kill(true);
            process.WaitForExit(3000);
            for (int i = 0; i < 6 && Directory.Exists(profile); i++)
            {
                try { Directory.Delete(profile, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
            }
        }
    }

    /// <summary>Two chosen windows, one secret window, and a cover that hides the whole stage.</summary>
    private static void HostWindows(TaskCompletionSource<PixelRect> ready, CancellationToken stop)
    {
        var screen = DesktopReader.Monitors()[0];
        var a = LabWindow.Create("Lab A", 0x2E7D5B, new(screen.X + 700, screen.Y + 100, 900, 600), Pattern.Clock);
        var b = LabWindow.Create("Lab B", 0x2A5CAA, new(screen.X + 900, screen.Y + 400, 900, 500), Pattern.Clock);
        LabWindow.Create("Lab secret", 0xFF00FF, new(screen.X + 750, screen.Y + 200, 500, 300));
        using var engine = new StageEngine();
        engine.Select(a.Key);
        engine.Select(b.Key);
        engine.OpenStage();
        LabWindow.Pump(500);
        LabWindow.Create("Lab cover", 0x808080, screen);
        ready.SetResult(new PixelRect(700, 100, screen.Width, screen.Height));
        while (!stop.IsCancellationRequested) LabWindow.Pump(20);
    }

    private static async Task Serve(HttpListener server)
    {
        using var stream = typeof(BrowserTest).Assembly.GetManifestResourceStream("viewer.html")!;
        byte[] page = new byte[stream.Length];
        stream.ReadExactly(page);
        try
        {
            while (true)
            {
                var context = await server.GetContextAsync();
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.OutputStream.WriteAsync(page);
                context.Response.Close();
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
    }

    private static async Task<string> FindPage(string profile, int port)
    {
        string portFile = Path.Combine(profile, "DevToolsActivePort");
        using var http = new HttpClient();
        for (int i = 0; i < 100; i++)
        {
            await Task.Delay(200);
            try
            {
                if (!File.Exists(portFile)) continue;
                string debug = File.ReadAllLines(portFile)[0];
                var pages = JsonDocument.Parse(await http.GetStringAsync($"http://127.0.0.1:{debug}/json")).RootElement;
                foreach (var page in pages.EnumerateArray())
                    if (page.GetProperty("url").GetString()!.Contains(port.ToString(CultureInfo.InvariantCulture)))
                        return page.GetProperty("webSocketDebuggerUrl").GetString()!;
            }
            catch (Exception e) when (e is IOException or HttpRequestException) { }
        }
        throw new TimeoutException("The browser did not open the test page.");
    }

    private static string Wait() { Thread.Sleep(3000); return "automatic"; }

    private static int s_id;

    private static async Task<string> Evaluate(ClientWebSocket socket, string script)
    {
        int id = ++s_id;
        string request = JsonSerializer.Serialize(new { id, method = "Runtime.evaluate", @params = new { expression = script, userGesture = true, returnByValue = true } });
        await socket.SendAsync(Encoding.UTF8.GetBytes(request), WebSocketMessageType.Text, true, default);
        var buffer = new byte[1 << 16];
        while (true)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer, new CancellationTokenSource(8000).Token);
                message.Write(buffer, 0, part.Count);
            } while (!part.EndOfMessage);
            var root = JsonDocument.Parse(message.ToArray()).RootElement;
            if (!root.TryGetProperty("id", out var reply) || reply.GetInt32() != id) continue;
            if (root.GetProperty("result").TryGetProperty("exceptionDetails", out var error)) throw new InvalidOperationException(error.ToString());
            var value = root.GetProperty("result").GetProperty("result");
            return value.TryGetProperty("value", out var v) ? v.ToString() : "";
        }
    }
}
