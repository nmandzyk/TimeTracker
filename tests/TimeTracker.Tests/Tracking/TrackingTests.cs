using TimeTracker.Core.Reports;
using TimeTracker.Core.Tracking;
using TimeTracker.Tests.Fakes;

namespace TimeTracker.Tests.Tracking;

public class TrackingTests
{
    [Fact]
    public async Task Session_crossing_utc_midnight_is_saved_as_one_entry_under_start_date()
    {
        var time = new FakeTime(new DateTimeOffset(2026, 11, 12, 23, 0, 0, TimeSpan.Zero));
        var dir = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid());
        var store = new JsonReportStore(Path.Combine(dir, "t.json"));
        var tracking = new TrackingService(store, Path.Combine(dir, "r.json"), time);

        tracking.Start("work");
        time.Advance(TimeSpan.FromMinutes(30));
        tracking.Pause();
        time.Advance(TimeSpan.FromHours(1));

        // restored after midnight, while paused
        tracking = new TrackingService(store, Path.Combine(dir, "r.json"), time);
        tracking.Resume();
        time.Advance(TimeSpan.FromMinutes(30));
        var now = time.GetUtcNow().UtcDateTime;
        Assert.Equal(TimeSpan.FromHours(1), tracking.Current!.ActiveElapsed(now));
        Assert.Equal(TimeSpan.Zero, tracking.Current.ActiveElapsedOn(new DateOnly(2026, 11, 13), now));
        await tracking.StopAsync();

        var entry = Assert.Single(await store.GetByDateAsync(new DateOnly(2026, 11, 12)));
        Assert.Equal(new DateTime(2026, 11, 12, 23, 0, 0, DateTimeKind.Utc), entry.StartUtc);
        Assert.Equal(TimeSpan.FromHours(1), entry.EndUtc - entry.StartUtc);
        Assert.Empty(await store.GetByDateAsync(new DateOnly(2026, 11, 13)));
        Directory.Delete(dir, true);
    }

    [Fact]
    public async Task Pause_excludes_paused_time_from_entry_range()
    {
        var time = new FakeTime(new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero));
        var dir = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid());
        var store = new JsonReportStore(Path.Combine(dir, "t.json"));
        var tracking = new TrackingService(store, Path.Combine(dir, "r.json"), time);

        tracking.Start("work");
        time.Advance(TimeSpan.FromMinutes(30));
        tracking.Pause();
        time.Advance(TimeSpan.FromMinutes(45));
        tracking.Resume();
        time.Advance(TimeSpan.FromMinutes(15));
        var entry = await tracking.StopAsync();

        Assert.Equal(new DateTime(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc), entry!.StartUtc);
        Assert.Equal(TimeSpan.FromMinutes(45), entry.EndUtc - entry.StartUtc);
        Directory.Delete(dir, true);
    }

    [Fact]
    public async Task Start_stop_stores_entry_under_start_date()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid());
        var store = new JsonReportStore(Path.Combine(dir, "t.json"));
        var tracking = new TrackingService(store, Path.Combine(dir, "r.json"));

        tracking.Start("work");
        Assert.True(tracking.IsRunning);
        Assert.True(File.Exists(Path.Combine(dir, "r.json")));

        // a new service instance recovers the running session
        Assert.True(new TrackingService(store, Path.Combine(dir, "r.json")).IsRunning);

        var entry = await tracking.StopAsync();
        Assert.False(tracking.IsRunning);
        var day = DateOnly.FromDateTime(entry!.StartUtc);
        Assert.Single(await store.GetByDateAsync(day));
        Assert.Contains($"\"{day:yyyy-MM-dd}\"", File.ReadAllText(Path.Combine(dir, "t.json")));

        Directory.Delete(dir, true);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Start_without_description_is_ignored(string description)
    {
        var tracking = new TrackingService(new JsonReportStore(Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid(), "t.json")));
        var changed = false;
        tracking.StateChanged += () => changed = true;

        tracking.Start(description);

        Assert.False(tracking.IsRunning);
        Assert.False(changed);
    }
}
