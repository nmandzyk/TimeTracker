using System.Text.Json;

namespace TimeTracker.Core;

public sealed class TrackingService
{
    private readonly IReportStore _store;
    private readonly TimeProvider _time;
    private readonly string? _statePath;

    public TrackingService(IReportStore store, string? statePath = null, TimeProvider? time = null)
    {
        _store = store;
        _statePath = statePath;
        _time = time ?? TimeProvider.System;
        Current = LoadState();
    }

    public event Action? StateChanged;

    public RunningSession? Current { get; private set; }

    public bool IsRunning => Current is not null;

    public void Start(string description)
    {
        if (IsRunning) return;
        var text = string.IsNullOrWhiteSpace(description) ? "(no description)" : description.Trim();
        Current = new RunningSession(_time.GetUtcNow().UtcDateTime, text);
        SaveState();
        StateChanged?.Invoke();
    }

    public async Task<TimeEntry?> StopAsync()
    {
        var session = Current;
        if (session is null) return null;

        var active = session.ActiveElapsed(_time.GetUtcNow().UtcDateTime);
        if (active < TimeSpan.FromSeconds(1)) active = TimeSpan.FromSeconds(1);
        var entry = await _store.AddAsync(session.StartUtc, session.StartUtc + active, session.Description);

        Current = null;
        SaveState();
        StateChanged?.Invoke();
        return entry;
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

    private void SaveState()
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
