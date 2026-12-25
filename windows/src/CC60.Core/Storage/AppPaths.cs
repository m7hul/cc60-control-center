namespace CC60.Core.Storage;

public sealed class AppPaths
{
    public string RoamingDirectory { get; }
    public string LocalDirectory { get; }

    public string PresetsPath => Path.Combine(RoamingDirectory, "presets.json");
    public string SettingsPath => Path.Combine(RoamingDirectory, "settings.json");
    public string StatePath => Path.Combine(LocalDirectory, "state.json");
    public string LogsDirectory => Path.Combine(LocalDirectory, "logs");

    public AppPaths(string roamingDirectory, string localDirectory)
    {
        RoamingDirectory = RoamingDirectoryOrDefault(roamingDirectory);
        LocalDirectory = RoamingDirectoryOrDefault(localDirectory);
    }

    private static string RoamingDirectoryOrDefault(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("data directory must not be empty", nameof(path));
        }

        return Path.GetFullPath(path);
    }

    public static AppPaths ForCurrentUser()
    {
        string? overrideDirectory = Environment.GetEnvironmentVariable("CC60_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return new AppPaths(
                Path.Combine(overrideDirectory, "roaming"),
                Path.Combine(overrideDirectory, "local"));
        }

        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(roaming) || string.IsNullOrWhiteSpace(local))
        {
            throw new InvalidOperationException("could not resolve the Windows user data directories");
        }

        return new AppPaths(
            Path.Combine(roaming, "CC60"),
            Path.Combine(local, "CC60"));
    }
}
