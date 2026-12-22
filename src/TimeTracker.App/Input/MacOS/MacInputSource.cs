using System.Runtime.InteropServices;
using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input.MacOS;

internal sealed class MacInputSource : IInputActivitySource
{
    private const int CombinedSessionState = 0;
    private const uint AnyInputEventType = uint.MaxValue;

    public ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        var seconds = CGEventSourceSecondsSinceLastEventType(CombinedSessionState, AnyInputEventType);
        return new(double.IsFinite(seconds) && seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds
            ? TimeSpan.FromSeconds(seconds)
            : null);
    }

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern double CGEventSourceSecondsSinceLastEventType(int stateId, uint eventType);
}
