using System.Runtime.InteropServices;
using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input.Windows;

internal sealed class WindowsInputSource : IInputActivitySource
{
    public ValueTask<TimeSpan?> GetIdleTimeAsync()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return new((TimeSpan?)null);
        // Both values are 32-bit tick counts that wrap after 49.7 days; unsigned subtraction handles that.
        var elapsed = unchecked((uint)Environment.TickCount - info.Time);
        // Input arriving between the two reads can make the difference slightly negative.
        return new(TimeSpan.FromMilliseconds(elapsed > int.MaxValue ? 0 : elapsed));
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
