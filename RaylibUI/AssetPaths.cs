namespace RaylibUI;

internal static class AssetPaths
{
    public static string Resolve(params string[] pathParts)
    {
        var relativePath = Path.Combine(pathParts);
        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, relativePath),
            Path.Combine(Environment.CurrentDirectory, relativePath),
            Path.Combine(Environment.CurrentDirectory, "RaylibUI", relativePath)
        };

        // On platforms that cannot read their own package as files (Android, iOS)
        // the bundled data is unpacked into the app's data directory and pointed
        // at by RHYCIV_DATA_DIR; it is searched before anything beside the app.
        var dataDir = Environment.GetEnvironmentVariable("RHYCIV_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(dataDir))
        {
            candidates.Insert(0, Path.Combine(dataDir, relativePath));
        }

        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }
}
