using TimeTracker.App.Input.Linux;
using TimeTracker.App.Input.MacOS;
using TimeTracker.App.Input.Windows;
using TimeTracker.Core.Idle;

namespace TimeTracker.App.Input;

internal static class InputActivitySource
{
    public static IInputActivitySource Create()
    {
        if (OperatingSystem.IsWindows()) return new WindowsInputSource();
        if (OperatingSystem.IsMacOS()) return new MacInputSource();
        if (OperatingSystem.IsLinux()) return new LinuxInputSource();
        return new UnavailableInputSource();
    }
}
