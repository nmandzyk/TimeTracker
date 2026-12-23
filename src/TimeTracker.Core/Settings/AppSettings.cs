using System.Text.Json;

namespace TimeTracker.Core.Settings;

public sealed class AppSettings
{
    public const int DefaultIdleTimeoutMinutes = 15;
    public const int MaxIdleTimeoutMinutes = 240;

    private readonly string? _path;
    private int _idleTimeoutMinutes = DefaultIdleTimeoutMinutes;

    public AppSettings(string? path = null)
    {
        _path = path;
        if (path is null || !File.Exists(path)) return;
        try
        {
            if (JsonSerializer.Deserialize<AppSettingsData>(File.ReadAllText(path)) is { IdleTimeoutMinutes: { } minutes }
                && minutes is >= 0 and <= MaxIdleTimeoutMinutes)
                _idleTimeoutMinutes = minutes;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
    }

    // 0 turns the idle timeout off.
    public int IdleTimeoutMinutes
    {
        get => _idleTimeoutMinutes;
        set
        {
            var minutes = Math.Clamp(value, 0, MaxIdleTimeoutMinutes);
            if (minutes == _idleTimeoutMinutes) return;
            _idleTimeoutMinutes = minutes;
            if (_path is null) return;
            try
            {
                File.WriteAllText(_path, JsonSerializer.Serialize(new AppSettingsData(minutes)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
