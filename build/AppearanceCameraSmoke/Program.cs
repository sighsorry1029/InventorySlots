using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;

internal static class Program
{
    private static int Main(string[] args)
    {
        // Final mod DLL, ORIGINAL game Managed, BepInEx core. No publicized DLLs.
        string[] folders = new[] { args[1], args[2], Path.GetDirectoryName(args[0])! }
            .Concat(args.Skip(3).Select(path => Directory.Exists(path) ? path : Path.GetDirectoryName(path)!)).ToArray();
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) => {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string folder in folders) { string p = Path.Combine(folder, name); if (File.Exists(p)) return Assembly.LoadFrom(p); }
            return null;
        };
        return Checks.Run(args);
    }
}

internal static class Checks
{
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_add_internal_call(string name, IntPtr function);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int HashCallback(IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int IntCallback();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int KeyCallback(UnityEngine.KeyCode key);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DestroyCallback(IntPtr target, float delay);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void EulerCallback(ref UnityEngine.Quaternion rotation, out UnityEngine.Vector3 euler);
    private static readonly HashCallback Hash = _ => 0;
    private static readonly IntCallback Offset = () => 0;
    private static readonly IntCallback Frame = () => 42;
    private static readonly KeyCallback HeldKey = key => CharacterStatChecks.HeldKeys.Contains(key) ? 1 : 0;
    private static readonly DestroyCallback Destroy = (_, _) => { };
    // ZDO's static constructor reads Quaternion.identity.eulerAngles in the engine-less Mono host.
    private static readonly EulerCallback IdentityEuler = (ref UnityEngine.Quaternion _, out UnityEngine.Vector3 result) => result = default;
    private static bool SkipNative() => false;
    private static bool _codexAdmin;
    private static bool CodexAdmin(ref bool __result) { __result = _codexAdmin; return false; }

    internal static int Run(string[] args)
    {
        // Minimal loader/Unity boundary fixtures; no game world or native camera
        // body executes. Actual hook signatures/detours use original game Mono.
        var bep = Assembly.LoadFrom(Path.Combine(args[2], "BepInEx.dll"));
        string isolated = Path.Combine(Path.GetTempPath(), "appearance-camera-smoke-" + Guid.NewGuid());
        bep.GetType("BepInEx.Paths", true)!.GetMethod("SetExecutablePath", Static)!.Invoke(null,
            new object[] { Path.Combine(isolated, "valheim.exe"), Path.Combine(isolated, "BepInEx"), args[1], new[] { args[1], args[2] } });
        Type threading = bep.GetType("BepInEx.ThreadingHelper", true)!;
        object queue = FormatterServices.GetUninitializedObject(threading);
        threading.GetField("_invokeLock", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(queue, new object());
        threading.GetField("<Instance>k__BackingField", Static)!.SetValue(null, queue);
        mono_add_internal_call("UnityEngine.Animator::StringToHash_Injected", Marshal.GetFunctionPointerForDelegate(Hash));
        mono_add_internal_call("UnityEngine.Shader::PropertyToID_Injected", Marshal.GetFunctionPointerForDelegate(Hash));
        mono_add_internal_call("UnityEngine.Object::Destroy_Injected", Marshal.GetFunctionPointerForDelegate(Destroy));
        mono_add_internal_call("UnityEngine.Object::GetOffsetOfInstanceIDInCPlusPlusObject", Marshal.GetFunctionPointerForDelegate(Offset));
        mono_add_internal_call("UnityEngine.Time::get_frameCount", Marshal.GetFunctionPointerForDelegate(Frame));
        mono_add_internal_call("UnityEngine.Input::GetKeyInt", Marshal.GetFunctionPointerForDelegate(HeldKey));
        mono_add_internal_call("UnityEngine.Quaternion::Internal_ToEulerRad_Injected", Marshal.GetFunctionPointerForDelegate(IdentityEuler));

        var mod = Assembly.LoadFrom(args[0]);
        var game = Assembly.LoadFrom(Path.Combine(args[1], "assembly_valheim.dll"));
        var unity = Assembly.LoadFrom(Path.Combine(args[1], "UnityEngine.CoreModule.dll"));
        Type camera = game.GetType("GameCamera", true)!;
        Type vector = unity.GetType("UnityEngine.Vector3", true)!;
        Type rotation = unity.GetType("UnityEngine.Quaternion", true)!;
        Type plugin = mod.GetType("InventorySlots.InventorySlotsPlugin", true)!;
        MethodInfo target = camera.GetMethod("GetCameraPosition", BindingFlags.Instance | BindingFlags.NonPublic,
            null, new[] { typeof(float), vector.MakeByRefType(), rotation.MakeByRefType() }, null)!;
        const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        FieldInfo followRoot = camera.GetField("m_playerPos", privateInstance);
        if (target == null || !target.IsPrivate || camera.GetField("m_camera", privateInstance)?.IsPrivate != true ||
            followRoot == null || !followRoot.IsPrivate || followRoot.FieldType != vector)
            throw new Exception("Expected original private camera contract");
        MethodInfo postfix = plugin.GetMethod("ApplyPathOfValheimanAppearanceCamera", Static)!;
        if (!postfix.GetParameters().Any(p => p.Name == "___m_playerPos" && p.ParameterType == vector))
            throw new Exception("Camera postfix must read the vanilla follow position by value");
        var owner = new Harmony("appearance-camera.contract-smoke");
        var foreign = new Harmony("appearance-camera.foreign-prefix");
        try
        {
            // Install before and after another camera owner; it must not claim a
            // skipped original, nor fail field injection / out-parameter binding.
            for (int order = 0; order < 2; order++)
            {
                if (order == 1) foreign.Patch(target, prefix: new HarmonyMethod(typeof(Checks), nameof(SkipNative)));
                plugin.GetMethod("InstallPathOfValheimanAppearanceCamera", Static)!.Invoke(null, new object[] { owner });
                if (order == 0) foreign.Patch(target, prefix: new HarmonyMethod(typeof(Checks), nameof(SkipNative)));
                if (!Harmony.GetPatchInfo(target).Postfixes.Any(p => p.owner == owner.Id)) throw new Exception("Missing camera postfix");
                object cameraInstance = FormatterServices.GetUninitializedObject(camera);
                object v = Activator.CreateInstance(vector, 4f, 5f, 6f)!;
                object q = Activator.CreateInstance(rotation, 0f, 0f, 0f, 1f)!;
                object[] values = { 0.02f, v, q };
                target.Invoke(cameraInstance, values);
                if ((float)vector.GetField("x")!.GetValue(values[1])! != 4f ||
                    (float)rotation.GetField("w")!.GetValue(values[2])! != 1f)
                    throw new Exception("Changed foreign camera output");
                owner.UnpatchSelf(); foreign.UnpatchSelf();
            }
            System.Console.WriteLine("PASS: original private camera and follow-position fields, Harmony field/out binding, both install orders, skipped-native output and cleanup.");
            CheckHeadLook(plugin);
            AppearanceMovementChecks.Run(plugin);
            AppearanceActionInputChecks.Run(plugin);
            foreach (string file in args.Skip(3).Where(File.Exists))
            {
                var dependency = Assembly.LoadFrom(file);
                if (dependency.GetType("AdditiveDamageModifier.StatsApi") != null)
                    CheckAdmStats(plugin, dependency, isolated);
                else if (dependency.GetType("SecondaryAttacks.SpearThrowAppearance") != null)
                    SpearFlightNetworkChecks.CheckCopiedAdapter(plugin, dependency);
                else
                    NativeHandVisualChecks.CheckArmoryContract(plugin, dependency);
            }
            NativeArmorVisualChecks.Run(plugin, game);
            SpearThrowCaptureChecks.Run(plugin);
            SpearFlightNetworkChecks.Run(plugin);
            SpearFlightGeometryChecks.Check(plugin);
            CheckTransmogConfig(plugin, isolated);
            CharacterStatChecks.Run(plugin, game);
            var markSpawn = (Action<ZDO, bool>)AccessTools.DeclaredField(AccessTools.Inner(plugin, "CodexSpawnMarker"), "SetCheated").GetValue(null);
            var isCheated = AccessTools.DeclaredMethod(game.GetType("CheatUtils", true), "IsCheated", new[] { typeof(ZDO) });
            // Keep the native marker and ZDO data store, isolating only the live world's dirty notification.
            owner.Patch(AccessTools.DeclaredMethod(typeof(ZDO), "IncreaseDataRevision"), prefix: new HarmonyMethod(typeof(Checks), nameof(SkipNative)));
            var spawned = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
            spawned.m_uid = new ZDOID(1729, 105);
            foreach (bool expected in new[] { true, false })
            {
                markSpawn(spawned, expected);
                if (!Equals(isCheated.Invoke(null, new object[] { spawned }), expected))
                    throw new InvalidOperationException("The Codex grant must persist the game's spawn marker.");
            }
            System.Console.WriteLine("PASS: Codex spawn marker binds and round-trips on the original game Mono runtime.");
            var persistence = AccessTools.Inner(plugin, "AzuContainerPersistence");
            if (AccessTools.Field(persistence, "Save").GetValue(null) == null ||
                AccessTools.DeclaredMethod(typeof(Container), "Save", Type.EmptyTypes)?.IsPrivate != true)
                throw new InvalidOperationException("Appearance must bind the original private Container.Save.");
            System.Console.WriteLine("PASS: appearance material persistence binds original private Container.Save.");
            return 0;
        }
        finally { owner.UnpatchSelf(); foreign.UnpatchSelf(); }
    }

    // Optional: both real mod DLLs, with BepInEx startup/config isolated from any live player or server.
    private static void CheckAdmStats(Type slots, Assembly adm, string isolated)
    {
        const string id = "sighsorry.AdditiveDamageModifier";
        var registry = BepInEx.Bootstrap.Chainloader.PluginInfos;
        var info = (BepInEx.PluginInfo)FormatterServices.GetUninitializedObject(typeof(BepInEx.PluginInfo));
        var provider = adm.GetType("AdditiveDamageModifier.AdditiveDamageModifierPlugin", true)!;
        AccessTools.PropertySetter(typeof(BepInEx.PluginInfo), "Instance").Invoke(info,
            new[] { FormatterServices.GetUninitializedObject(provider) });
        var cfg = new ConfigFile(Path.Combine(isolated, "adm-stats.cfg"), false) { SaveOnConfigSet = false };
        var cap = cfg.Bind("fixture", "cap", 200);
        var scale = cfg.Bind("fixture", "scale", 1f);
        AccessTools.Field(provider, "_fallDamageCap").SetValue(null, cap);
        AccessTools.Field(provider, "_fallDamageMultiplier").SetValue(null, scale);
        var curve = adm.GetType("AdditiveDamageModifier.CharacterUpdateGroundContactFallDamagePatch", true)!;
        var readResistance = AccessTools.DeclaredMethod(slots, "TryGetAdmPlayerResistance");
        var readFall = AccessTools.DeclaredMethod(slots, "TryGetAdmFallDamageStats");
        object[] resistance = { HitData.DamageType.Fire, HitData.DamageModifier.Resistant, 0f };
        object[] fall = { 0f, 0f };
        registry.Add(id, info);
        try
        {
            AccessTools.DeclaredMethod(slots, "InitializeAdmStatsCompatibility").Invoke(null, null);
            if ((bool)readResistance.Invoke(null, resistance) || (bool)readFall.Invoke(null, fall))
                throw new Exception("Uninitialized ADM provided Stats values");
            var ground = AccessTools.DeclaredMethod(typeof(Character), "UpdateGroundContact");
            var il = PatchProcessor.GetOriginalInstructions(ground);
            _ = ((System.Collections.Generic.IEnumerable<CodeInstruction>)AccessTools.DeclaredMethod(curve, "Transpiler")
                .Invoke(null, new object[] { il })).ToList();
            // Simulate the providers' successful initialization/PoV hand-off; no combat or RPC.
            AccessTools.PropertySetter(provider, "StatsReady").Invoke(null, new object[] { true });
            if (!(bool)readResistance.Invoke(null, resistance) || Math.Abs((float)resistance[2] - .7f) > .0001f ||
                !(bool)readFall.Invoke(null, fall) || (float)fall[0] != 200f || (float)fall[1] != 36f)
                throw new Exception("ADM Stats delegates failed to read original fall curve or resistance");
            AccessTools.PropertySetter(provider, "ResistancePatchesEnabled").Invoke(null, new object[] { false });
            scale.Value = 2f;
            if ((bool)readResistance.Invoke(null, resistance) || !(bool)readFall.Invoke(null, fall) || (float)fall[1] != 20f)
                throw new Exception("PoV hand-off incorrectly disabled fall or cached an old value");
            System.Console.WriteLine("PASS: actual ADM/InventorySlots Stats API binding on game Mono; cold, active, resistance hand-off and live fall settings.");
        }
        finally
        {
            registry.Remove(id);
            AccessTools.PropertySetter(provider, "StatsReady").Invoke(null, new object[] { false });
            AccessTools.PropertySetter(provider, "ResistancePatchesEnabled").Invoke(null, new object[] { true });
            AccessTools.Field(provider, "_fallDamageCap").SetValue(null, null);
            AccessTools.Field(provider, "_fallDamageMultiplier").SetValue(null, null);
            AccessTools.Field(slots, "_admResistance").SetValue(null, null);
            AccessTools.Field(slots, "_admFall").SetValue(null, null);
        }
    }

    private static void CheckHeadLook(Type plugin)
    {
        var events = typeof(CharacterAnimEvent);
        var target = AccessTools.DeclaredMethod(events, "UpdateLookat", Type.EmptyTypes);
        if (target == null || !target.IsPrivate || target.ReturnType != typeof(void))
            throw new InvalidOperationException("Missing original private head IK method.");
        var owner = new Harmony("appearance.smoke.head-ik");
        var foreign = new Harmony("appearance.smoke.skip-head-ik");
        try
        {
            AccessTools.DeclaredMethod(plugin, "InstallAppearanceHeadLook").Invoke(null, new object[] { owner });
            var patched = owner.GetPatchedMethods().ToArray();
            if (patched.Length != 1 || patched[0] != target ||
                !Harmony.GetPatchInfo(target).Postfixes.Any(p => p.owner == owner.Id))
                throw new InvalidOperationException("Expected a postfix scoped to the original head IK method.");
            // No Unity rig or active gallery in the isolated host. Invoke the patched
            // animation callback and check the native look cache with and without a competing prefix.
            var rig = (CharacterAnimEvent)FormatterServices.GetUninitializedObject(events);
            var direction = AccessTools.DeclaredField(events, "m_headLookDir");
            var weight = AccessTools.DeclaredField(events, "m_lookAtWeight");
            var previous = new UnityEngine.Vector3(.1f, .2f, .7f);
            direction.SetValue(rig, previous);
            weight.SetValue(rig, .4f);
            target.Invoke(rig, null);
            foreign.Patch(target, prefix: new HarmonyMethod(typeof(Checks), nameof(SkipNative)));
            target.Invoke(rig, null);
            if ((UnityEngine.Vector3)direction.GetValue(rig) != previous || (float)weight.GetValue(rig) != .4f)
                throw new InvalidOperationException("Inactive head IK changed the native look cache.");
            System.Console.WriteLine("PASS: original head IK postfix and private field binding, inactive and skipped look passes preserve the native cache.");
        }
        finally { owner.UnpatchSelf(); foreign.UnpatchSelf(); }
    }

    private static void CheckTransmogConfig(Type plugin, string isolated)
    {
        Directory.CreateDirectory(isolated);
        string configPath = Path.Combine(isolated, "transmog.cfg");
        File.WriteAllText(configPath, "[10 - Codex]\nOpen Hovered Prefab = F8\n");
        var config = new ConfigFile(configPath, false) { SaveOnConfigSet = false };
        var instance = FormatterServices.GetUninitializedObject(plugin);
        AccessTools.Field(plugin, "<Config>k__BackingField").SetValue(instance, config);
        AccessTools.Field(plugin, "_instance").SetValue(null, instance);
        AccessTools.DeclaredMethod(plugin, "BindCharacterTabConfigs").Invoke(null, null);
        var sections = config.Keys.Select(key => key.Section).Distinct().ToArray();
        if (!sections.SequenceEqual(new[] { "10 - Codex", "11 - Appearance", "12 - Stats" }))
            throw new Exception("Unexpected character tab section order: " + string.Join(", ", sections));
        var codex = config[new ConfigDefinition("10 - Codex", "Show Codex Tab")];
        var appearance = config[new ConfigDefinition("11 - Appearance", "Show Appearance Tab")];
        var stats = config[new ConfigDefinition("12 - Stats", "Show Stats Tab")];
        foreach (var tab in new[] { codex, appearance, stats })
        {
            if (tab.DefaultValue.ToString() != "On" || IsSynced(tab) ||
                !Enum.GetNames(tab.SettingType).SequenceEqual(new[] { "Off", "On" }) ||
                config.Keys.Where(key => key.Section == tab.Definition.Section && key.Key != tab.Definition.Key)
                    .Any(key => DisplayOrder(config[key]) >= DisplayOrder(tab)))
                throw new Exception(tab.Definition.Key + " must be a default-on client toggle at the top of its section.");
        }
        if (codex.BoxedValue.ToString() != "On" || appearance.BoxedValue.ToString() != "On" ||
            config[new ConfigDefinition("10 - Codex", "Codex Grid Scroll Mode")].BoxedValue.ToString() != "Page" ||
            config[new ConfigDefinition("11 - Appearance", "Appearance Grid Scroll Mode")].BoxedValue.ToString() != "Page" ||
            stats.BoxedValue.ToString() != "On")
            throw new Exception("Unexpected character tab defaults.");
        var hidePanels = config[new ConfigDefinition("11 - Appearance", "Hide Slot Panels in Appearance")];
        var hidePanelsEnabled = AccessTools.PropertyGetter(plugin, "HideSlotPanelsInAppearance");
        if (hidePanels.DefaultValue.ToString() != "On" || IsSynced(hidePanels) || !(bool)hidePanelsEnabled.Invoke(null, null))
            throw new Exception("Appearance slot panel hiding must default to On for each client.");
        hidePanels.BoxedValue = Enum.Parse(hidePanels.SettingType, "Off");
        if ((bool)hidePanelsEnabled.Invoke(null, null))
            throw new Exception("Changing the Appearance panel preference must take effect while the mod is loaded.");
        hidePanels.BoxedValue = hidePanels.DefaultValue;
        config.Save();
        string savedCodex = File.ReadAllText(configPath);
        if (config[new ConfigDefinition("10 - Codex", "Open Hovered Prefab")].GetSerializedValue() != "F8" ||
            !savedCodex.Contains("Open Hovered Prefab = F8"))
            throw new Exception("The configured Codex lookup shortcut must persist.");
        int DisplayOrder(ConfigEntryBase entry)
        {
            return entry.Description.Tags.Where(t => t.GetType().Name == "ConfigurationManagerAttributes")
                .Select(t => t.GetType().GetProperty("Order")?.GetValue(t)).OfType<int>().Single();
        }
        var ordered = config.Keys.Where(key => key.Section == codex.Definition.Section)
            .Select(key => config[key]).OrderByDescending(DisplayOrder).ToArray();
        string[] expectedOrder = { "Show Codex Tab", "Force Show Only Known", "Enable Cheating", "Open Hovered Prefab",
            "Go Back Hotkey", "Go Forward Hotkey", "Codex Grid Scroll Mode", "Show Codex Sort Dividers", "Use Item Blacklist" };
        if (!ordered.Select(entry => entry.Definition.Key).SequenceEqual(expectedOrder) ||
            ordered.Select(DisplayOrder).Distinct().Count() != ordered.Length)
            throw new Exception("Unexpected Codex display order: " + string.Join(", ", ordered.Select(entry => entry.Definition.Key)));
        foreach (string stored in new[] { "Off", "On" })
        {
            codex.BoxedValue = codex.DefaultValue;
            File.WriteAllText(config.ConfigFilePath, "[10 - Codex]\nShow Codex Tab = " + stored + "\n");
            config.Reload();
            if (codex.BoxedValue.ToString() != stored)
                throw new Exception("Unexpected Codex toggle after loading " + stored);
        }
        var statsScroll = config[new ConfigDefinition("12 - Stats", "Stats Scroll Mode")];
        var statsScrollTag = statsScroll.Description.Tags.Single(tag => tag.GetType().Name.StartsWith("SyncedConfigEntry", StringComparison.Ordinal));
        if (statsScroll.BoxedValue.ToString() != "Row" ||
            (bool)AccessTools.Field(statsScrollTag.GetType(), "SynchronizedConfig").GetValue(statsScrollTag))
            throw new Exception("Stats scrolling must default to Row and be configurable on each client.");
        statsScroll.BoxedValue = Enum.Parse(statsScroll.SettingType, "Page");
        if (!ReferenceEquals(AccessTools.Field(plugin, "_statsScrollMode").GetValue(null), statsScroll))
            throw new Exception("Stats scrolling must use the bound setting.");
        var breakdown = (ConfigEntry<KeyboardShortcut>)config[new ConfigDefinition("12 - Stats", "Show Calculation Details Hotkey")];
        if (breakdown.GetSerializedValue() != "LeftShift" || IsSynced(breakdown) ||
            !ReferenceEquals(AccessTools.Field(plugin, "_statsBreakdownKey").GetValue(null), breakdown))
            throw new Exception("Stats calculation details must use the local shortcut that defaults to LeftShift.");
        var selectedColor = AccessTools.DeclaredField(plugin, "CodexSelectedItemBackgroundColor");
        var rgba = (UnityEngine.Color32)(UnityEngine.Color)selectedColor.GetValue(null);
        if (!selectedColor.IsInitOnly || rgba.r != 0xFF || rgba.g != 0x94 || rgba.b != 0x29 || rgba.a != 0x70)
            throw new Exception("The Codex selected-item background must remain fixed at FF942970 RGBA.");
        var drawGrid = AccessTools.DeclaredMethod(AccessTools.Inner(plugin, "EncyclopediaPage"), "DrawGrid");
        var detailCell = AccessTools.Inner(AccessTools.Inner(plugin, "EncyclopediaDetail"), "IconCell");
        foreach (var method in new[] { drawGrid, AccessTools.DeclaredMethod(detailCell, "Bind") })
            if (!PatchProcessor.GetOriginalInstructions(method).Any(i => i.LoadsField(selectedColor)))
                throw new Exception("Codex selection color missing from " + method);
        System.Console.WriteLine("PASS: all nine Codex settings in display order, saved config cleanup and fixed selection color.");
        var forcedKnowledge = (ConfigEntry<bool>)config[new ConfigDefinition("10 - Codex", "Force Show Only Known")];
        var useBlacklist = (ConfigEntry<bool>)config[new ConfigDefinition("10 - Codex", "Use Item Blacklist")];
        bool IsSynced(ConfigEntryBase option)
        {
            var tag = option.Description.Tags.Single(t => t.GetType().Name.StartsWith("SyncedConfigEntry", StringComparison.Ordinal));
            return (bool)AccessTools.Field(tag.GetType(), "SynchronizedConfig").GetValue(tag);
        }
        var cheating = (ConfigEntry<bool>)config[new ConfigDefinition("10 - Codex", "Enable Cheating")];
        var back = (ConfigEntry<KeyboardShortcut>)config[new ConfigDefinition("10 - Codex", "Go Back Hotkey")];
        var forward = (ConfigEntry<KeyboardShortcut>)config[new ConfigDefinition("10 - Codex", "Go Forward Hotkey")];
        if (cheating.Value || back.GetSerializedValue() != "Mouse3" || forward.GetSerializedValue() != "Mouse4" ||
            IsSynced(cheating) || IsSynced(back) || IsSynced(forward))
            throw new Exception("Codex admin actions must default off, with local mouse back and mouse forward bindings.");
        if (forcedKnowledge.Value || !useBlacklist.Value || !IsSynced(forcedKnowledge) || IsSynced(useBlacklist))
            throw new Exception("Codex forced knowledge must be server-synced and default off. The default-on blacklist is local.");
        CheckCodexDiscoveryFilter(plugin, forcedKnowledge, cheating);

        File.AppendAllText(config.ConfigFilePath, "\n[4 - Crafting]\nShow Crafting Grid Item Names = Off\nMerge Favorite Outlines = Off\nCrafting Grid Scroll Mode = Page\n");
        config.Reload();
        AccessTools.DeclaredMethod(plugin, "BindCraftingClientConfigs").Invoke(null, null);
        config.Save();
        string savedConfig = File.ReadAllText(config.ConfigFilePath);
        if (savedConfig.Contains("Show Crafting Grid Item Names =") || savedConfig.Contains("Merge Favorite Outlines =") ||
            config[new ConfigDefinition("4 - Crafting", "Crafting Grid Scroll Mode")].BoxedValue.ToString() != "Page")
            throw new Exception("Retired crafting settings must disappear while the saved scroll preference is preserved.");

        var setting = AccessTools.Property(plugin, "ShowOtherPlayersOriginalEquipment");
        var entry = (ConfigEntryBase)AccessTools.Field(plugin, "_showOtherPlayersOriginalEquipment").GetValue(null);
        var syncTag = entry.Description.Tags.Single(tag => tag.GetType().Name.StartsWith("SyncedConfigEntry", StringComparison.Ordinal));
        if (!ReferenceEquals(config[entry.Definition], entry) || (bool)setting.GetValue(null) ||
            (bool)AccessTools.Field(syncTag.GetType(), "SynchronizedConfig").GetValue(syncTag))
            throw new Exception("Other players' originals must bind as a local, default-off setting.");
        setting.SetValue(null, true);
        if (!(bool)setting.GetValue(null) || entry.BoxedValue.ToString() != "On")
            throw new Exception("The viewer toggle did not update the bound config entry.");
        var crossFamily = (ConfigEntryBase)AccessTools.Field(plugin, "_allowCrossFamilyWeaponLooks").GetValue(null);
        var policy = AccessTools.Property(plugin, "AllowCrossFamilyWeaponLooks");
        var policyTag = crossFamily.Description.Tags.Single(tag => tag.GetType().Name.StartsWith("SyncedConfigEntry", StringComparison.Ordinal));
        if (!ReferenceEquals(config[crossFamily.Definition], crossFamily) || (bool)policy.GetValue(null) ||
            !(bool)AccessTools.Field(policyTag.GetType(), "SynchronizedConfig").GetValue(policyTag))
            throw new Exception("Cross-family melee looks must default to off and sync from the server.");
        crossFamily.BoxedValue = Enum.Parse(crossFamily.SettingType, "On");
        if (!(bool)policy.GetValue(null) || (int)AccessTools.Field(plugin, "_transmogVisualRefreshPending").GetValue(null) == 0)
            throw new Exception("Changing the weapon policy must request an equipment refresh.");
        foreach (var pair in new[] { ("_nativeTransmogCostMode", "Materials"), ("_nativeTransmogMaterialPercent", "10") })
        {
            var price = (ConfigEntryBase)AccessTools.Field(plugin, pair.Item1).GetValue(null);
            var sync = price.Description.Tags.Single(tag => tag.GetType().Name.StartsWith("SyncedConfigEntry", StringComparison.Ordinal));
            if (!ReferenceEquals(config[price.Definition], price) || price.BoxedValue.ToString() != pair.Item2 ||
                !(bool)AccessTools.Field(sync.GetType(), "SynchronizedConfig").GetValue(sync))
                throw new Exception("Transmog cost mode and recipe percent must have their documented defaults and sync from the server.");
        }
        var pricing = plugin.Assembly.GetType("InventorySlots.NativeTransmogPricing", true)!;
        var parsed = (System.Collections.IDictionary)AccessTools.DeclaredMethod(pricing, "ParseOverrides").Invoke(null,
            new object[] { "DualAxeDemonic_TW: true, false, dualaxe, Iron:3, SurtlingCore:2, Bloodbag:2" });
        var rule = parsed["DualAxeDemonic_TW"];
        var materials = (System.Collections.IDictionary)AccessTools.Field(rule.GetType(), "Materials").GetValue(rule);
        if (!(bool)AccessTools.Field(rule.GetType(), "LookEnabled").GetValue(rule) ||
            (bool)AccessTools.Field(rule.GetType(), "RequireDiscovery").GetValue(rule) ||
            !Equals(AccessTools.Field(rule.GetType(), "Family").GetValue(rule), "dualaxe") ||
            materials.Count != 3 || !Equals(materials["Iron"], 3) || !Equals(materials["SurtlingCore"], 2) || !Equals(materials["Bloodbag"], 2))
            throw new Exception("The installed mod must read the compact Warfare rule with the bundled YAML parser.");
        bool Enabled(string id) => (bool)AccessTools.DeclaredMethod(plugin, "IsNativeLookEnabled").Invoke(null, new object[] { id });
        bool RequiresDiscovery(string id) => (bool)AccessTools.DeclaredMethod(plugin, "NativeLookRequiresDiscovery").Invoke(null, new object[] { id });
        var apply = AccessTools.DeclaredMethod(plugin, "ApplyNativeTransmogYaml");
        if (Enabled("SP_Sword") || !Enabled("sp_Sword") || !Enabled("CapeOdin") || !RequiresDiscovery("SP_Sword") ||
            !(bool)apply.Invoke(null, new object?[] { "SP_Sword: true, false, auto", null, false }) ||
            !Enabled("SP_Sword") || RequiresDiscovery("SP_Sword"))
            throw new Exception("Server rules must override donor defaults and the discovery requirement separately.");
        var requireDiscovery = config[new ConfigDefinition("11 - Appearance", "Require Appearance Discovery")];
        var fromContainers = config[new ConfigDefinition("11 - Appearance", "Discover Appearances From Open Containers")];
        foreach (var option in new[] { requireDiscovery, fromContainers })
        {
            var tag = option.Description.Tags.Single(t => t.GetType().Name.StartsWith("SyncedConfigEntry", StringComparison.Ordinal));
            if (!(bool)AccessTools.Field(tag.GetType(), "SynchronizedConfig").GetValue(tag))
                throw new Exception("Appearance discovery options must sync from the server.");
        }
        if (requireDiscovery.BoxedValue.ToString() != "On" || fromContainers.BoxedValue.ToString() != "On")
            throw new Exception("Discovery must default to equipment carried or seen in an opened container.");
        var revision = AccessTools.Field(plugin, "_nativeReferenceRevision");
        var costMode = config[new ConfigDefinition("11 - Appearance", "Cost Mode")];
        var pendingRefresh = AccessTools.Field(plugin, "_transmogVisualRefreshPending");
        foreach (string mode in new[] { "Free", "PoV", "Coins" })
        {
            int previousRevision = (int)revision.GetValue(null);
            pendingRefresh.SetValue(null, 0);
            costMode.BoxedValue = Enum.Parse(costMode.SettingType, mode);
            if (costMode.BoxedValue.ToString() != mode || previousRevision == (int)revision.GetValue(null) ||
                (int)pendingRefresh.GetValue(null) == 0)
                throw new Exception("Changing Cost Mode to " + mode + " must refresh prices in the gallery and reference.");
        }
        var blacklist = (ConfigEntry<string>)config[new ConfigDefinition("11 - Appearance", "Appearance Recipe Material Blacklist")];
        var blacklistSync = blacklist.Description.Tags.Single(tag => tag.GetType().Name.StartsWith("SyncedConfigEntry", StringComparison.Ordinal));
        var matcherField = AccessTools.Field(plugin, "_nativeRecipeMaterialBlacklist");
        bool SkipsIngredient(string id)
        {
            var matcher = matcherField.GetValue(null);
            return (bool)AccessTools.DeclaredMethod(matcher.GetType(), "IsMatch").Invoke(matcher, new object[] { id });
        }
        if (blacklist.Value != "" || !(bool)AccessTools.Field(blacklistSync.GetType(), "SynchronizedConfig").GetValue(blacklistSync) ||
            !SkipsIngredient("MoldArmorGoldChest") || SkipsIngredient("Iron"))
            throw new Exception("The recipe blacklist must sync and start with only its built-in prefab exclusions.");
        int before = (int)revision.GetValue(null);
        pendingRefresh.SetValue(null, 0);
        blacklist.Value = "iRoN; Simple_*_Socket";
        if (!SkipsIngredient("Iron") || !SkipsIngredient("Simple_Red_Socket") || (int)revision.GetValue(null) == before ||
            (int)pendingRefresh.GetValue(null) == 0)
            throw new Exception("A new recipe material blacklist must refresh prices in the gallery and reference.");
        blacklist.Value = "";
        if (SkipsIngredient("Iron") || !SkipsIngredient("Armor_mold"))
            throw new Exception("Clearing the custom exclusions must retain the built-in mold exclusions.");
        before = (int)revision.GetValue(null);
        requireDiscovery.BoxedValue = Enum.Parse(requireDiscovery.SettingType, "Off");
        if (RequiresDiscovery("HelmetBronze") || before == (int)revision.GetValue(null) ||
            !(bool)apply.Invoke(null, new object?[] { "SP_Sword: true, true, auto", null, false }) || !RequiresDiscovery("SP_Sword"))
            throw new Exception("Changing the default must invalidate the reference and preserve explicit discovery requirements.");
        requireDiscovery.BoxedValue = Enum.Parse(requireDiscovery.SettingType, "On");
        var fallbackPrice = (ConfigEntry<int>)config[new ConfigDefinition("11 - Appearance", "Unclassified Coins")];
        var validator = fallbackPrice.Description.AcceptableValues;
        if (fallbackPrice.Value != 50 || validator.GetType().GetProperty("MaxValue") != null ||
            validator.GetType().GetProperty("AcceptableValues") != null)
            throw new Exception("Unclassified Coins must default to 50 in an integer input.");
        fallbackPrice.Value = int.MaxValue;
        if (fallbackPrice.Value != int.MaxValue) throw new Exception("The full integer coin price must round-trip exactly.");
        fallbackPrice.Value = -1;
        if (fallbackPrice.Value != 0) throw new Exception("Negative coin prices must clamp to zero.");
        costMode.BoxedValue = Enum.Parse(costMode.SettingType, "Materials");
        File.WriteAllText(config.ConfigFilePath, "[11 - Appearance]\nDiscover Appearances From Open Containers = Off\nUnclassified Coins = 10\nCost Mode = Coins\n");
        config.Reload();
        if (fromContainers.BoxedValue.ToString() != "Off" || fallbackPrice.Value != 10 || costMode.BoxedValue.ToString() != "Coins")
            throw new Exception("Stored discovery, cost mode and coin settings must take precedence over the defaults.");
        string path = Path.Combine(isolated, "Transmog.yml");
        var refresh = AccessTools.DeclaredMethod(plugin, "RefreshStockTransmogInstructions");
        File.WriteAllText(path, "# Coin prices by appearance prefab. Uncomment and edit the example to override a tier price.\r\n# HelmetBronze: 25\r\n");
        refresh.Invoke(null, new object[] { path });
        if (!File.ReadAllText(path).Contains("lookEnabled, requireDiscovery, family")) throw new Exception("The stock file must explain the new schema.");
        const string custom = "# My note\r\nHelmetBronze: true, false, auto\r\n";
        File.WriteAllText(path, custom);
        refresh.Invoke(null, new object[] { path });
        if (File.ReadAllText(path) != custom) throw new Exception("Editing instructions changed the user's override file.");
        System.Console.WriteLine("PASS: BepInEx binds server settings, recipe blacklist updates, compact donor rules and stock-only instructions.");

        AccessTools.DeclaredMethod(plugin, "BindItemRuleConfigs").Invoke(null, null);
        var trash = config[new ConfigDefinition("7 - Inventory Buttons", "Trash Button")];
        var confirm = config[new ConfigDefinition("7 - Inventory Buttons", "Confirm Trash Deletion")];
        if (IsSynced(trash) || IsSynced(confirm) || trash.BoxedValue.ToString() != "On" || confirm.BoxedValue.ToString() != "On")
            throw new Exception("Trash and confirmation must default on locally.");
        var enabled = AccessTools.DeclaredMethod(plugin, "IsInventoryTrashButtonEnabled");
        foreach (string mode in new[] { "Off", "Auto", "On" })
        {
            trash.BoxedValue = Enum.Parse(trash.SettingType, mode);
            if ((bool)enabled.Invoke(null, null) != (mode != "Off"))
                throw new Exception("Trash availability did not follow the local button mode " + mode);
        }
        System.Console.WriteLine("PASS: local trash modes and confirmation.");
    }

    private static void CheckCodexDiscoveryFilter(Type plugin, ConfigEntry<bool> forced, ConfigEntry<bool> cheating)
    {
        var boundary = new Harmony("codex.smoke.admin-status");
        var permission = plugin.Assembly.GetType("InventorySlots.AppearanceCommandAccess", true);
        var effective = AccessTools.Property(plugin, "EncyclopediaKnownOnly");
        bool originalDebug = Player.m_debugMode;
        try
        {
            boundary.Patch(AccessTools.DeclaredMethod(permission, "HasCodexAdminAccess"),
                prefix: new HarmonyMethod(typeof(Checks), nameof(CodexAdmin)));
            foreach (bool force in new[] { false, true })
            foreach (bool debug in new[] { false, true })
            foreach (bool admin in new[] { false, true })
            foreach (bool enableCheating in new[] { false, true })
            {
                forced.Value = force;
                Player.m_debugMode = debug;
                _codexAdmin = admin;
                cheating.Value = enableCheating;
                if ((bool)effective.GetValue(null) != (force && !(admin && debug)))
                    throw new Exception($"Incorrect Codex discovery filter for force={force}, debug={debug}, admin={admin}, cheating={enableCheating}.");
            }
        }
        finally
        {
            Player.m_debugMode = originalDebug;
            cheating.Value = false;
            forced.Value = false;
            boundary.UnpatchSelf();
        }
        System.Console.WriteLine("PASS: Codex discovery restrictions respect debug mode and admin status with cheating enabled or disabled.");
    }
}
