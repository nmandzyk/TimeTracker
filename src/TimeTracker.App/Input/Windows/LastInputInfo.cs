using System.Runtime.InteropServices;

namespace TimeTracker.App.Input.Windows;

[StructLayout(LayoutKind.Sequential)]
internal struct LastInputInfo
{
    public uint Size;
    public uint Time;
}
