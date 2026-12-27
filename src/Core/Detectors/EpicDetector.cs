using System.IO;
using System.Text.Json;

namespace Ludex.Core.Detectors;

/// <summary>Reads the Epic Games Launcher's installation log, or the .item manifests of the old launcher.</summary>
public static class EpicDetector
{
    public static List<InstalledGame> Detect() => Detect(
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "com.epicgames.eglv2"),
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests"));

    /// <remarks>
    /// The log replaces the legacy folder instead of adding to it: see docs/architecture.md.
    /// </remarks>
    public static List<InstalledGame> Detect(string dataDir, string legacyManifestsDir)
    {
        var log = Path.Combine(dataDir, "installations.jsonl");
        return File.Exists(log)
            ? DetectFromLog(log, Path.Combine(dataDir, "cache", "prod", "catalog-cache.json"))
            : DetectLegacy(legacyManifestsDir);
    }

    private static List<InstalledGame> DetectFromLog(string log, string catalogFile)
    {
        var installations = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var line in ReadShared(log).Split('\n'))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (Text(doc.RootElement, "installationId") is { } installationId)
                    installations[installationId] = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                // A blank or half-written line.
            }
        }

        using var catalog = ReadCatalog(catalogFile);
        var games = new List<InstalledGame>();

        foreach (var entry in installations.Values)
        {
            if (IsTrue(entry, "deleted") || !IsTrue(entry, "complete")) continue;
            if (Text(entry, "dir") is not { } installPath) continue;

            var itemId = Text(entry, "itemId");
            var artifactId = Text(entry, "artifactId");

            games.Add(new InstalledGame
            {
                Name = CatalogTitle(catalog, itemId)
                    ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(installPath)),
                Store = GameStore.Epic,
                StoreGameId = itemId ?? artifactId,
                InstallPath = installPath,
                IconPath = ExecutableIcon(installPath, Text(entry, "launchExecutable")),
                LaunchTarget = LaunchUri(Text(entry, "namespace"), itemId, artifactId)
            });
        }

        return games;
    }

    /// <summary>The launcher may be writing while we read.</summary>
    private static string ReadShared(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static JsonDocument? ReadCatalog(string file)
    {
        try
        {
            return JsonDocument.Parse(ReadShared(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static string? CatalogTitle(JsonDocument? catalog, string? itemId) =>
        catalog is null || itemId is null
            ? null
            : Text(Child(Child(Child(catalog.RootElement, "items"), itemId), "item"), "title");

    private static JsonElement Child(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var child) ? child : default;

    private static string? Text(JsonElement element, string name) =>
        Child(element, name) is { ValueKind: JsonValueKind.String } child && child.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static bool IsTrue(JsonElement element, string name) => Child(element, name).ValueKind == JsonValueKind.True;

    // Flow's image loader extracts the embedded icon from an .exe, so pointing at it is enough.
    private static string? ExecutableIcon(string installPath, string? executable)
    {
        if (executable is null) return null;

        var path = Path.Combine(installPath, executable);
        return File.Exists(path) ? path : null;
    }

    private static string? LaunchUri(string? catalogNamespace, string? itemId, string? artifactId)
    {
        if (artifactId is null) return null;

        var app = catalogNamespace is not null && itemId is not null
            ? $"{catalogNamespace}:{itemId}:{artifactId}"
            : artifactId;
        return $"com.epicgames.launcher://apps/{app}?action=launch";
    }

    private static List<InstalledGame> DetectLegacy(string manifestsDir)
    {
        var games = new List<InstalledGame>();

        if (!Directory.Exists(manifestsDir)) return games;

        string[] files;
        try
        {
            files = Directory.GetFiles(manifestsDir, "*.item");
        }
        catch
        {
            return games;
        }

        foreach (var file in files)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;

                if (root.TryGetProperty("bIsIncompleteInstall", out var incomplete) &&
                    incomplete.ValueKind == JsonValueKind.True)
                    continue;

                if (!root.TryGetProperty("DisplayName", out var nameEl)) continue;
                if (!root.TryGetProperty("InstallLocation", out var pathEl)) continue;

                var name = nameEl.GetString();
                var installPath = pathEl.GetString();
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(installPath)) continue;

                var id = root.TryGetProperty("CatalogItemId", out var catalogEl)
                    ? catalogEl.GetString()
                    : root.TryGetProperty("AppName", out var appEl) ? appEl.GetString() : null;

                var icon = ExecutableIcon(installPath, Text(root, "LaunchExecutable"));

                // The launcher URI keys off AppName, not the catalog id used for matching.
                string? launch = null;
                if (root.TryGetProperty("AppName", out var appNameEl) &&
                    appNameEl.GetString() is { Length: > 0 } appName)
                {
                    launch = $"com.epicgames.launcher://apps/{appName}?action=launch&silent=true";
                }

                games.Add(new InstalledGame
                {
                    Name = name,
                    Store = GameStore.Epic,
                    StoreGameId = id,
                    InstallPath = installPath,
                    IconPath = icon,
                    LaunchTarget = launch
                });
            }
            catch
            {
                // Malformed manifest — skip.
            }
        }

        return games;
    }
}
