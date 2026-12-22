using TimeTracker.Core.Settings;
using TimeTracker.Core.Tracking;

namespace TimeTracker.Core.Idle;

// Closes the running session at the last input once the idle timeout is reached, and starts a new one
// when input returns. CheckAsync is expected to be called about once a second.
public sealed class IdleMonitor
{
    private readonly TrackingService _tracking;
    private readonly IInputActivitySource _input;
    private readonly AppSettings _settings;
    private readonly TimeProvider _time;
    private DateTime _lastActivityUtc;
    private TimeSpan _idleTime;
    private bool _checking;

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

    public async Task CheckAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            await CheckCoreAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The entry could not be saved; _lastActivityUtc is unchanged, so the next check retries.
        }
        finally
        {
            _checking = false;
        }
    }

    private async Task CheckCoreAsync()
    {
        var idle = await _input.GetIdleTimeAsync();
        var now = UtcNow;
        IsAvailable = idle is not null;

        if (_tracking.IsIdle)
        {
            if (idle is not { } current) return;
            // Without input the idle time only grows. Comparing durations is immune to clock changes.
            if (current < _idleTime) _tracking.ResumeFromIdle();
            _idleTime = current;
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

        // The computer slept between two checks and was woken by input.
        var returned = lastInput - _lastActivityUtc >= timeout;
        if (!returned && lastInput > _lastActivityUtc) _lastActivityUtc = lastInput;
        if (now - _lastActivityUtc < timeout) return;

        await _tracking.SuspendForIdleAsync(_lastActivityUtc);
        _idleTime = idleTime;
        if (returned) _tracking.ResumeFromIdle();
    }
}
