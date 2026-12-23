using Avalonia;
using TimeTracker.Api;
using TimeTracker.App.Input;
using TimeTracker.Core.Idle;
using TimeTracker.Core.Reports;
using TimeTracker.Core.Settings;
using TimeTracker.Core.Tracking;

namespace TimeTracker.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var mutex = new Mutex(true, "TimeTracker.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            SingleInstance.SignalExisting();
            return 0;
        }

        using var cts = new CancellationTokenSource();
        SingleInstance.StartListening(cts.Token);

        var dataDir = ResolveDataDirectory(args);
        var store = new JsonReportStore(Path.Combine(dataDir, "timetracker.json"));

        App.DataDirectory = dataDir;
        App.Store = store;
        App.Tracking = new TrackingService(store, Path.Combine(dataDir, "running.json"));
        App.Settings = new AppSettings(Path.Combine(dataDir, "settings.json"));
        App.IdleMonitor = new IdleMonitor(App.Tracking, InputActivitySource.Create(), App.Settings);

        var web = ApiHost.Build(store);
        try
        {
            web.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(dataDir, "error.log"), $"Could not start web server on port {ApiHost.Port}: {ex.Message}");
        }

        var exitCode = 0;
        try
        {
            exitCode = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            cts.Cancel();
            try
            {
                using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                web.StopAsync(stopTimeout.Token).GetAwaiter().GetResult();
            }
            catch (Exception) { }
        }

        // Non-background threads (e.g. the pipe listener or tray) must not keep the process alive after Quit.
        Environment.Exit(exitCode);
        return exitCode;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    private static string ResolveDataDirectory(string[] args)
    {
        var index = Array.IndexOf(args, "--data");
        var custom = index >= 0 && index + 1 < args.Length ? args[index + 1]
            : Environment.GetEnvironmentVariable("TIMETRACKER_DATA");

        var candidates = new[]
        {
            custom,
            AppContext.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TimeTracker"),
        };

        foreach (var dir in candidates.Where(d => !string.IsNullOrWhiteSpace(d)))
        {
            try
            {
                Directory.CreateDirectory(dir!);
                var probe = Path.Combine(dir!, ".write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return dir!;
            }
            catch (Exception) { }
        }

        throw new IOException("No writable data directory found.");
    }
}
