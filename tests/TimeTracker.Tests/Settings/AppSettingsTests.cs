using TimeTracker.Core.Settings;

namespace TimeTracker.Tests.Settings;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tt-").FullName;

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Idle_timeout_is_clamped_and_persisted()
    {
        var settings = new AppSettings(SettingsPath) { IdleTimeoutMinutes = 241 };
        Assert.Equal(240, new AppSettings(SettingsPath).IdleTimeoutMinutes);
        settings.IdleTimeoutMinutes = -1;
        Assert.Equal(0, new AppSettings(SettingsPath).IdleTimeoutMinutes);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"IdleTimeoutMinutes":-5}""")]
    [InlineData("""{"IdleTimeoutMinutes":"x"}""")]
    public void Invalid_settings_fall_back_to_15_minutes(string json)
    {
        File.WriteAllText(SettingsPath, json);
        Assert.Equal(15, new AppSettings(SettingsPath).IdleTimeoutMinutes);
    }
}
