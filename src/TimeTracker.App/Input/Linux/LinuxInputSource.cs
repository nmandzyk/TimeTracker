using System.Diagnostics;
using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input.Linux;

// Uses the first backend that works in the current desktop session. Keeps probing while none does, because a
// compositor may be slow to answer, e.g. when the app is started at login.
internal sealed class LinuxInputSource : IInputActivitySource
{
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(10);

    private readonly IInputActivitySource[] _candidates = Candidates().ToArray();
    private IInputActivitySource? _source;
    private long? _lastProbe;

    public async ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        if (_source is not null)
        {
            if (await _source.GetIdleTimeAsync() is { } idle) return idle;
            _source = null;
        }

        if (_lastProbe is { } last && Stopwatch.GetElapsedTime(last) < ProbeInterval) return null;
        _lastProbe = Stopwatch.GetTimestamp();

        foreach (var candidate in _candidates)
        {
            if (await candidate.GetIdleTimeAsync() is not { } idle) continue;
            _source = candidate;
            return idle;
        }

        return null;
    }

    private static IEnumerable<IInputActivitySource> Candidates()
    {
        // Under Wayland the X server only sees input sent to X11 windows, so it must not be used there.
        var isWayland = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))
            || Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland";
        if (isWayland)
        {
            yield return new WaylandInputSource();
            yield return new MutterInputSource();
        }
        else
        {
            yield return new X11InputSource();
        }
    }
}
