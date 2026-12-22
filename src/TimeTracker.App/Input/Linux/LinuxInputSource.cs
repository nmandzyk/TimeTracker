using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input.Linux;

// Picks the first backend that works in the current desktop session.
internal sealed class LinuxInputSource : IInputActivitySource
{
    private IInputActivitySource? _source;
    private bool _probed;

    public async ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        if (!_probed)
        {
            foreach (var candidate in Candidates())
            {
                if (await candidate.GetIdleTimeAsync() is null) continue;
                _source = candidate;
                break;
            }

            _probed = true;
        }

        return _source is null ? null : await _source.GetIdleTimeAsync();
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
