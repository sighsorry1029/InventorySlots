using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using InventorySlots;
using UnityEngine;

internal static class Program
{
    // Use the existing MonoHost launcher with the game's runtime DLL, Managed directory,
    // Mono etc directory, this test executable, and its BepInEx core directory.
    private static void Main(string[] args)
    {
        // Runtime detours use the same HarmonyX/MonoMod binaries as the installed game.
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string path = System.IO.Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return System.IO.File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Run();
    }

    private static void Run()
    {
        const string a = "fixture.weapons", b = "fixture.creatures";
        Chainloader.PluginInfos.Add(a, new BepInEx.PluginInfo(new ModA.Plugin(), a));
        Chainloader.PluginInfos.Add(b, new BepInEx.PluginInfo(new ModB.Plugin(), b));
        // Embedded ItemManagers use the same Harmony owner string even across different mod DLLs.
        var managers = new Harmony("org.bepinex.helpers.ItemManager");
        var itemHook = typeof(ModA.Plugin).GetMethod(nameof(ModA.Plugin.Prefix))!;
        var sceneHook = typeof(ModB.Plugin).GetMethod(nameof(ModB.Plugin.Prefix))!;
        var dbAwake = typeof(ObjectDB).GetMethod(nameof(ObjectDB.Awake))!;
        var sceneAwake = typeof(ZNetScene).GetMethod(nameof(ZNetScene.Awake))!;
        var db = ObjectDB.instance;
        var scene = ZNetScene.instance;
        var vanilla = new GameObject("Vanilla");
        var weapon = new GameObject("SameName");
        var creature = new GameObject("SameName");
        var hashOnly = new GameObject("RegisteredInDictionary");
        db.m_items.Add(vanilla);
        int itemCalls = 0, sceneCalls = 0;
        bool recurse = true, throwFromMod = false;
        ModA.Plugin.Register = instance =>
        {
            ++itemCalls;
            ((ObjectDB)instance).m_items.Add(weapon);
            if (recurse) scene.Awake();
            if (throwFromMod) throw new InvalidOperationException("fixture registration failed");
        };
        ModB.Plugin.Register = instance =>
        {
            ++sceneCalls;
            var current = (ZNetScene)instance;
            current.m_nonNetViewPrefabs.Add(creature);
            current.m_namedPrefabs[42] = hashOnly;
        };
        try
        {
            managers.Patch(dbAwake, prefix: new HarmonyMethod(itemHook));
            CodexPrefabRegistrationObserver.Start();
            managers.Patch(sceneAwake, prefix: new HarmonyMethod(sceneHook));
            var startup = new FejdStartup();
            startup.Awake();
            startup.Awake();
            db.Awake();
            Check(itemCalls == 1 && sceneCalls == 1, "Real Harmony dispatch ran both installed foreign callbacks");
            Check(CodexPrefabRegistrationObserver.Get(weapon)?.GUID == a, "The item belongs to its registering assembly");
            Check(CodexPrefabRegistrationObserver.Get(creature)?.GUID == b &&
                CodexPrefabRegistrationObserver.Get(hashOnly)?.GUID == b,
                "Nested registrations on non-network and dictionary-only paths keep the inner owner");
            Check(CodexPrefabRegistrationObserver.Get(vanilla) == null &&
                CodexPrefabRegistrationObserver.Get(new GameObject(weapon.name)) == null,
                "A pre-existing prefab and a same-name replacement do not acquire an owner");

            throwFromMod = true;
            recurse = false;
            try
            {
                db.Awake();
                throw new Exception("Foreign callback exception was swallowed");
            }
            catch (InvalidOperationException e) when (e.Message == "fixture registration failed") { }
            var afterFailure = new GameObject("AfterFailure");
            ModB.Plugin.Register = instance => ((ZNetScene)instance).m_prefabs.Add(afterFailure);
            scene.Awake();
            Check(CodexPrefabRegistrationObserver.Get(afterFailure)?.GUID == b,
                "A failed callback propagates its exception and later registrations remain independent");

            var copiedVanilla = new GameObject("CopiedFromNativeDb");
            var sourceDb = new ObjectDB();
            sourceDb.m_items.Add(copiedVanilla);
            var partial = new GameObject("IncompleteRegistration");
            ModB.Plugin.Register = instance =>
            {
                ((ZNetScene)instance).m_prefabs.Add(partial);
                throw new InvalidOperationException("fixture nested failure");
            };
            ModA.Plugin.Register = instance =>
            {
                ((ObjectDB)instance).CopyOtherDB(sourceDb);
                try { scene.Awake(); }
                catch (InvalidOperationException e) when (e.Message == "fixture nested failure") { }
            };
            db.Awake();
            Check(db.m_items.Contains(copiedVanilla) && scene.m_prefabs.Contains(partial) &&
                CodexPrefabRegistrationObserver.Get(copiedVanilla) == null && CodexPrefabRegistrationObserver.Get(partial) == null,
                "A parent callback cannot claim a native copy or a failed child registration");

            db.m_items.RemoveAll(item => item == weapon);
            ModB.Plugin.Register = instance => ((ZNetScene)instance).m_prefabs.Add(weapon);
            scene.Awake();
            Check(CodexPrefabRegistrationObserver.Get(weapon) == null,
                "Two independent claims for the same prefab instance remain unattributed");
        }
        finally { CodexPrefabRegistrationObserver.Stop(); }

        var stopped = new GameObject("AfterStop");
        ModB.Plugin.Register = instance => ((ZNetScene)instance).m_prefabs.Add(stopped);
        scene.Awake();
        Check(scene.m_prefabs.Contains(stopped) && CodexPrefabRegistrationObserver.Get(stopped) == null,
            "Stopping tracking keeps the foreign callback installed and ends observation");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }
}
