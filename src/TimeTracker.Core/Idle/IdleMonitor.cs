using TimeTracker.Core.Settings;
using TimeTracker.Core.Tracking;

namespace TimeTracker.Core.Idle;

// Closes the running session at the last input once the idle timeout is reached, and starts a new one
// when input returns. CheckAsync is expected to be called about once a second.
public sealed class IdleMonitor
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(250);

    private readonly TrackingService _tracking;
    private readonly IInputActivitySource _input;
    private readonly AppSettings _settings;
    private readonly TimeProvider _time;
    private DateTime _lastActivityUtc;
    private TimeSpan? _previousIdle;
    private long _previousTimestamp;
    private Task _check = Task.CompletedTask;

    public IdleMonitor(TrackingService tracking, IInputActivitySource input, AppSettings settings, TimeProvider? time = null)
    {
        _tracking = tracking;
        _input = input;
        _settings = settings;
        _time = time ?? TimeProvider.System;
        _lastActivityUtc = UtcNow;
        _tracking.StateChanged += () =>
        {
            if (IsActivelyTracking) _lastActivityUtc = UtcNow;
        };
    }

    public bool IsAvailable { get; private set; } = true;

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    private bool IsActivelyTracking => _tracking.Current is { IsPaused: false };

    // A call made while a check is in progress returns that check, so callers always wait for its outcome.
    public Task CheckAsync()
    {
        if (_check.IsCompleted) _check = RunCheckAsync();
        return _check;
    }

    private async Task RunCheckAsync()
    {
        try
        {
            await CheckCoreAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The entry could not be saved; _lastActivityUtc is unchanged, so the next check retries.
        }
    }

    private async Task CheckCoreAsync()
    {
        _tracking.RetrySaveState();

        var readStarted = _time.GetTimestamp();
        var idle = await _input.GetIdleTimeAsync();
        var now = UtcNow;
        IsAvailable = idle is not null;
        var hadInput = DetectInput(idle, readStarted);

        if (_tracking.IsIdle)
        {
            if (hadInput) _tracking.ResumeFromIdle();
            return;
        }

        if (idle is not { } idleTime || _settings.IdleTimeoutMinutes == 0 || !IsActivelyTracking)
        {
            _lastActivityUtc = now;
            return;
        }

        var timeout = TimeSpan.FromMinutes(_settings.IdleTimeoutMinutes);
        var lastInput = now - idleTime;
        if (_lastActivityUtc > now) _lastActivityUtc = now;

        // Input after a gap of at least the timeout: the computer slept between two checks.
        var returned = hadInput && lastInput - _lastActivityUtc >= timeout;
        if (hadInput && !returned && lastInput > _lastActivityUtc) _lastActivityUtc = lastInput;
        if (now - _lastActivityUtc < timeout) return;

        await _tracking.SuspendForIdleAsync(_lastActivityUtc);
        if (returned) _tracking.ResumeFromIdle();
    }

    // Without input, the idle time grows by the time elapsed since the previous check. Whether time asleep is
    // included depends on the OS, for the idle time and the timestamps alike, so the wall clock cannot be used.
    // The time spent reading is left out, so that a slow answer does not look like input.
    private bool DetectInput(TimeSpan? idle, long readStarted)
    {
        var hadInput = idle < _previousIdle + _time.GetElapsedTime(_previousTimestamp, readStarted) - Tolerance;
        _previousIdle = idle;
        _previousTimestamp = _time.GetTimestamp();
        return hadInput;
    }
}
