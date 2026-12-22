using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input.Linux;

// KDE Plasma, Sway and other compositors offering ext-idle-notify-v1. The few messages needed are written
// directly to the compositor's socket, because the protocol has no ready-made client library.
internal sealed class WaylandInputSource : IInputActivitySource
{
    private const uint DisplayId = 1, RegistryId = 2, RegistrySyncId = 3, SeatId = 4, NotifierId = 5,
        NotificationId = 6, SetupSyncId = 7;
    private const uint IdleAfterMilliseconds = 1000;

    private TaskCompletionSource _ready = new();
    private Task _listener = Task.CompletedTask;
    private volatile bool _connected;
    private long _idleSince = -1;

    public async ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        if (_listener.IsCompleted)
        {
            _ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _idleSince, -1);
            _listener = Task.Run(RunAsync);
            await Task.WhenAny(_ready.Task, Task.Delay(TimeSpan.FromSeconds(2)));
        }

        if (!_connected) return null;
        var since = Interlocked.Read(ref _idleSince);
        return since < 0
            ? TimeSpan.Zero
            : Stopwatch.GetElapsedTime(since) + TimeSpan.FromMilliseconds(IdleAfterMilliseconds);
    }

    private async Task RunAsync()
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(SocketPath()));
            await using var stream = new NetworkStream(socket);
            await ListenAsync(stream);
        }
        catch (Exception) { }
        finally
        {
            _connected = false;
            _ready.TrySetResult();
        }
    }

    private async Task ListenAsync(Stream stream)
    {
        // wl_display.get_registry, then wl_display.sync to learn when all globals were announced
        await SendAsync(stream, DisplayId, 1, UInt(RegistryId));
        await SendAsync(stream, DisplayId, 0, UInt(RegistrySyncId));

        (uint Name, uint Version)? seat = null, notifier = null;
        var header = new byte[8];
        while (true)
        {
            await stream.ReadExactlyAsync(header);
            var sender = BitConverter.ToUInt32(header, 0);
            var sizeAndOpcode = BitConverter.ToUInt32(header, 4);
            var opcode = sizeAndOpcode & 0xffff;
            var body = new byte[(sizeAndOpcode >> 16) - header.Length];
            await stream.ReadExactlyAsync(body);

            switch (sender, opcode)
            {
                case (DisplayId, 0): // error
                    return;
                case (RegistryId, 0): // global
                    var length = BitConverter.ToInt32(body, 4);
                    var name = BitConverter.ToUInt32(body, 0);
                    var version = BitConverter.ToUInt32(body, 8 + Padded(length));
                    switch (Encoding.UTF8.GetString(body, 8, length - 1))
                    {
                        case "wl_seat": seat ??= (name, version); break;
                        case "ext_idle_notifier_v1": notifier = (name, version); break;
                    }
                    break;
                case (RegistrySyncId, 0):
                    if (seat is not { } s || notifier is not { } n) return;
                    // Version 2 can ignore idle inhibitors, so that video playback does not count as input.
                    // Version 1 cannot, but is still far better than no idle detection.
                    var notifierVersion = Math.Min(n.Version, 2);
                    await SendAsync(stream, RegistryId, 0, Bind(s.Name, "wl_seat", 1, SeatId));
                    await SendAsync(stream, RegistryId, 0, Bind(n.Name, "ext_idle_notifier_v1", notifierVersion, NotifierId));
                    await SendAsync(stream, NotifierId, notifierVersion == 2 ? 2 : 1,
                        [.. UInt(NotificationId), .. UInt(IdleAfterMilliseconds), .. UInt(SeatId)]);
                    await SendAsync(stream, DisplayId, 0, UInt(SetupSyncId));
                    break;
                case (SetupSyncId, 0):
                    _connected = true;
                    _ready.TrySetResult();
                    break;
                case (NotificationId, 0): // idled
                    Interlocked.Exchange(ref _idleSince, Stopwatch.GetTimestamp());
                    break;
                case (NotificationId, 1): // resumed
                    Interlocked.Exchange(ref _idleSince, -1);
                    break;
            }
        }
    }

    private static string SocketPath()
    {
        var display = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
        if (string.IsNullOrEmpty(display)) display = "wayland-0";
        // Path.Combine returns display unchanged when it is an absolute path, as the protocol requires.
        return Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "", display);
    }

    private static ValueTask SendAsync(Stream stream, uint target, int opcode, byte[] arguments) =>
        stream.WriteAsync((byte[])[.. UInt(target), .. UInt((uint)((8 + arguments.Length) << 16 | opcode)), .. arguments]);

    private static byte[] Bind(uint name, string @interface, uint version, uint id)
    {
        var length = Encoding.UTF8.GetByteCount(@interface) + 1;
        var text = new byte[Padded(length)];
        Encoding.UTF8.GetBytes(@interface, text);
        return [.. UInt(name), .. UInt((uint)length), .. text, .. UInt(version), .. UInt(id)];
    }

    private static byte[] UInt(uint value) => BitConverter.GetBytes(value);

    private static int Padded(int length) => (length + 3) & ~3;
}
