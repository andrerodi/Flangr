using AndRod.Flangr.LicenseGen.App;

namespace AndRod.Flangr.Licensing.Tests;

public sealed class DeskSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "desk-settings-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_folder, "nested", "license-gen-app.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void SaveKeyFolder_ThenLoad_ReturnsIt()
    {
        new DeskSettings(SettingsPath).SaveKeyFolder("/media/usb/keys");

        Assert.Equal("/media/usb/keys", new DeskSettings(SettingsPath).LoadKeyFolder());
    }

    [Fact]
    public void LoadKeyFolder_NoFileOrBrokenFile_IsNull()
    {
        Assert.Null(new DeskSettings(SettingsPath).LoadKeyFolder());

        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "{ not json");
        Assert.Null(new DeskSettings(SettingsPath).LoadKeyFolder());
    }

    [Fact]
    public void DefaultPath_IsAbsolute()
    {
        Assert.True(Path.IsPathRooted(DeskSettings.DefaultPath));
    }
}
