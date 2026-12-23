using System.Text.Json;
using TimeTracker.Core.Reports;

namespace TimeTracker.Core.Tracking;

public sealed class TrackingService
{
    private readonly IReportStore _store;
    private readonly TimeProvider _time;
    private readonly string? _statePath;
    private readonly SemaphoreSlim _closing = new(1, 1);
    private bool _stateSavePending;

    public TrackingService(IReportStore store, string? statePath = null, TimeProvider? time = null)
    {
        _store = store;
        _statePath = statePath;
        _time = time ?? TimeProvider.System;
        Current = LoadState();
    }

    public event Action? StateChanged;

    // Raised once each time a session is closed for inactivity, after StateChanged.
    public event Action? WentIdle;

    public RunningSession? Current { get; private set; }

    public bool IsRunning => Current is not null;

    // Description of the session closed for inactivity, to be continued when input returns.
    public string? IdleDescription { get; private set; }

    public bool IsIdle => IdleDescription is not null;

    public static bool CanStartWith(string? description) => !string.IsNullOrWhiteSpace(description);

    public void Start(string description)
    {
        if (IsRunning || !CanStartWith(description)) return;
        Current = new RunningSession(_time.GetUtcNow().UtcDateTime, description.Trim());
        IdleDescription = null;
        SaveState();
        StateChanged?.Invoke();
    }

    public async Task<TimeEntry?> StopAsync()
    {
        await _closing.WaitAsync();
        try
        {
            var session = Current;
            if (session is null)
            {
                if (!IsIdle) return null;
                IdleDescription = null;
                StateChanged?.Invoke();
                return null;
            }

            var active = session.ActiveElapsed(_time.GetUtcNow().UtcDateTime);
            if (active < TimeSpan.FromSeconds(1)) active = TimeSpan.FromSeconds(1);
            var entry = await _store.AddAsync(session.StartUtc, session.StartUtc + active, session.Description);

            Current = null;
            SaveState();
            StateChanged?.Invoke();
            return entry;
        }
        finally
        {
            _closing.Release();
        }
    }

    // Closes the session as of the last input. Sessions without active time are dropped.
    public async Task SuspendForIdleAsync(DateTime lastActivityUtc)
    {
        await _closing.WaitAsync();
        try
        {
            if (Current is not { IsPaused: false } session) return;

            var active = session.ActiveElapsed(lastActivityUtc);
            if (active >= TimeSpan.FromSeconds(1))
                await _store.AddAsync(session.StartUtc, session.StartUtc + active, session.Description);

            Current = null;
            IdleDescription = session.Description;
            SaveState();
            StateChanged?.Invoke();
            WentIdle?.Invoke();
        }
        finally
        {
            _closing.Release();
        }
    }

    public void ResumeFromIdle()
    {
        if (IdleDescription is { } description) Start(description);
    }

    public void Pause()
    {
        if (Current is not { IsPaused: false } s) return;
        Current = s with { PausedAtUtc = _time.GetUtcNow().UtcDateTime };
        SaveState();
        StateChanged?.Invoke();
    }

    public void Resume()
    {
        if (Current is not { PausedAtUtc: { } pausedAt } s) return;
        Current = s with
        {
            PausedTotal = s.PausedTotal + (_time.GetUtcNow().UtcDateTime - pausedAt),
            PausedAtUtc = null,
        };
        SaveState();
        StateChanged?.Invoke();
    }

    private RunningSession? LoadState()
    {
        if (_statePath is null || !File.Exists(_statePath)) return null;
        try
        {
            return JsonSerializer.Deserialize<RunningSession>(File.ReadAllText(_statePath));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A stale state file would bring back an already saved session after a restart.
    public void RetrySaveState()
    {
        if (_stateSavePending) SaveState();
    }

    private void SaveState()
    {
        try
        {
            WriteState();
            _stateSavePending = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _stateSavePending = true;
        }
    }

    private void WriteState()
    {
        if (_statePath is null) return;
        if (Current is null)
        {
            if (File.Exists(_statePath)) File.Delete(_statePath);
            return;
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(_statePath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_statePath, JsonSerializer.Serialize(Current));
    }
}
