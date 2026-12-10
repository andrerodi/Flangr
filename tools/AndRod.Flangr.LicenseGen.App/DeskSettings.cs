using System.Text.Json;

namespace AndRod.Flangr.LicenseGen.App;

/// <summary>Remembers the key folder between runs. Never stores the passphrase or a key.</summary>
public sealed class DeskSettings(string path)
{
    private sealed record Stored(string? KeyFolder);

    public static string DefaultPath =>
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.Create
            ),
            "AndRod.Solutions", // settings folder from before the rename to Flangr; keeps the saved key folder
            "license-gen-app.json"
        );

    public string? LoadKeyFolder()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Stored>(File.ReadAllText(path))?.KeyFolder : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void SaveKeyFolder(string keyFolder)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new Stored(keyFolder)));
    }
}
