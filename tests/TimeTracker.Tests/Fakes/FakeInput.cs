using TimeTracker.Core.Idle;

namespace TimeTracker.Tests.Fakes;

internal sealed class FakeInput(TimeProvider time) : IInputActivitySource
{
    private DateTimeOffset _last = time.GetUtcNow();
    public bool Available { get; set; } = true;
    public void Touch() => _last = time.GetUtcNow();
    public ValueTask<TimeSpan?> GetIdleTimeAsync() => new(Available ? time.GetUtcNow() - _last : null);
}
