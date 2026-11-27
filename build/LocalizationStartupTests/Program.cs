using System;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using InventoryLocalization;
#if INVENTORY_SLOTS
using Localizer = LocalizationManager.Localizer;
using Plugin = InventorySlots.InventorySlotsPlugin;
#else
using Localizer = InventoryActions.LocalizationManager.Localizer;
using Plugin = InventoryActions.InventoryActionsPlugin;
#endif

internal static class Program
{
    private static int _checks;
    private static readonly string ModName = typeof(Plugin).Namespace!;
    private static readonly string TitleKey = ModName.ToLowerInvariant() + "_rules_restock_title";

    private static void Check(bool success, string name)
    {
        _checks++;
        if (!success) throw new InvalidOperationException(name);
    }

    private static void Reset()
    {
        foreach (string field in new[] { "_loaded", "_plugin" })
            typeof(Localizer).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!
                .SetValue(null, field == "_loaded" ? false : null);
        Harmony.Postfixes.Clear();
        PlatformInitializer.PlatformInitialized = false;
        Localization.Reset();
    }

    private static void Main(string[] args)
    {
        // Separate runs let the unpatched code demonstrate both failures independently.
        if (args.Length > 0 && args[0] == "early-ui")
        {
            Reset();
            Check(Plugin.TestLocalize("$" + TitleKey, "Fallback") == "Fallback", "Early UI fallback");
            Check(Localization.GetterCalls == 0, "UI must not create localization before platform startup");
            Console.WriteLine($"{ModName}: {_checks} early UI checks passed.");
            return;
        }

        string testRoot = Path.Combine(Path.GetTempPath(), "InventoryLocalizationTests-" + Guid.NewGuid().ToString("N"));
        Paths.BepInExRootPath = Directory.CreateDirectory(Path.Combine(testRoot, "BepInEx")).FullName;
        Paths.PluginPath = Path.Combine(Paths.BepInExRootPath, "plugins");
        Paths.ConfigPath = Path.Combine(Paths.BepInExRootPath, "config");
        BaseUnityPlugin plugin = new(ModName);
        plugin.Info.Location = Path.Combine(Paths.PluginPath, "z-bundled", ModName + ".dll");
        try
        {
            Reset();
            Localizer.Load(plugin);
            Check(Harmony.Postfixes.Count == 2, "Language and menu hooks installed before platform startup");
            Check(ConfigText.Get("name_lockconfiguration", "Lock Configuration") == "Lock Configuration", "Config Manager can read English before platform startup");
            Check(Localization.GetterCalls == 0, "Load must not force the lazy singleton");
            Localizer.Load(plugin);
            new FejdStartup().SetupGui();
            Check(Harmony.Postfixes.Count == 2, "Repeated load must not duplicate hooks");
            Check(Localization.GetterCalls == 0, "Early retry must defer too");
            Check(Plugin.TestLocalize("$" + TitleKey, "Fallback") == "Fallback", "Early UI fallback");

            // The dedicated server may never set PlatformInitialized. The game-provided
            // instance must still receive translations without querying preferences.
            Localization serverLocalization = new();
            serverLocalization.SetupLanguage("Korean");
            Check(serverLocalization.Localize("$" + TitleKey) == "보충 대상", "Instance hook works without client platform startup");
            Check(ConfigText.Get("section_1general", "missing") == "1 - 일반", "Config Manager uses the Korean category");
            Check(Localization.GetterCalls == 0 && Localization.PreferenceReads == 0, "Instance hook must not query singleton/preferences");

            PlatformInitializer.PlatformInitialized = true;
            Localization localization = Localization.instance;
            Check(Localization.CreatedInstances == 2, "One server fixture plus one lazy client instance; no constructor recursion");
            Check(localization.Localize("$" + TitleKey) == "Restock targets", "Default language after platform initialization");
            Check(Plugin.TestLocalize("$" + TitleKey, "Fallback") == "Restock targets", "UI uses translations after initialization");
            string guidePrefix = "$" + ModName.ToLowerInvariant() + "_feature_guide";
            Check(localization.Localize(guidePrefix + "_toggle_hint") == "[{key}] Hide", "English guide shortcut label preserves live key placeholder");
            Check(localization.Localize(guidePrefix + "_collapse_hint") == "[{key}] Collapse", "English expanded guide advertises collapse");
            Check(localization.Localize(guidePrefix + "_hidden_controller") == "{mod}: Guide hidden. Open the inventory and press {key} to show it again.", "English controller recovery describes the inventory condition");
            Check(localization.Localize(guidePrefix + "_open_inventory_hint") == "Open inventory → {action}", "English controller world hint preserves the action placeholder");
            Check(localization.Localize(guidePrefix + "_hidden") == "{mod}: Guide hidden. Press {key} to show it again.", "English hidden-guide recovery message");
            Check(!localization.Localize(guidePrefix).Contains("F1") && !localization.Localize(guidePrefix + "_controller").Contains("F1"), "English guides do not assume Configuration Manager");

            Localization.SelectedLanguage = "Korean";
            localization.SetupLanguage("Korean");
            Check(localization.Localize("$" + TitleKey) == "보충 대상", "Live language change");
            Check(localization.Localize(guidePrefix + "_toggle_hint") == "[{key}] 숨기기", "Korean guide shortcut label preserves live key placeholder");
            Check(localization.Localize(guidePrefix + "_collapse_hint") == "[{key}] 접기", "Korean expanded guide advertises collapse");
            Check(localization.Localize(guidePrefix + "_hidden_controller") == "{mod}: 가이드를 숨겼습니다. 인벤토리를 열고 {key}로 다시 표시할 수 있습니다.", "Korean controller recovery describes the inventory condition");
            Check(localization.Localize(guidePrefix + "_open_inventory_hint") == "인벤토리 열기 → {action}", "Korean controller world hint preserves the action placeholder");
            Check(localization.Localize(guidePrefix + "_hidden") == "{mod}: 가이드를 숨겼습니다. {key} 키로 다시 표시할 수 있습니다.", "Korean hidden-guide recovery message");
            Check(!localization.Localize(guidePrefix).Contains("F1") && !localization.Localize(guidePrefix + "_controller").Contains("F1"), "Korean guides do not assume Configuration Manager");
            localization.Words.Clear();
            new FejdStartup().SetupGui();
            Check(localization.Localize("$" + TitleKey) == "보충 대상", "Menu hook reloads selected language");
            localization.SetupLanguage("UntranslatedLanguage");
            Check(localization.Localize("$" + TitleKey) == "Restock targets", "English fallback preserved");
            Check(ConfigText.Get("section_1general", "missing") == "1 - General", "Config Manager switches back to the embedded English fallback");

            Directory.CreateDirectory(Paths.PluginPath);
            string externalFile = Path.Combine(Paths.PluginPath, ModName + ".Korean.yml");
            File.WriteAllText(externalFile, TitleKey + ": External override\n" +
                ModName.ToLowerInvariant() + "_cfg_name_lockconfiguration: External setting label\n");
            localization.SetupLanguage("Korean");
            Check(localization.Localize("$" + TitleKey) == "External override", "External translation overrides embedded language");
            Check(ConfigText.Get("name_lockconfiguration", "missing") == "External setting label" &&
                ConfigText.Get("section_1general", "missing") == "1 - 일반", "Partial config translation overrides one label");
            File.Delete(externalFile);
            CheckTranslationPacks(plugin, localization);

            // Late registration must apply translations even if SetupLanguage already ran.
            Reset();
            PlatformInitializer.PlatformInitialized = true;
            Localization.SelectedLanguage = "Korean";
            localization = Localization.instance;
            Check(localization.Words.Count == 0, "Late-load fixture has no mod words yet");
            Localizer.Load(plugin);
            Check(localization.Localize("$" + TitleKey) == "보충 대상", "Late load applies current language immediately");
            Check(Localization.CreatedInstances == 1, "Late load reuses game instance");
            Console.WriteLine($"{ModName}: {_checks} startup localization checks passed.");
        }
        finally
        {
            // Unique directory created by this harness; no user files are removed.
            Directory.Delete(testRoot, recursive: true);
        }
    }

    private static void CheckTranslationPacks(BaseUnityPlugin plugin, Localization localization)
    {
        string name = ModName + ".Turkish.yml";
        string otherMod = ModName == "InventorySlots" ? "InventoryActions" : "InventorySlots";
        string bundled = Path.GetDirectoryName(plugin.Info.Location)!;
        string pack = Path.Combine(Paths.PluginPath, "a-pack", "translations");
        string legacy = Path.Combine(Paths.ConfigPath, plugin.Info.Metadata.GUID + "Translations");

        static string Write(string folder, string filename, string content)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, filename);
            File.WriteAllText(path, content);
            return path;
        }

        Write(Paths.BepInExRootPath, name, "root_key: Root\n");
        Write(bundled, name, "conflict: Bundled\nbundle_key: Bundled\n");
        Write(pack, ModName.ToLowerInvariant() + ".tUrKiSh.YML", "conflict: Pack\npack_key: Pack\nformat_key: YAML\n");
        Write(pack, ModName + ".Turkish.json", "{\"format_key\":\"JSON\",\"json_only\":\"JSON\"}");
        Write(pack, ModName + ".Turkish.yaml", "yaml_only: Long extension\n");
        Write(Paths.PluginPath, ModName + ".English.yml", "fallback_key: English pack\nconflict: English pack\n");
        Write(legacy, name, "legacy_key: Personal subfolder\n");
        Write(Paths.ConfigPath, otherMod + ".Turkish.yml", "unrelated: Wrong mod\n");
        Write(Paths.ConfigPath, "Turkish.yml", "unrelated: Missing mod name\n");
        Write(Paths.ConfigPath, name + ".bak", "unrelated: Backup\n");
        string personal = Write(Paths.ConfigPath, name, "conflict: Personal\n");
        localization.SetupLanguage("Turkish");
        Check(localization.Localize("$conflict") == "Personal", "Direct config overrides one key from a translation pack");
        Check(localization.Localize("$bundle_key") == "Bundled" && localization.Localize("$pack_key") == "Pack",
            "Partial config preserves DLL-adjacent and mixed-case nested pack keys");
        Check(localization.Localize("$legacy_key") == "Personal subfolder" && localization.Localize("$root_key") == "Root",
            "Existing GUID translation folder and BepInEx root are both recognized");
        Check(localization.Localize("$fallback_key") == "English pack" && localization.Localize("$" + TitleKey) == "Restock targets",
            "An additional language falls back to external and embedded English");
        Check(!localization.Words.ContainsKey("unrelated"), "Only the complete mod and language filename is accepted");
        Check(localization.Localize("$format_key") == "YAML" && !localization.Words.ContainsKey("json_only"),
            "A .json translation neither overrides nor adds keys");
        Check(!localization.Words.ContainsKey("yaml_only"), "Only the .yml extension is accepted for YAML translations");
        File.Delete(personal);
        localization.SetupLanguage("Turkish");
        Check(localization.Localize("$conflict") == "Pack", "Reload reveals the pack ahead of the later-sorting bundled file");
        Write(Path.Combine(Paths.PluginPath, "b-pack"), name, "conflict: Later pack\n");
        localization.SetupLanguage("Turkish");
        Check(localization.Localize("$conflict") == "Later pack", "Overlapping translation packs use ordinal path order");

        string defaultPlugins = Paths.PluginPath;
        try
        {
            Paths.PluginPath = Path.Combine(Directory.GetParent(Paths.BepInExRootPath)!.FullName, "custom-plugins");
            Write(Paths.PluginPath, name, "redirected: Custom plugin folder\n");
            localization.SetupLanguage("Turkish");
            Check(localization.Localize("$redirected") == "Custom plugin folder", "BepInEx can redirect plugins outside its root");
        }
        finally
        {
            Paths.PluginPath = defaultPlugins;
        }
    }
}

#if INVENTORY_SLOTS
namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
#else
namespace InventoryActions
{
    public sealed partial class InventoryActionsPlugin
#endif
    {
        internal static string TestLocalize(string token, string fallback) => LocalizeUi(token, fallback);
    }
}
