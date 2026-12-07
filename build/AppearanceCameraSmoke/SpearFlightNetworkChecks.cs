using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class SpearFlightNetworkChecks
{
    private static bool _originals, _showTab;
    private static ZNetView? _observer;
    private const long LocalSession = 571;

    private static bool Originals(ref bool __result) { __result = _originals; return false; }
    private static bool ShowTab(ref bool __result) { __result = _showTab; return false; }
    private static bool Owner(ZNetView __instance, ref bool __result) { __result = !ReferenceEquals(__instance, _observer); return false; }
    private static bool Session(ref long __result) { __result = LocalSession; return false; }
    private static bool SkipRevision() => false;
    private static bool Equality(object __0, object __1, ref bool __result) { __result = ReferenceEquals(__0, __1); return false; }

    internal static void CheckCopiedAdapter(Type plugin, Assembly secondary)
    {
        var api = secondary.GetType("SecondaryAttacks.SpearThrowAppearance", true)!;
        var capture = AccessTools.PropertyGetter(api, "CapturePreview");
        var originals = AccessTools.PropertyGetter(api, "ShowOriginal");
        var bind = AccessTools.DeclaredMethod(plugin, "BindCopiedSpearAppearance");
        var reset = AccessTools.DeclaredMethod(plugin, "ShutdownCopiedSpearAppearance");
        var handles = AccessTools.DeclaredMethod(plugin, "IsSecondaryAttacksCopiedThrow");
        var setup = AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.Setup));
        var postfix = AccessTools.DeclaredMethod(secondary.GetType("SecondaryAttacks.ProjectileSetupCopiedThrowVisualPatch", true), "Postfix");
        var active = (List<Attack>)AccessTools.DeclaredField(secondary.GetType("SecondaryAttacks.CopiedThrowProjectileVisualSystem", true),
            "ActiveCopiedThrowBursts").GetValue(null);
        var attack = Blank<Attack>();
        var owner = new Harmony("sighsorry.SecondaryAttacks");
        try
        {
            bind.Invoke(null, new object[] { secondary });
            if (capture.Invoke(null, null) != null) throw new Exception("Copied throw adapter bound to an inactive SecondaryAttacks hook.");
            owner.Patch(setup, postfix: new HarmonyMethod(postfix));
            bind.Invoke(null, new object[] { secondary });
            if (capture.Invoke(null, null) is not Func<Player, ItemDrop.ItemData, int?> ||
                originals.Invoke(null, null) is not Func<long, bool> || (bool)handles.Invoke(null, new object[] { attack }))
                throw new Exception("Missing production SecondaryAttacks presentation callbacks or native boundary.");
            active.Add(attack);
            if (!(bool)handles.Invoke(null, new object[] { attack })) throw new Exception("Copied burst still handled as native.");
            active.Remove(attack);
            reset.Invoke(null, null);
            if (capture.Invoke(null, null) != null || originals.Invoke(null, null) != null)
                throw new Exception("Stale SecondaryAttacks appearance callbacks survived shutdown.");
            System.Console.WriteLine("PASS: installed SecondaryAttacks DLL and original Projectile.Setup hook, active-burst ownership, optional binding and cleanup.");
        }
        finally
        {
            active.Remove(attack);
            reset.Invoke(null, null);
            owner.UnpatchSelf();
        }
    }

    internal static void Run(Type plugin)
    {
        var boundary = new Harmony("appearance.smoke.spear-flight-network");
        var publish = AccessTools.DeclaredMethod(plugin, "PublishSpearThrowAppearance");
        var update = AccessTools.DeclaredMethod(plugin, "UpdateSpearFlight");
        var forget = AccessTools.DeclaredMethod(plugin, "ForgetSpearFlight");
        var flights = (IDictionary)AccessTools.DeclaredField(plugin, "SpearFlights").GetValue(null);
        int key = (int)AccessTools.DeclaredField(plugin, "SpearFlightLookKey").GetValue(null);
        int source = unchecked((int)0x92000001), registered = unchecked((int)0xb2000003), preview = 42;
        var projectile = Blank<Projectile>();
        projectile.m_respawnItemOnHit = true;
        var local = Blank<ZNetView>();
        var observed = Blank<ZNetView>();
        var launchZdo = Blank<ZDO>();
        var observerZdo = Blank<ZDO>();
        launchZdo.m_uid = new ZDOID(LocalSession, 71);
        observerZdo.m_uid = new ZDOID(LocalSession + 1, 72);
        AccessTools.Field(typeof(ZNetView), "m_zdo").SetValue(local, launchZdo);
        AccessTools.Field(typeof(ZNetView), "m_zdo").SetValue(observed, observerZdo);
        _observer = observed;
        int drawn(ZNetView view) => (int)AccessTools.Field(flights[view]!.GetType(), "DrawnLook").GetValue(flights[view]);
        void launch(ZNetView view, int commit, int draft) => publish.Invoke(null, new object[] { projectile, view, source, commit, draft });
        void refresh(ZNetView view) => update.Invoke(null, new object[] { projectile, view });
        void require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
        try
        {
            void Patch(System.Reflection.MethodInfo target, string prefix) =>
                boundary.Patch(target, prefix: new HarmonyMethod(typeof(SpearFlightNetworkChecks), prefix));
            Patch(AccessTools.PropertyGetter(plugin, "ShowOtherPlayersOriginalEquipment"), nameof(Originals));
            Patch(AccessTools.PropertyGetter(plugin, "ShowAppearanceTab"), nameof(ShowTab));
            Patch(AccessTools.DeclaredMethod(typeof(ZNetView), "IsOwner"), nameof(Owner));
            Patch(AccessTools.DeclaredMethod(typeof(ZDOMan), "GetSessionID"), nameof(Session));
            Patch(AccessTools.DeclaredMethod(typeof(ZDO), "IncreaseDataRevision"), nameof(SkipRevision));
            Patch(AccessTools.DeclaredMethod(typeof(UnityEngine.Object), "CompareBaseObjects"), nameof(Equality));
            _showTab = true;
            // Original ZDO storage and production local/observer state. The Unity scene has no ObjectDB.
            launch(local, 0, 0);
            refresh(observed);
            require(flights.Count == 0, "Unmarked native projectiles allocated appearance state.");
            _originals = true;
            launch(local, 0, preview);
            require(drawn(local) == preview && launchZdo.GetLong(key) == 0, "Local-only spear preview leaked or disappeared.");
            launch(local, registered, 0);
            long packed = launchZdo.GetLong(key);
            require((int)(packed >> 32) == source && unchecked((int)packed) == registered && drawn(local) == 0,
                "An original preview lost the paid look on the network.");
            launch(local, registered, preview);
            refresh(local);
            require(drawn(local) == preview && launchZdo.GetLong(key) == packed, "Local preview altered the registered packet.");
            launch(observed, registered, preview);
            require(observerZdo.GetLong(key) == 0 && !flights.Contains(observed), "An observer published a throw.");
            observerZdo.Set(key, packed);
            refresh(observed);
            require(drawn(observed) == 0, "Show originals ignored a late observer packet.");
            _originals = false;
            refresh(observed);
            require(drawn(observed) == registered, "Observer did not switch to the registered look in flight.");
            launch(local, registered, registered);
            _showTab = false;
            refresh(local); refresh(observed);
            require(drawn(local) == registered && drawn(observed) == registered && launchZdo.GetLong(key) == packed,
                "Hiding the Appearance tab must preserve both players' committed visuals and the owner's published look.");
            forget.Invoke(null, new object[] { local });
            _originals = true;
            refresh(local);
            require(drawn(local) == registered, "A streamed-back local throw was treated as another player's.");
            forget.Invoke(null, new object[] { local }); forget.Invoke(null, new object[] { observed });
            projectile.m_respawnItemOnHit = false;
            refresh(observed);
            require(flights.Count == 0, "A non-recoverable projectile used native spear presentation.");
            System.Console.WriteLine("PASS: native spear owner and observer, private and original previews, late ZDO, in-flight preferences, original item and flight cleanup.");
        }
        finally
        {
            forget.Invoke(null, new object[] { local }); forget.Invoke(null, new object[] { observed });
            boundary.UnpatchSelf();
            _observer = null;
            _originals = _showTab = false;
        }
    }

    private static T Blank<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
}
