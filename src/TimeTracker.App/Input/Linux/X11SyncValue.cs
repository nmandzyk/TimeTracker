using System.Runtime.InteropServices;

namespace TimeTracker.App.Input.Linux;

[StructLayout(LayoutKind.Sequential)]
internal struct X11SyncValue
{
    public int High;
    public uint Low;
}
