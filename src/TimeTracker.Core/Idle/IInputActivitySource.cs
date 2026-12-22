namespace TimeTracker.Core.Idle;

public interface IInputActivitySource
{
    // Time since the last system-wide mouse or keyboard input, or null when it cannot be determined.
    ValueTask<TimeSpan?> GetIdleTimeAsync();
}
