using TimeTracker.Core.Idle;
using TimeTracker.Core.Reports;
using TimeTracker.Core.Settings;
using TimeTracker.Core.Tracking;
using TimeTracker.Tests.Fakes;

namespace TimeTracker.Tests.Idle;

public sealed class IdleTests : IDisposable
{
    private static readonly DateTime Nine = new(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Directory.CreateTempSubdirectory("tt-").FullName;
    private readonly FakeTime _time = new(Nine);
    private readonly FakeInput _input;
    private readonly JsonReportStore _store;
    private readonly TrackingService _tracking;
    private readonly AppSettings _settings;
    private readonly IdleMonitor _monitor;

    public IdleTests()
    {
        _input = new FakeInput(_time);
        _store = new JsonReportStore(Path.Combine(_dir, "t.json"));
        _tracking = new TrackingService(_store, StatePath, _time);
        _settings = new AppSettings();
        _monitor = new IdleMonitor(_tracking, _input, _settings, _time);
    }

    private string StatePath => Path.Combine(_dir, "r.json");

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task Timeout_closes_entry_at_last_input_and_input_starts_a_new_one()
    {
        _tracking.Start("Design review");
        await RunAsync(60, active: true);
        await RunAsync(14, active: false);
        Assert.True(_tracking.IsRunning);
        Assert.Empty(await EntriesAsync());

        await RunAsync(26, active: false);
        Assert.False(_tracking.IsRunning);
        Assert.Equal("Design review", _tracking.IdleDescription);
        Assert.False(new TrackingService(_store, StatePath, _time).IsRunning);

        _input.Touch();
        await _monitor.CheckAsync();

        var entry = Assert.Single(await EntriesAsync());
        Assert.Equal((Nine, Nine.AddHours(1), "Design review"), (entry.StartUtc, entry.EndUtc, entry.Description));
        Assert.Equal((Nine.AddMinutes(100), "Design review"), (_tracking.Current!.StartUtc, _tracking.Current.Description));
    }

    [Fact]
    public async Task Earlier_pause_is_excluded_from_idle_entry()
    {
        _tracking.Start("work");
        await RunAsync(10, active: true);
        _tracking.Pause();
        await RunAsync(60, active: false);
        Assert.True(_tracking.Current!.IsPaused);

        // inactivity before the resume does not count
        _tracking.Resume();
        await RunAsync(5, active: false);
        Assert.True(_tracking.IsRunning);
        await RunAsync(5, active: true);
        await RunAsync(15, active: false);

        var entry = Assert.Single(await EntriesAsync());
        Assert.Equal(TimeSpan.FromMinutes(20), entry.EndUtc - entry.StartUtc);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Sleep_counts_as_inactivity(bool wokenByInput, bool monotonicClockIncludesSleep)
    {
        _tracking.Start("work");
        await RunAsync(30, active: true);
        if (monotonicClockIncludesSleep) _time.Advance(TimeSpan.FromHours(8));
        else _time.AdvanceWallClockOnly(TimeSpan.FromHours(8));
        _time.Advance(TimeSpan.FromSeconds(1));
        if (wokenByInput) _input.Touch();
        var wentIdle = 0;
        _tracking.WentIdle += () => wentIdle++;
        await _monitor.CheckAsync();

        Assert.Equal(Nine.AddMinutes(30), Assert.Single(await EntriesAsync()).EndUtc);
        Assert.Equal(wokenByInput ? _time.GetUtcNow().UtcDateTime : null, _tracking.Current?.StartUtc);
        Assert.Equal(!wokenByInput, _tracking.IsIdle);
        Assert.Equal(1, wentIdle);
    }

    [Fact]
    public async Task WentIdle_is_raised_once_per_timeout_and_not_for_manual_actions()
    {
        var wentIdle = 0;
        _tracking.WentIdle += () => wentIdle++;

        _tracking.Start("work");
        _tracking.Pause();
        await RunAsync(20, active: false);
        _tracking.Resume();
        await _tracking.StopAsync();
        Assert.Equal(0, wentIdle);

        _tracking.Start("work");
        await RunAsync(40, active: false);
        Assert.Equal(1, wentIdle);

        await RunAsync(1, active: true);
        await RunAsync(15, active: false);
        Assert.Equal(2, wentIdle);
    }

    [Fact]
    public async Task Input_between_delayed_checks_ends_idle()
    {
        _tracking.Start("work");
        await RunAsync(15, active: false);
        Assert.True(_tracking.IsIdle);

        _time.Advance(TimeSpan.FromMinutes(10));
        _input.Touch();
        _time.Advance(TimeSpan.FromMinutes(20));
        await _monitor.CheckAsync();

        Assert.True(_tracking.IsRunning);
    }

    [Fact]
    public async Task Check_during_a_running_check_waits_for_its_outcome()
    {
        _tracking.Start("work");
        await RunAsync(10, active: true);
        _time.Advance(TimeSpan.FromMinutes(20));
        var gate = new TaskCompletionSource();
        _input.Gate = gate.Task;

        var timerCheck = _monitor.CheckAsync();
        var stopCheck = _monitor.CheckAsync();
        Assert.False(stopCheck.IsCompleted);
        gate.SetResult();
        await stopCheck;

        Assert.True(_tracking.IsIdle);
        await timerCheck;
    }

    [Fact]
    public async Task Undeletable_state_file_is_removed_later_without_saving_twice()
    {
        _tracking.Start("work");
        await RunAsync(10, active: true);
        // Blocks deletion on Windows only; elsewhere the file is deleted right away.
        using (File.Open(StatePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await RunAsync(15, active: false);
        Assert.True(_tracking.IsIdle);

        await RunAsync(1, active: false);

        Assert.False(File.Exists(StatePath));
        Assert.Single(await EntriesAsync());
    }

    [Fact]
    public async Task Session_without_active_time_is_not_saved()
    {
        _tracking.Start("work");
        await RunAsync(15, active: false);

        Assert.True(_tracking.IsIdle);
        Assert.Empty(await EntriesAsync());
    }

    [Fact]
    public async Task Stopping_while_idle_prevents_automatic_restart()
    {
        _tracking.Start("work");
        await RunAsync(15, active: false);
        await _tracking.StopAsync();
        await RunAsync(1, active: true);

        Assert.False(_tracking.IsRunning);
        Assert.False(_tracking.IsIdle);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(15, false)]
    public async Task Never_idle_when_turned_off_or_input_is_unknown(int timeout, bool available)
    {
        _settings.IdleTimeoutMinutes = timeout;
        _input.Available = available;
        _tracking.Start("work");
        await RunAsync(300, active: false);
        _time.Advance(TimeSpan.FromHours(8));
        await _monitor.CheckAsync();

        Assert.True(_tracking.IsRunning);
        Assert.Equal(available, _monitor.IsAvailable);
    }

    [Fact]
    public async Task Failed_save_is_retried_without_duplicates()
    {
        _tracking.Start("work");
        await RunAsync(10, active: true);
        var blocker = Directory.CreateDirectory(Path.Combine(_dir, "t.json.tmp"));
        await RunAsync(20, active: false);
        Assert.True(_tracking.IsRunning);

        blocker.Delete();
        await RunAsync(1, active: false);

        Assert.True(_tracking.IsIdle);
        Assert.Equal(Nine.AddMinutes(10), Assert.Single(await EntriesAsync()).EndUtc);
    }

    private Task<IReadOnlyList<TimeEntry>> EntriesAsync() => _store.GetByDateAsync(new DateOnly(2026, 11, 12));

    private async Task RunAsync(int minutes, bool active)
    {
        for (var i = 0; i < minutes; i++)
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            if (active) _input.Touch();
            await _monitor.CheckAsync();
        }
    }
}
