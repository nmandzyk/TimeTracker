using TimeTracker.Api;
using TimeTracker.Core.Reports;
using TimeTracker.Tests.Fakes;

namespace TimeTracker.Tests.Api;

public class ApiHostTests
{
    [Fact]
    public async Task Stop_does_not_deadlock_on_a_blocked_ui_thread()
    {
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        await using var app = ApiHost.Build(new JsonReportStore(file), "http://127.0.0.1:0");
        await app.StartAsync();

        var stopped = false;
        var uiThread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new BlockedSynchronizationContext());
            ApiHost.Stop(app, TimeSpan.FromSeconds(30));
            stopped = true;
        }) { IsBackground = true };
        uiThread.Start();

        uiThread.Join(TimeSpan.FromSeconds(10));
        Assert.True(stopped);
    }
}
