using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using InventoryPersistence;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string CodexFileName = "codex.yml";
    private const string ExportCodex = "is_refer";
    private const string ExportCodexIcons = "is_icons";
    private static bool _codexYamlReloadQueued;
    private static Terminal.ConsoleCommand? _exportCodexCommand, _exportIconsCommand;
    private static IEnumerator<object?>? _codexExport;
    private static Terminal? _codexExportConsole;

    private static void ReloadCodexBlacklist()
    {
        string path = Path.Combine(ConfigDirectoryPath, CodexFileName);
        try
        {
            if (!File.Exists(path))
            {
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(stream);
                writer.Write(DefaultCodexYaml);
            }
            EncyclopediaCatalog.SetBlacklist(CodexFiles.ReadBlacklist(File.ReadAllText(path)));
        }
        catch (IOException ex)
        {
            Log.LogDebug($"Retrying {CodexFileName}: {ex.Message}");
            QueueYamlReload(false, false, reloadCodex: true);
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Could not read {CodexFileName}; keeping the last valid blacklist: {ex.Message}");
        }
    }

    private static void RegisterCodexCommands()
    {
        _exportCodexCommand = new Terminal.ConsoleCommand(ExportCodex, "Export Codex prefab IDs to Codex.reference.yml, including undiscovered prefabs and those listed in codex.yml.",
            args => BeginCodexExport(args.Context, false));
        _exportIconsCommand = new Terminal.ConsoleCommand(ExportCodexIcons, "Export all Codex icons as PNGs, including undiscovered prefabs and those listed in codex.yml.",
            args => BeginCodexExport(args.Context, true));
    }

    private static void UnregisterCodexCommands()
    {
        FinishCodexExport();
        UnregisterOwnedCommand(ExportCodex, ref _exportCodexCommand);
        UnregisterOwnedCommand(ExportCodexIcons, ref _exportIconsCommand);
    }

    private static void BeginCodexExport(Terminal console, bool icons)
    {
        var player = Player.m_localPlayer;
        if (!ShowEncyclopedia || player == null || player.m_isLoading || ZNetScene.instance == null || ObjectDB.instance == null)
        {
            console.AddString(LocalizeUi("$inventoryslots_codex_export_unavailable", "Enable the Codex and enter a world before exporting."));
            return;
        }
        if (_codexExport != null)
        {
            console.AddString(LocalizeUi("$inventoryslots_codex_export_busy", "A Codex export is already running."));
            return;
        }
        if (icons) CodexSourceCache.Start();
        _codexExportConsole = console;
        _codexExport = ExportCatalog(player, ObjectDB.instance, ZNetScene.instance, icons);
        console.AddString(LocalizeUi("$inventoryslots_codex_export_started", "Codex export started."));
    }

    private static void AdvanceCodexExport()
    {
        try
        {
            if (_codexExport!.MoveNext()) return;
        }
        catch (Exception ex)
        {
            ReportCodexExport(LocalizeUi("$inventoryslots_codex_export_failed", "Codex export failed") + ": " + ex.Message);
            Log.LogWarning(ex);
        }
        FinishCodexExport();
    }

    private static void FinishCodexExport()
    {
        _codexExport?.Dispose();
        _codexExport = null;
        _codexExportConsole = null;
    }

    private static void ReportCodexExport(string message)
    {
        if (_codexExportConsole != null) _codexExportConsole.AddString(message);
        Log.LogInfo(message);
    }

    private static IEnumerator<object?> ExportCatalog(Player player, ObjectDB db, ZNetScene scene, bool icons)
    {
        bool SameWorld() => player != null && player == Player.m_localPlayer && !player.m_isLoading &&
            db != null && db == ObjectDB.instance && scene != null && scene == ZNetScene.instance && ShowEncyclopedia;
        string changedMessage = LocalizeUi("$inventoryslots_codex_export_changed", "World or Codex data changed. Run the export again.");
        if (!SameWorld()) { ReportCodexExport(changedMessage); yield break; }
        var catalog = EncyclopediaCatalog.CreateForExport();
        catalog.Refresh();
        int revision = EncyclopediaCatalog.RegistrationVersion;
        var entries = catalog.Items;
        string path = icons ? Path.Combine(Paths.BepInExRootPath, "InventorySlots-Export", "icons")
            : Path.Combine(ConfigDirectoryPath, "Codex.reference.yml");
        var groups = ItemGroupRegistry.Sections.ToDictionary(s => s.Id, s => s.YamlName, StringComparer.Ordinal);
        var reference = new List<(string Kind, string Group, string Id)>();
        var provider = new EncyclopediaThumbnails.IconProvider();
        var modFolders = icons ? new CodexFiles.FileNames(Directory.CreateDirectory(path).EnumerateDirectories().Select(d => d.Name)) : null;
        var fileNames = new Dictionary<string, CodexFiles.FileNames>(StringComparer.Ordinal);
        Dictionary<string, AssetBundle>? bundles = null;
        int written = 0, skipped = 0;
        if (icons)
            while (!PrepareBrowserVanillaAssets()) yield return null;
        float deadline = Time.realtimeSinceStartup + .003f;
        foreach (var item in entries.Values.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            if (Time.realtimeSinceStartup >= deadline)
            {
                yield return null;
                deadline = Time.realtimeSinceStartup + .003f;
            }
            if (!SameWorld() || revision != EncyclopediaCatalog.RegistrationVersion)
            {
                ReportCodexExport(changedMessage);
                yield break;
            }
            if (item.Prefab == null || !EncyclopediaCatalog.CanShowItem(player, item, knownOnly: false)) continue;
            if (!icons)
            {
                string kind = item.Kind switch
                {
                    EncyclopediaKind.Item => "Items", EncyclopediaKind.Creature => "Creatures",
                    EncyclopediaKind.Piece => "Pieces", _ => "World"
                };
                string group = "";
                if (item.Kind == EncyclopediaKind.Item)
                    group = item.Data != null && groups.TryGetValue(GetDisplayItemGroupId(item.Data), out var name) ? name : "Unclassified";
                reference.Add((kind, group, item.Id));
                continue;
            }
            item.PrefabOwners?.PrepareBulk();
            string source = GetEncyclopediaSource(item, true, ref bundles);
            if (string.IsNullOrEmpty(source)) source = "Unknown";
            byte[]? png;
            try
            {
                var native = GetEncyclopediaNativeIcon(item);
                var provided = provider.Resolve(item, native);
                png = provided != null ? CodexSpritePng.Encode(provided) : EncyclopediaThumbnails.ExportSnapshot(item);
                if (png == null && native != null && item.IsSharedPieceIcon(native)) png = CodexSpritePng.Encode(native);
            }
            catch (Exception ex)
            {
                Log.LogDebug($"Could not export icon for {item.Id}: {ex.Message}");
                png = null;
            }
            if (png == null || png.Length == 0) { skipped++; continue; }
            string folder = Path.Combine(path, modFolders!.For(source));
            if (!fileNames.TryGetValue(source, out var names))
                fileNames.Add(source, names = new CodexFiles.FileNames(Directory.Exists(folder)
                    ? Directory.EnumerateFiles(folder, "*.png").Select(Path.GetFileNameWithoutExtension) : null));
            CodexFiles.PublishPng(Path.Combine(folder, names.For(item.Id) + ".png"), png);
            written++;
        }
        if (!icons)
        {
            LinkCompatibleFileWriter.WriteAllText(path, CodexFiles.Reference(reference));
            written = reference.Count;
        }
        ReportCodexExport(string.Format(LocalizeUi("$inventoryslots_codex_export_done",
            "Codex export complete. Written: {0}, skipped: {1}. {2}"), written, skipped, path));
    }
}
