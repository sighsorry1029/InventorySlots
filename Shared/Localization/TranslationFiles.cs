using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;

namespace InventoryLocalization;

internal static class TranslationFiles
{
    private static readonly StringComparison PathComparison = Path.DirectorySeparatorChar == '\\'
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    internal static ILookup<string, string> Find(BaseUnityPlugin plugin, string language, string[] extensions, ManualLogSource log)
    {
        var names = new Dictionary<string, (string Language, int Format)>(StringComparer.OrdinalIgnoreCase);
        string prefix = plugin.Info.Metadata.Name + ".";
        for (int i = 0; i < extensions.Length; i++)
        {
            names[prefix + "English" + extensions[i]] = ("English", i);
            names[prefix + language + extensions[i]] = (language, i);
        }

        string location = plugin.Info.Location;
        if (string.IsNullOrEmpty(location)) location = plugin.GetType().Assembly.Location;
        string? bundled = Path.GetDirectoryName(location);
        var root = new DirectoryInfo(Paths.BepInExRootPath);
        var config = new DirectoryInfo(Paths.ConfigPath);
        var plugins = new DirectoryInfo(Paths.PluginPath);
        string configPrefix = config.FullName + Path.DirectorySeparatorChar;
        var matches = new List<(string Path, string Language, int Layer, int Format)>();
        var directories = new Stack<DirectoryInfo>();
        directories.Push(root);
        // BepInEx also permits an absolute plugin directory outside its root.
        if (plugins.Exists && !plugins.FullName.Equals(root.FullName, PathComparison))
            directories.Push(plugins);
        while (directories.Count > 0)
        {
            var directory = directories.Pop();
            bool inConfigRoot = directory.FullName.Equals(config.FullName, PathComparison);
            bool packageParent = inConfigRoot || directory.FullName.Equals(plugins.FullName, PathComparison);
            int layer = inConfigRoot || directory.FullName.StartsWith(configPrefix, PathComparison) ? 2
                : directory.FullName.Equals(bundled, PathComparison) ? 0 : 1;
            try
            {
                foreach (var entry in directory.GetFileSystemInfos())
                {
                    if (entry is DirectoryInfo child)
                    {
                        if (child.FullName.Equals(plugins.FullName, PathComparison) || child.FullName.Equals(root.FullName, PathComparison))
                            continue; // Both search roots are already scheduled.
                        // Mod managers may link the config/plugins directories and the packages inside them.
                        // Do not descend into deeper directory links, which can point back to an ancestor.
                        if ((child.Attributes & FileAttributes.ReparsePoint) == 0 || packageParent || child.FullName.Equals(config.FullName, PathComparison))
                            directories.Push(child);
                    }
                    else if (names.TryGetValue(entry.Name, out var match))
                    {
                        matches.Add((entry.FullName, match.Language, layer, match.Format));
                    }
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                log.LogWarning($"Could not scan translations in '{directory.FullName}': {error.Message}");
            }
        }

        // Keep InventorySlots' JSON overrides after YAML within each layer.
        return matches.OrderBy(file => file.Layer).ThenBy(file => file.Format)
            .ThenBy(file => file.Path.Replace(Path.DirectorySeparatorChar, '/'), StringComparer.Ordinal)
            .ToLookup(file => file.Language, file => file.Path, StringComparer.OrdinalIgnoreCase);
    }
}
