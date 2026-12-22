using System.Runtime.InteropServices;
using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input.Linux;

// Reads the X server's IDLETIME counter (XSync extension, in libXext, which Avalonia needs anyway).
internal sealed class X11InputSource : IInputActivitySource
{
    private IntPtr _display;
    private UIntPtr _counter;
    private bool _initialized;

    public ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        try
        {
            if (!_initialized)
            {
                _initialized = true;
                Initialize();
            }

            if (_counter == UIntPtr.Zero || XSyncQueryCounter(_display, _counter, out var value) == 0)
                return new((TimeSpan?)null);
            return new(TimeSpan.FromMilliseconds(((long)value.High << 32) | value.Low));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return new((TimeSpan?)null);
        }
    }

    private void Initialize()
    {
        _display = XOpenDisplay(null);
        if (_display == IntPtr.Zero) return;
        if (XSyncQueryExtension(_display, out _, out _) == 0 || XSyncInitialize(_display, out _, out _) == 0) return;

        var list = XSyncListSystemCounters(_display, out var count);
        if (list == IntPtr.Zero) return;
        for (var i = 0; i < count; i++)
        {
            var counter = Marshal.PtrToStructure<X11SystemCounter>(list + i * Marshal.SizeOf<X11SystemCounter>());
            if (Marshal.PtrToStringAnsi(counter.Name) == "IDLETIME") _counter = counter.Counter;
        }

        XSyncFreeSystemCounterList(list);
    }

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(string? name);

    [DllImport("libXext.so.6")]
    private static extern int XSyncQueryExtension(IntPtr display, out int eventBase, out int errorBase);

    [DllImport("libXext.so.6")]
    private static extern int XSyncInitialize(IntPtr display, out int major, out int minor);

    [DllImport("libXext.so.6")]
    private static extern IntPtr XSyncListSystemCounters(IntPtr display, out int count);

    [DllImport("libXext.so.6")]
    private static extern void XSyncFreeSystemCounterList(IntPtr list);

    [DllImport("libXext.so.6")]
    private static extern int XSyncQueryCounter(IntPtr display, UIntPtr counter, out X11SyncValue value);
}
