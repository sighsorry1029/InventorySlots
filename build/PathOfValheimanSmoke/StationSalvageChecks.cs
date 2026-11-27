using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;

internal static class StationSalvageChecks
{
    private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool atRuneCarver;
    private static int salvageCalls, disenchantCalls;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NativeGetKey(int key);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float NativeRandom();
    private static readonly NativeGetKey AltHeld = key => key == 308 ? 1 : 0;
    private static readonly NativeRandom RandomValue = () => .5f;
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_add_internal_call(string name, IntPtr method);

    private static bool ObserveSalvage() { ++salvageCalls; return true; }
    private static bool ObserveDisenchant() { ++disenchantCalls; return true; }
    private static bool IsRuneCarverFixture() => atRuneCarver;

    // Keep the original click and craft dispatchers. Replace the inventory mutations
    // and supply deterministic input, station and eligible item in headless Mono.
    private static IEnumerable<CodeInstruction> SalvageFixtureBody(MethodBase __originalMethod)
    {
        switch (__originalMethod.Name)
        {
            case "Salvage": yield return CodeInstruction.Call(typeof(StationSalvageChecks), nameof(ObserveSalvage)); break;
            case "Disenchant": yield return CodeInstruction.Call(typeof(StationSalvageChecks), nameof(ObserveDisenchant)); break;
            case "Runecarver": yield return CodeInstruction.Call(typeof(StationSalvageChecks), nameof(IsRuneCarverFixture)); break;
            case "Can":
            case "Allowed": yield return new CodeInstruction(OpCodes.Ldc_I4_1); break;
            case "UpdateCraftingPanel": break;
            default: throw new ArgumentException(__originalMethod.Name);
        }
        yield return new CodeInstruction(OpCodes.Ret);
    }

    internal static void Run(Type plugin, Assembly pov, Action<bool, string> check)
    {
        Type craft = pov.GetType("PassiveTree.CraftSalvage", true)!;
        MethodInfo Native(string name) => craft.GetMethod(name, Statics)!;
        var shortcut = craft.GetNestedType("Gui_RightClick", BindingFlags.NonPublic)!.GetMethod("Prefix", Statics)!;
        var submit = craft.GetNestedType("Gui_Do", BindingFlags.NonPublic)!.GetMethod("Prefix", Statics)!;
        var config = (ConfigEntryBase)plugin.GetField("_enablePovStationSalvage", Statics)!.GetValue(null)!;
        var player = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var grid = (InventoryGrid)FormatterServices.GetUninitializedObject(typeof(InventoryGrid));
        var gui = (InventoryGui)FormatterServices.GetUninitializedObject(typeof(InventoryGui));
        var item = new ItemDrop.ItemData();
        var local = AccessTools.Field(typeof(Player), "m_localPlayer");
        var previousPlayer = local.GetValue(null);
        var savedConfig = config.BoxedValue;
        var selection = AccessTools.Field(typeof(InventoryGui), "m_craftUpgradeItem");
        var salvaging = AccessTools.Field(craft, "salvaging");
        var wasSalvaging = salvaging.GetValue(null);
        bool Click() => (bool)shortcut.Invoke(null, new object[] { grid, item, true })!;
        bool Submit()
        {
            selection.SetValue(gui, item);
            salvaging.SetValue(null, true);
            return (bool)submit.Invoke(null, new object[] { gui, player })!;
        }
        var production = new Harmony("smoke.pov.station-salvage");
        var fixture = new Harmony("smoke.pov.station-salvage.engine");
        try
        {
            // Mono JIT also resolves Random.value in the intercepted native mutation.
            mono_add_internal_call("UnityEngine.Input::GetKeyInt", Marshal.GetFunctionPointerForDelegate(AltHeld));
            mono_add_internal_call("UnityEngine.Random::get_value", Marshal.GetFunctionPointerForDelegate(RandomValue));
            plugin.GetMethod("InstallPathOfValheimanStationSalvage", Statics)!.Invoke(null, new object[] { pov, production });
            foreach (MethodInfo method in new[] { Native("Salvage"), Native("Disenchant"), Native("Runecarver"), Native("Allowed"),
                         pov.GetType("PassiveTree.Loot.Disenchant", true)!.GetMethod("Can", Statics)!,
                         AccessTools.DeclaredMethod(typeof(InventoryGui), "UpdateCraftingPanel", new[] { typeof(bool) }) })
                fixture.Patch(method, transpiler: new HarmonyMethod(typeof(StationSalvageChecks), nameof(SalvageFixtureBody)));

            local.SetValue(null, player);
            salvageCalls = disenchantCalls = 0;
            atRuneCarver = false;
            check(!Click() && salvageCalls == 1, "station Salvage: default On consumes the native Alt-right-click");
            check(!Submit() && salvageCalls == 2, "station Salvage: default On dispatches native tab submission");
            config.BoxedValue = Enum.Parse(config.SettingType, "Off");
            check(Click() && salvageCalls == 2, "station Salvage: Off leaves right-click available to the game");
            check(!Submit() && salvageCalls == 2, "station Salvage: stale tab submission neither salvages nor falls through to normal crafting");
            atRuneCarver = true;
            check(!Click() && disenchantCalls == 1, "station Salvage: Rune Carver Disenchant shortcut remains available while Off");
            check(!Submit() && disenchantCalls == 2, "station Salvage: Rune Carver Disenchant tab remains available while Off");
            atRuneCarver = false;
            config.BoxedValue = config.DefaultValue;
            check(!Click() && salvageCalls == 3, "station Salvage: re-enabling immediately restores the native shortcut");
        }
        finally
        {
            salvaging.SetValue(null, wasSalvaging);
            local.SetValue(null, previousPlayer);
            config.BoxedValue = savedConfig;
            fixture.UnpatchSelf();
            production.UnpatchSelf();
        }
    }
}
