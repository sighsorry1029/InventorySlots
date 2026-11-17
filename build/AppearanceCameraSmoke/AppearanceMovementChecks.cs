using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine;

internal static class AppearanceMovementChecks
{
    private static readonly Transform CameraTransform = Blank<Transform>();
    private static Vector3 _cameraForward;
    private static bool _blocked;
    private static T Blank<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static bool Clear(ref bool __result) { __result = false; return false; }
    private static bool Available(ref bool __result) { __result = true; return false; }
    private static bool Blocked(ref bool __result) { __result = _blocked; return false; }
    private static bool ReadTransform(ref Transform __result) { __result = CameraTransform; return false; }
    private static bool ReadForward(ref Vector3 __result) { __result = _cameraForward; return false; }

    internal static void Run(Type plugin)
    {
        var owner = new Harmony("appearance.smoke.movement");
        var boundary = new Harmony("appearance.smoke.movement-environment");
        var player = Blank<Player>();
        var oldPlayer = Player.m_localPlayer;
        var state = AccessTools.Field(plugin, "_povAppearanceCamera");
        var currentView = AccessTools.Field(plugin, "_povCharacterView");
        object cameraSession = FormatterServices.GetUninitializedObject(state.FieldType);
        object view = FormatterServices.GetUninitializedObject(currentView.FieldType);
        var frame = AccessTools.Field(state.FieldType, "PoseFrame");
        var look = AccessTools.Field(typeof(Character), "m_lookDir");
        var controls = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetControls));
        void Patch(MethodBase method, string prefix) =>
            boundary.Patch(method, prefix: new HarmonyMethod(typeof(AppearanceMovementChecks), prefix));
        void Move(Vector3 input, Vector3 expected, string label)
        {
            player.SetControls(input, false, false, false, false, false, false, false, false, false, false);
            if ((player.GetMoveDir() - expected).sqrMagnitude > .00001f ||
                (Vector3)look.GetValue(player) != Vector3.right)
                throw new InvalidOperationException(label + " direction or gameplay look changed unexpectedly.");
        }
        try
        {
            // The original Player.SetControls computes the final world-space movement.
            // Substitute the native camera, UI/input availability and animation service.
            Patch(AccessTools.PropertyGetter(typeof(Component), "transform"), nameof(ReadTransform));
            Patch(AccessTools.PropertyGetter(typeof(Transform), "forward"), nameof(ReadForward));
            Patch(AccessTools.DeclaredMethod(plugin, "CanUsePathOfValheimanAppearanceCamera"), nameof(Available));
            Patch(AccessTools.DeclaredMethod(plugin, "IsAppearanceInputBlocked"), nameof(Blocked));
            Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.InEmote)), nameof(Clear));
            Patch(AccessTools.DeclaredMethod(typeof(ZInput), nameof(ZInput.IsGamepadActive)), nameof(Clear));
            AccessTools.DeclaredMethod(plugin, "InstallPathOfValheimanAppearanceCamera").Invoke(null, new object[] { owner });
            if (!Harmony.GetPatchInfo(controls).Prefixes.Any(patch => patch.owner == owner.Id))
                throw new InvalidOperationException("Missing movement prefix on the original Player.SetControls.");
            Player.m_localPlayer = player;
            look.SetValue(player, Vector3.right);
            AccessTools.Field(currentView.FieldType, "Player").SetValue(view, player);
            AccessTools.Field(state.FieldType, "View").SetValue(cameraSession, view);
            AccessTools.Field(state.FieldType, "Camera").SetValue(cameraSession, Blank<GameCamera>());
            currentView.SetValue(null, view);
            state.SetValue(null, cameraSession);
            frame.SetValue(cameraSession, Time.frameCount - 1);
            _cameraForward = new Vector3(0, .5f, -1f);
            Move(Vector3.forward, Vector3.back, "Preview W");
            Move(Vector3.right, Vector3.left, "Preview D");
            frame.SetValue(cameraSession, Time.frameCount - 2);
            Move(Vector3.forward, Vector3.right, "Stale camera pose");
            frame.SetValue(cameraSession, Time.frameCount);
            _blocked = true;
            Move(Vector3.forward, Vector3.right, "Blocked input");
            _blocked = false;
            AccessTools.DeclaredMethod(plugin, "ResetPathOfValheimanAppearanceCamera").Invoke(null, null);
            Move(Vector3.forward, Vector3.right, "Closed Appearance");
            owner.UnpatchSelf();
            if (Harmony.GetPatchInfo(controls).Prefixes.Any(patch => patch.owner == owner.Id))
                throw new InvalidOperationException("Movement prefix survived unpatch.");
            System.Console.WriteLine("PASS: original Player.SetControls uses preview horizontal axes, keeps player look, releases on blocked input and tab close, and unpatches.");
        }
        finally
        {
            state.SetValue(null, null);
            currentView.SetValue(null, null);
            Player.m_localPlayer = oldPlayer;
            owner.UnpatchSelf();
            boundary.UnpatchSelf();
        }
    }
}
