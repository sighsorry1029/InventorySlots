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

    internal static ILookup<string, string> Find(BaseUnityPlugin plugin, string language, ManualLogSource log)
    {
        string prefix = plugin.Info.Metadata.Name + ".";
        string englishFile = prefix + "English.yml";
        string selectedFile = prefix + language + ".yml";

        string location = plugin.Info.Location;
        if (string.IsNullOrEmpty(location)) location = plugin.GetType().Assembly.Location;
        string? bundled = Path.GetDirectoryName(location);
        var root = new DirectoryInfo(Paths.BepInExRootPath);
        var config = new DirectoryInfo(Paths.ConfigPath);
        var plugins = new DirectoryInfo(Paths.PluginPath);
        string configPrefix = config.FullName + Path.DirectorySeparatorChar;
        var matches = new List<(string Path, string Language, int Layer)>();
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
                    else
                    {
                        bool isEnglish = englishFile.Equals(entry.Name, StringComparison.OrdinalIgnoreCase);
                        if (isEnglish || selectedFile.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
                            matches.Add((entry.FullName, isEnglish ? "English" : language, layer));
                    }
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                log.LogWarning($"Could not scan translations in '{directory.FullName}': {error.Message}");
            }
        }

        return matches.OrderBy(file => file.Layer)
            .ThenBy(file => file.Path.Replace(Path.DirectorySeparatorChar, '/'), StringComparer.Ordinal)
            .ToLookup(file => file.Language, file => file.Path, StringComparer.OrdinalIgnoreCase);
    }
}
