using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 4) throw new ArgumentException("mod.dll, original PoV.dll, game Managed, BepInEx core, [optional dependency directory]");
        string[] roots = new[] { args[2], args[3], Path.GetDirectoryName(args[0])!, Path.GetDirectoryName(args[1])! }
            .Concat(args.Skip(4)).ToArray();
        AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
        {
            string name = new AssemblyName(request.Name).Name + ".dll";
            foreach (string root in roots)
            {
                string candidate = Path.Combine(root, name);
                if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
            }
            return null;
        };
        try { return Checks.Run(args, roots); }
        catch (Exception error) { System.Console.Error.WriteLine(error); return 1; }
    }
}

internal static class Checks
{
    private const BindingFlags Statics = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private const BindingFlags Instances = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private const string CapabilityOwner = "sighsorry.InventorySlots.pov.stat-bar-scaling";
    private static int checks;
    private static float captured;
    private static int captures;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int IntCall();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int HashCall(IntPtr data);
    private static readonly IntCall Offset = () => 0;
    private static readonly HashCall Hash = _ => 0;
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_add_internal_call(string name, IntPtr function);

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static int Run(string[] args, string[] roots)
    {
        Assembly bep = Assembly.LoadFrom(Path.Combine(args[3], "BepInEx.dll"));
        string isolated = Path.Combine(Path.GetTempPath(), "inventory-hud-stat-smoke-" + Guid.NewGuid());
        bep.GetType("BepInEx.Paths", true)!.GetMethod("SetExecutablePath", Statics)!.Invoke(null,
            new object[] { Path.Combine(isolated, "valheim.exe"), Path.Combine(isolated, "BepInEx"), args[2], roots });
        Type threading = bep.GetType("BepInEx.ThreadingHelper", true)!;
        object queue = FormatterServices.GetUninitializedObject(threading);
        threading.GetField("_invokeLock", Instances)!.SetValue(queue, new object());
        threading.GetField("<Instance>k__BackingField", Statics)!.SetValue(null, queue);
        mono_add_internal_call("UnityEngine.Animator::StringToHash_Injected", Marshal.GetFunctionPointerForDelegate(Hash));
        mono_add_internal_call("UnityEngine.Shader::PropertyToID_Injected", Marshal.GetFunctionPointerForDelegate(Hash));
        mono_add_internal_call("UnityEngine.Object::GetOffsetOfInstanceIDInCPlusPlusObject", Marshal.GetFunctionPointerForDelegate(Offset));

        Assembly mod = Assembly.LoadFrom(args[0]);
        Type plugin = mod.GetType("InventorySlots.InventorySlotsPlugin", true)!;
        Check(!mod.GetReferencedAssemblies().Any(a => a.Name == "PathOfValheiman"), "PoV remains optional in final mod metadata");
        var config = new ConfigFile(Path.Combine(isolated, "test.cfg"), false) { SaveOnConfigSet = false };
        ConfigEntryBase mode = BindMode(plugin, config);
        MethodInfo[] sizes = new[] { "SetHealthBarSize", "SetStaminaBarSize", "SetEitrBarSize" }
            .Select(name => AccessTools.DeclaredMethod(typeof(Hud), name, new[] { typeof(float) })).ToArray();
        Check(sizes.All(m => m != null && m.ReturnType == typeof(void) && !m.IsStatic), "original HUD size contracts exist");
        object hud = FormatterServices.GetUninitializedObject(typeof(Hud));
        var engine = new Harmony("smoke.hud-stat.engine-boundary");
        var inventory = new Harmony("smoke.hud-stat.inventory");
        var povHooks = new Harmony("treextr.pathofvalheiman");
        try
        {
            // Only the Unity presentation body is substituted. Both mods' real
            // prefixes, PoV Cap/Length and the optional bridge execute on game Mono.
            foreach (MethodInfo size in sizes)
                engine.Patch(size, transpiler: new HarmonyMethod(typeof(Checks), nameof(CaptureSizeBody)));
            InstallInventory(mod, inventory);
            SetMode(mode, "Logarithmic");
            Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "PathOfValheiman"), "native fallback runs before PoV loads");
            foreach (MethodInfo size in sizes) Near(InvokeSize(size, hud, 1000f), ExpectedLog(1000f), size.Name + " native fallback");
            SetMode(mode, "Linear");
            foreach (MethodInfo size in sizes) Near(InvokeSize(size, hud, 1000f), 1280f, size.Name + " native linear fallback");
            inventory.UnpatchSelf();

            Assembly pov = Assembly.LoadFrom(args[1]);
            Type povPlugin = pov.GetType("PassiveTree.Plugin", true)!;
            Type bars = pov.GetType("PassiveTree.HudBars", true)!;
            MethodInfo length = AccessTools.DeclaredMethod(bars, "Length", new[] { typeof(float) });
            MethodInfo cap = AccessTools.DeclaredMethod(bars, "Cap", new[] { typeof(float) });
            Check(length.IsPublic && cap.IsPrivate, "original PoV public Length/private Cap access contract");
            var capSetting = config.Bind("test", "pov-cap", 300f, "");
            AccessTools.Field(povPlugin, "HudBarCap").SetValue(null, capSetting);
            Near(InvokeFloat(length, 1000f), 384f, "warm original PoV Length before bridge installation");
            Near(InvokeFloat(cap, 1280f), 384f, "warm original PoV Cap before bridge installation");
            CheckSharedCallers(pov, bars, length);
            Rejects(() => Call(plugin, "VerifyPathOfValheimanStatBarScaling", pov), "detached PoV hooks are rejected");
            povHooks.CreateClassProcessor(AccessTools.Inner(bars, "Health")).Patch();
            Rejects(() => Call(plugin, "VerifyPathOfValheimanStatBarScaling", pov), "partial PoV hook installation is rejected");
            povHooks.UnpatchSelf();

            for (int order = 0; order < 2; order++)
            {
                if (order == 0) { InstallPoV(bars, povHooks); InstallInventory(mod, inventory); }
                else { InstallInventory(mod, inventory); InstallPoV(bars, povHooks); }
                SetMode(mode, "Linear");
                foreach (MethodInfo size in sizes)
                    Near(InvokeSize(size, hud, 1000f), Math.Max(25f, capSetting.Value) / 25f * 32f,
                        "warm real HUD prefix before optional bridge installation");
                try { Call(plugin, "VerifyPathOfValheimanStatBarScaling", pov); }
                catch
                {
                    foreach (CodeInstruction instruction in PatchProcessor.GetOriginalInstructions(length))
                        System.Console.WriteLine(instruction + " [labels=" + string.Join(",", instruction.labels) + "]");
                    throw;
                }
                Call(plugin, "InitializePathOfValheimanStatBarScaling", pov);
                Check(Ready(plugin), "stat scaling capability ready, install order " + order);
                Check(Harmony.GetPatchInfo(length)?.Prefixes.Any(p => p.owner == CapabilityOwner) == true &&
                      Harmony.GetPatchInfo(cap)?.Prefixes.Any(p => p.owner == CapabilityOwner) == true,
                    "optional owner patches Length and Cap");
                int patchCount = Harmony.GetPatchInfo(length)!.Prefixes.Count(p => p.owner == CapabilityOwner);
                Call(plugin, "InitializePathOfValheimanStatBarScaling", pov);
                Check(Harmony.GetPatchInfo(length)!.Prefixes.Count(p => p.owner == CapabilityOwner) == patchCount,
                    "repeat initialization does not duplicate patches");

                foreach (float limit in new[] { 300f, 75f, 900f })
                {
                    capSetting.Value = limit;
                    SetMode(mode, "Logarithmic");
                    foreach (float value in new[] { 0f, 25f, 100f, 125f, 300f, 1000f, 10000f })
                    {
                        float expected = ExpectedLog(value);
                        Near(InvokeFloat(length, value), expected, "PoV shared Length logarithmic");
                        Near(InvokeFloat(cap, value * 32f / 25f), value * 32f / 25f, "PoV Cap bypass avoids double compression");
                        foreach (MethodInfo size in sizes) Near(InvokeSize(size, hud, value), expected, size.Name + " exactly one logarithmic scale");
                    }
                    // Same total resource must occupy the same extent. Fill and
                    // held/max ratios stay linear inside that compressed extent.
                    float total = 800f + 200f;
                    float shared = InvokeFloat(length, total);
                    Near(shared, InvokeSize(sizes[0], hud, total), "Rune Shield + Applied Ward extent matches health extent");
                    Near(shared, InvokeSize(sizes[2], hud, total), "reserved eitr extent matches eitr extent");
                    Near(shared * (200f / total) + shared * (800f / total), shared, "reserved and usable extents partition shared span");

                    SetMode(mode, "Linear");
                    foreach (float value in new[] { 25f, 100f, 300f, 1000f })
                    {
                        float expected = Math.Min(value, Math.Max(25f, limit)) * 32f / 25f;
                        Near(InvokeFloat(length, value), expected, "Linear restores original PoV configured cap");
                        Near(InvokeFloat(cap, value * 32f / 25f), expected, "Linear restores original Cap");
                        foreach (MethodInfo size in sizes) Near(InvokeSize(size, hud, value), expected, size.Name + " Linear cap");
                    }
                }
                SetMode(mode, "Logarithmic");
                Near(InvokeFloat(length, 1000f), ExpectedLog(1000f), "runtime Linear to Log switch needs no reinstall");
                new Harmony(CapabilityOwner).UnpatchSelf();
                Call(plugin, "ResetPathOfValheimanStatBarScaling");
                Check(!Ready(plugin), "reset clears capability ready state");
                Check(!(Harmony.GetPatchInfo(length)?.Owners.Contains(CapabilityOwner) ?? false) &&
                      !(Harmony.GetPatchInfo(cap)?.Owners.Contains(CapabilityOwner) ?? false), "reset removes only bridge hooks");
                Check(sizes.All(m => Harmony.GetPatchInfo(m)?.Owners.Contains(povHooks.Id) == true), "reset preserves foreign PoV hooks");
                Near(InvokeFloat(length, 1000f), 900f / 25f * 32f, "reset restores original Length");
                povHooks.UnpatchSelf(); inventory.UnpatchSelf();
            }

            InstallPoV(bars, povHooks);
            var foreignConversion = new Harmony("smoke.hud-stat.changed-conversion");
            try
            {
                foreignConversion.Patch(cap, postfix: new HarmonyMethod(typeof(Checks), nameof(ForeignConversion)));
                Rejects(() => Call(plugin, "VerifyPathOfValheimanStatBarScaling", pov), "foreign modification of conversion is rejected");
            }
            finally { foreignConversion.UnpatchSelf(); }
            // A matching name/signature with unrelated semantics must not enable
            // the bridge or leave a half-installed patch behind.
            Assembly malformed = MalformedContract();
            Call(plugin, "InitializePathOfValheimanStatBarScaling", malformed);
            Check(!Ready(plugin), "unrecognized same-signature contract rejected");
            Check(!new Harmony(CapabilityOwner).GetPatchedMethods().Any(), "rejected contract leaves no bridge patches");
            Check(sizes.All(m => Harmony.GetPatchInfo(m)?.Owners.Contains(povHooks.Id) == true), "contract rejection preserves foreign PoV hooks");
            Near(InvokeFloat(length, 1000f), 1152f, "contract rejection preserves original PoV cap");
            povHooks.UnpatchSelf();
            InstallInventory(mod, inventory);
            SetMode(mode, "Logarithmic");
            foreach (MethodInfo size in sizes) Near(InvokeSize(size, hud, 1000f), ExpectedLog(1000f), "native functionality remains after rejection");
            System.Console.WriteLine($"PASS {checks} HUD stat scaling checks on original game Mono and PoV.");
            return 0;
        }
        finally
        {
            new Harmony(CapabilityOwner).UnpatchSelf();
            Call(plugin, "ResetPathOfValheimanStatBarScaling");
            povHooks.UnpatchSelf(); inventory.UnpatchSelf(); engine.UnpatchSelf();
        }
    }

    private static ConfigEntryBase BindMode(Type plugin, ConfigFile config)
    {
        FieldInfo field = plugin.GetField("_playerStatBarLengthScaling", Statics)!;
        Type valueType = field.FieldType.GetGenericArguments()[0];
        MethodInfo bind = typeof(ConfigFile).GetMethods().Single(m => m.Name == "Bind" && m.IsGenericMethod &&
            m.GetParameters().Length == 4 && m.GetParameters()[0].ParameterType == typeof(string) &&
            m.GetParameters()[3].ParameterType == typeof(string));
        var entry = (ConfigEntryBase)bind.MakeGenericMethod(valueType).Invoke(config,
            new object[] { "test", "scale-mode", Enum.Parse(valueType, "Linear"), "" })!;
        field.SetValue(null, entry);
        return entry;
    }

    private static void SetMode(ConfigEntryBase mode, string value) => mode.BoxedValue = Enum.Parse(mode.SettingType, value);
    private static bool Ready(Type plugin) => (bool)plugin.GetField("_povStatBarScalingReady", Statics)!.GetValue(null)!;
    private static object? Call(Type plugin, string name, params object[] args) => plugin.GetMethod(name, Statics)!.Invoke(null, args);
    private static float InvokeFloat(MethodInfo method, float value) => (float)method.Invoke(null, new object[] { value })!;
    private static float InvokeSize(MethodInfo method, object hud, float value)
    {
        captured = float.NaN; captures = 0;
        method.Invoke(hud, new object[] { value / 25f * 32f });
        Check(captures == 1, "HUD presentation body executes once");
        return captured;
    }
    private static float ExpectedLog(float value) =>
        (value <= 100f ? Math.Max(0f, value) : 100f + 100f * (float)Math.Log(value / 100f)) / 25f * 32f;
    private static void CaptureSize(float size) { captured = size; captures++; }
    private static void ForeignConversion(ref float __result) => __result += 1f;
    private static IEnumerable<CodeInstruction> CaptureSizeBody()
    {
        yield return new CodeInstruction(OpCodes.Ldarg_1);
        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Checks), nameof(CaptureSize)));
        yield return new CodeInstruction(OpCodes.Ret);
    }
    private static void InstallInventory(Assembly mod, Harmony owner)
    {
        foreach (string name in new[] { "HudHealthBarLengthScalingPatch", "HudStaminaBarLengthScalingPatch", "HudEitrBarLengthScalingPatch" })
            owner.CreateClassProcessor(mod.GetType("InventorySlots." + name, true)!).Patch();
    }
    private static void InstallPoV(Type bars, Harmony owner)
    {
        foreach (string name in new[] { "Health", "Stamina", "Eitr" }) owner.CreateClassProcessor(AccessTools.Inner(bars, name)).Patch();
    }

    private static void CheckSharedCallers(Assembly pov, Type bars, MethodInfo length)
    {
        bool Calls(MethodBase method, MethodInfo target) => PatchProcessor.GetOriginalInstructions(method)
            .Any(i => i.operand is MethodInfo called && called == target);
        MethodInfo draw = AccessTools.DeclaredMethod(pov.GetType("PassiveTree.EnergyShield", true), "Draw");
        Check(Calls(draw, length), "actual Rune Shield Draw uses shared HudBars.Length");
        Check(Calls(draw, AccessTools.DeclaredMethod(pov.GetType("PassiveTree.AppliedWard", true), "LeftOn")), "actual Rune Shield includes Applied Ward");
        MethodInfo part = AccessTools.DeclaredMethod(bars, "Part");
        Check(Calls(part, length), "actual reserved resource segment uses shared Length");
        Check(Calls(AccessTools.DeclaredMethod(bars, "Reserved"), part), "actual reserved eitr uses shared segment renderer");
        Check(Calls(AccessTools.DeclaredMethod(AccessTools.Inner(bars, "HealthNotAbove"), "Postfix"), part), "actual reserved health uses shared segment renderer");
    }

    private static Assembly MalformedContract()
    {
        var name = new AssemblyName("HudStatMalformedFixture");
        AssemblyBuilder assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
        TypeBuilder type = assembly.DefineDynamicModule(name.Name).DefineType("PassiveTree.HudBars", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        type.DefineField("PixelsPer25", typeof(float), FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal).SetConstant(32f);
        foreach (string member in new[] { "Length", "Cap" })
        {
            MethodBuilder method = type.DefineMethod(member, MethodAttributes.Static | (member == "Length" ? MethodAttributes.Public : MethodAttributes.Private), typeof(float), new[] { typeof(float) });
            ILGenerator il = method.GetILGenerator(); il.Emit(OpCodes.Ldc_R4, 42f); il.Emit(OpCodes.Ret);
        }
        type.CreateType();
        return assembly;
    }
    private static void Near(float actual, float expected, string description) =>
        Check(!float.IsNaN(actual) && Math.Abs(actual - expected) <= Math.Max(0.002f, Math.Abs(expected) * 0.00001f), description + $" (actual={actual}, expected={expected})");
    private static void Rejects(Action operation, string description)
    {
        try { operation(); }
        catch (TargetInvocationException error) when (error.InnerException is NotSupportedException)
        { Check(true, description); return; }
        throw new InvalidOperationException(description);
    }
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        checks++;
    }
}
