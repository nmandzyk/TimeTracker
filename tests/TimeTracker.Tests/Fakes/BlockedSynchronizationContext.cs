namespace TimeTracker.Tests.Fakes;

// A UI thread that no longer processes its queue: posted callbacks never run.
internal sealed class BlockedSynchronizationContext : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state) { }
}
