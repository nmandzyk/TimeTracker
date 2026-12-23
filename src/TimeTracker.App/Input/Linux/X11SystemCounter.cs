using System.Runtime.InteropServices;

namespace TimeTracker.App.Input.Linux;

[StructLayout(LayoutKind.Sequential)]
internal struct X11SystemCounter
{
    public IntPtr Name;
    public UIntPtr Counter;
    public X11SyncValue Resolution;
}
