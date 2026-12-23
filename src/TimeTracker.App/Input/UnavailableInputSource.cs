using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input;

internal sealed class UnavailableInputSource : IInputActivitySource
{
    public ValueTask<TimeSpan?> GetIdleTimeAsync() => new((TimeSpan?)null);
}
