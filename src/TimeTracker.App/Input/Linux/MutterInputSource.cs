using Tmds.DBus.Protocol;
using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input.Linux;

// GNOME (Wayland)
internal sealed class MutterInputSource : IInputActivitySource
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private Connection? _connection;

    public async ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        try
        {
            if (_connection is null)
            {
                if (Address.Session is not { } address) return null;
                var connection = new Connection(address);
                await connection.ConnectAsync().AsTask().WaitAsync(Timeout);
                _connection = connection;
            }

            var milliseconds = await _connection
                .CallMethodAsync(CreateRequest(_connection), static (Message m, object? _) => m.GetBodyReader().ReadUInt64())
                .WaitAsync(Timeout);
            return TimeSpan.FromMilliseconds(milliseconds);
        }
        catch (Exception)
        {
            _connection?.Dispose();
            _connection = null;
            return null;
        }
    }

    private static MessageBuffer CreateRequest(Connection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader("org.gnome.Mutter.IdleMonitor", "/org/gnome/Mutter/IdleMonitor/Core",
            "org.gnome.Mutter.IdleMonitor", "GetIdletime");
        return writer.CreateMessage();
    }
}
