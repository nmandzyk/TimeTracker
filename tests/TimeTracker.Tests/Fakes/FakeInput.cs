using TimeTracker.Core.Idle;

namespace TimeTracker.Tests.Fakes;

internal sealed class FakeInput(TimeProvider time) : IInputActivitySource
{
    private long _last = time.GetTimestamp();

    public bool Available { get; set; } = true;

    // When set, readings wait for this task.
    public Task Gate { get; set; } = Task.CompletedTask;

    public void Touch() => _last = time.GetTimestamp();

    public async ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        await Gate;
        return Available ? time.GetElapsedTime(_last) : null;
    }
}
