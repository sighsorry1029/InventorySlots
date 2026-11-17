using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // Player.FixedUpdate hides the local model within 2 m of its transform origin.
    // Allow some clearance for player movement between the camera and physics updates.
    private const float AppearanceMinRootDistance = 2.2f;
    private const float AppearanceMaxPitch = 35f;

    private enum AppearanceCameraClearance { Clear, Ground, Blocked }

    // Own only an orbit session, never the player's transform/eye, native zoom,
    // camera transform or FOV. The original camera still computes its pose each
    // frame; ending this override therefore restores the current gameplay view.
    private sealed class PovAppearanceCamera
    {
        internal PovCharacterView View = null!;
        internal GameCamera Camera = null!;
        internal float Yaw, Pitch = 5f;
        internal float Zoom = 1f;
        internal float ZoomAtPlayerLimit;
        internal bool Dragging, HadItemDrag, MovementUnavailable;
        internal int InputFrame = -1;
        internal int PoseFrame = -1;
        internal int LastItemDragFrame = -2;
        internal readonly Vector3[] Corners = new Vector3[4];
        internal readonly List<RaycastResult> Hits = new();
        internal EventSystem? Events;
        internal PointerEventData? Pointer;
    }

    private static PovAppearanceCamera? _povAppearanceCamera;
    private static PovCharacterView? _povAppearanceCameraFailedView;

    private static void InstallPathOfValheimanAppearanceCamera(Harmony harmony)
    {
        // Original 1.0.21: LateUpdate updates m_playerPos before GetCameraPosition.
        // Bind the private fields on the camera that actually produced the pose.
        MethodInfo method = AccessTools.DeclaredMethod(typeof(GameCamera), "GetCameraPosition",
            new[] { typeof(float), typeof(Vector3).MakeByRefType(), typeof(Quaternion).MakeByRefType() });
        FieldInfo camera = AccessTools.DeclaredField(typeof(GameCamera), "m_camera");
        FieldInfo followPosition = AccessTools.DeclaredField(typeof(GameCamera), "m_playerPos");
        if (method == null || method.ReturnType != typeof(void) || method.IsStatic ||
            camera == null || camera.IsStatic || camera.FieldType != typeof(Camera) ||
            followPosition == null || followPosition.IsStatic || followPosition.FieldType != typeof(Vector3))
            throw new MissingMemberException("GameCamera.GetCameraPosition / m_camera / m_playerPos");
        harmony.Patch(method, postfix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(ApplyPathOfValheimanAppearanceCamera)));

        try
        {
            // The original uses Character.m_lookDir as its horizontal movement basis.
            MethodInfo controls = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetControls), new[]
            {
                typeof(Vector3), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
            });
            FieldInfo look = AccessTools.DeclaredField(typeof(Character), "m_lookDir");
            if (controls == null || controls.IsStatic || controls.ReturnType != typeof(void) ||
                look == null || look.IsStatic || look.FieldType != typeof(Vector3))
                throw new MissingMemberException("Player.SetControls / Character.m_lookDir");
            harmony.Patch(controls, prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(OrientAppearanceMovement))
                { priority = Priority.Last });
        }
        catch (Exception error)
        {
            Log.LogWarning("Appearance camera-relative movement unavailable: " + error.GetBaseException().Message);
        }
    }

    private static void InstallAppearanceHeadLook(Harmony harmony)
    {
        var type = typeof(CharacterAnimEvent);
        MethodInfo method = AccessTools.DeclaredMethod(type, "UpdateLookat", Type.EmptyTypes);
        if (method == null || method.IsStatic || method.ReturnType != typeof(void))
            throw new MissingMethodException(type.FullName, "UpdateLookat");
        foreach (var (name, fieldType) in new[] { ("m_character", typeof(Character)), ("m_head", typeof(Transform)), ("m_animator", typeof(Animator)) })
        {
            FieldInfo field = AccessTools.DeclaredField(type, name);
            if (field == null || field.IsStatic || field.FieldType != fieldType)
                throw new MissingFieldException(type.FullName, name);
        }
        harmony.Patch(method, postfix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(FaceForwardInAppearance)));
    }

    private static void FaceForwardInAppearance(CharacterAnimEvent __instance, Character ___m_character,
        Transform ___m_head, Animator ___m_animator, bool __runOriginal)
    {
        if (!__runOriginal || _povCharacterView is not { } view || !ReferenceEquals(___m_character, view.Player) ||
            !__instance.m_headRotation || ___m_head == null || ___m_animator == null ||
            !CanUsePathOfValheimanAppearanceCamera(view, GameCamera.instance)) return;

        // This runs inside OnAnimatorIK. Keep vanilla's animation weights and its networked look target.
        ___m_animator.SetLookAtPosition(___m_head.position + ___m_character.transform.forward * 10f);
    }

    private static void ResetPathOfValheimanAppearanceCamera() => _povAppearanceCamera = null;

    private static void ValidatePathOfValheimanAppearanceCamera()
    {
        // Attached/death/freefly branches bypass GetCameraPosition entirely.
        if (_povAppearanceCamera is { } orbit &&
            (orbit.View != _povCharacterView || !CanUsePathOfValheimanAppearanceCamera(orbit.View, orbit.Camera)))
            ResetPathOfValheimanAppearanceCamera();
    }

    private static bool CanUsePathOfValheimanAppearanceCamera(PovCharacterView view, GameCamera camera) =>
        !IsDedicatedServer && _instance != null && _instance.isActiveAndEnabled &&
        view.Active && !view.Closing && view.Tab == 0 && !view.Failed[0] &&
        view.Gui != null && view.Gui == InventoryGui.instance && view.Player != null && view.Player == Player.m_localPlayer &&
        view.Root != null && view.Root.gameObject.activeInHierarchy && InventoryGui.IsVisible() && !IsInventoryPanelClosing(view.Gui) &&
        Application.isFocused && Screen.width > 0 && Screen.height > 0 &&
        camera != null && camera == GameCamera.instance && !GameCamera.InFreeFly() &&
        !view.Player.IsDead() && !view.Player.IsTeleporting() && !view.Player.InIntro() && !view.Player.InCutscene() &&
        !view.Player.IsAttached();

    private static void ApplyPathOfValheimanAppearanceCamera(GameCamera __instance, Camera ___m_camera, Vector3 ___m_playerPos,
        bool __runOriginal, ref Vector3 __1, ref Quaternion __2)
    {
        PovCharacterView? view = _povCharacterView;
        try
        {
            if (!__runOriginal || view == null || view == _povAppearanceCameraFailedView || ___m_camera == null ||
                !CanUsePathOfValheimanAppearanceCamera(view, __instance))
            {
                ResetPathOfValheimanAppearanceCamera();
                return;
            }
            if (_povAppearanceCamera is not { } orbit || orbit.View != view || orbit.Camera != __instance)
                _povAppearanceCamera = orbit = new PovAppearanceCamera
                { View = view, Camera = __instance, Yaw = view.Player.transform.eulerAngles.y + 180f };

            Rect area = GetPathOfValheimanAppearanceArea(orbit);
            float previousPitch = orbit.Pitch;
            UpdatePathOfValheimanAppearanceCameraInput(orbit, area);
            orbit.PoseFrame = -1;
            var player = view.Player;
            CapsuleCollider capsule = player.GetCollider();
            if (capsule == null) return;
            Vector3 bodyCenter = player.GetCenterPoint();
            float radius = Mathf.Max(__instance.m_raycastWidth, ___m_camera.nearClipPlane + 0.05f);
            int mask = __instance.m_blockCameraMask;
            if (Physics.CheckSphere(bodyCenter, radius, mask, QueryTriggerInteraction.Ignore)) return;

            Transform playerTransform = player.transform;
            Vector3 root = playerTransform.position;
            // Match GetOffsetedEyePos's follow anchor on foot and on deck, but frame the body center.
            Vector3 followRoot = player.GetStandingOnShip() != null ? root : ___m_playerPos;
            Vector3 focus = followRoot + playerTransform.TransformVector(capsule.center);
            float height = player.GetHeight(), fov = ___m_camera.fieldOfView, aspect = ___m_camera.aspect;
            Vector3 position = default;
            Quaternion rotation = default;
            float zoomAtPlayerLimit = 0f;
            AppearanceCameraClearance clearance = CheckPitch(orbit.Pitch);
            if (clearance == AppearanceCameraClearance.Blocked) return;
            if (clearance == AppearanceCameraClearance.Ground)
            {
                // Find the lowest clear pitch at this yaw and zoom. The last pitch is
                // usually already clear, but the player can also turn uphill or move.
                float low, high = orbit.Pitch;
                do
                {
                    if (high >= AppearanceMaxPitch) return;
                    low = high;
                    high = Mathf.Min(low + 5f, AppearanceMaxPitch);
                    if (previousPitch > low && previousPitch < high) high = previousPitch;
                } while (CheckPitch(high) != AppearanceCameraClearance.Clear);

                while (high - low > 0.05f)
                {
                    float mid = (low + high) * 0.5f;
                    if (CheckPitch(mid) == AppearanceCameraClearance.Clear) high = mid;
                    else low = mid;
                }
                // Discard downward input beyond the floor so reversing takes effect immediately.
                orbit.Pitch = high;
            }
            __1 = position;
            __2 = rotation;
            orbit.ZoomAtPlayerLimit = zoomAtPlayerLimit;
            orbit.PoseFrame = Time.frameCount;

            AppearanceCameraClearance CheckPitch(float pitch)
            {
                CalculatePathOfValheimanAppearancePose(focus, height, fov, aspect, area, orbit.Yaw, pitch, orbit.Zoom,
                    out Vector3 candidate, out Quaternion orientation);
                var result = ConstrainAppearanceCameraPosition(focus, bodyCenter, root, radius, mask, ref candidate, out float zoomScale);
                if (result == AppearanceCameraClearance.Clear)
                {
                    position = candidate;
                    rotation = orientation;
                    zoomAtPlayerLimit = orbit.Zoom * zoomScale;
                }
                return result;
            }
        }
        catch (Exception error)
        {
            // Only this optional presentation feature fails; preserve the native
            // out parameters and keep appearance selection/application usable.
            _povAppearanceCameraFailedView = view;
            ResetPathOfValheimanAppearanceCamera();
            Log.LogWarning("PoV appearance camera unavailable for this GUI: " + error.GetBaseException().Message);
        }
    }

    private static AppearanceCameraClearance ConstrainAppearanceCameraPosition(Vector3 focus, Vector3 bodyCenter, Vector3 root,
        float radius, int mask, ref Vector3 position, out float zoomScale)
    {
        Vector3 fromRoot = position - root;
        const float minRootDistanceSq = AppearanceMinRootDistance * AppearanceMinRootDistance;
        zoomScale = 1f;
        if (fromRoot.sqrMagnitude < minRootDistanceSq)
        {
            // Extend the framing ray to the sphere around the player's actual feet.
            Vector3 offset = position - focus;
            float requestedDistance = offset.magnitude;
            if (requestedDistance < 0.0001f) return AppearanceCameraClearance.Blocked;
            Vector3 direction = offset / requestedDistance;
            float projection = Vector3.Dot(fromRoot, direction);
            float extension = Mathf.Sqrt(projection * projection + (minRootDistanceSq - fromRoot.sqrMagnitude)) - projection;
            position += direction * extension;
            zoomScale += extension / requestedDistance;
        }
        // A moving player can be ahead of the focus. Check the actual body's line of sight.
        Vector3 sight = position - bodyCenter;
        float distance = sight.magnitude;
        if (distance < 0.0001f) return AppearanceCameraClearance.Blocked;
        Vector3 sightDirection = sight / distance;
        if (Physics.SphereCast(bodyCenter, radius, sightDirection, out RaycastHit hit, distance, mask, QueryTriggerInteraction.Ignore))
        {
            if (hit.normal.y >= 0.5f) return AppearanceCameraClearance.Ground;
            float clearance = Mathf.Max(0f, hit.distance - 0.05f);
            position = bodyCenter + sightDirection * clearance;
            if (clearance < 0.5f || (position - root).sqrMagnitude < minRootDistanceSq) return AppearanceCameraClearance.Blocked;
        }
        return AppearanceCameraClearance.Clear;
    }

    private static void OrientAppearanceMovement(Player __instance, ref Vector3 movedir, bool autoRun,
        Vector3 ___m_lookDir, bool __runOriginal)
    {
        if (_povAppearanceCamera is not { } orbit || !__runOriginal || orbit.MovementUnavailable ||
            orbit.PoseFrame < 0 || (movedir.x == 0f && movedir.z == 0f) || autoRun ||
            !ReferenceEquals(orbit.View, _povCharacterView) || !ReferenceEquals(__instance, orbit.View.Player)) return;
        try
        {
            // FixedUpdate normally consumes the pose rendered in the preceding LateUpdate.
            int frame = Time.frameCount;
            if ((orbit.PoseFrame != frame && orbit.PoseFrame != frame - 1) ||
                !CanUsePathOfValheimanAppearanceCamera(orbit.View, orbit.Camera) ||
                __instance.m_autoRun || __instance.GetDoodadController() != null || ZInput.IsGamepadActive() ||
                IsAppearanceInputBlocked(orbit.View)) return;
            movedir = RemapAppearanceMovement(movedir, ___m_lookDir, orbit.Camera.transform.forward);
        }
        catch (Exception error)
        {
            orbit.MovementUnavailable = true;
            Log.LogWarning("Appearance movement unavailable for this view: " + error.GetBaseException().Message);
        }
    }

    private static Vector3 RemapAppearanceMovement(Vector3 input, Vector3 playerForward, Vector3 cameraForward)
    {
        playerForward.y = cameraForward.y = 0f;
        if (playerForward.sqrMagnitude < 0.000001f || cameraForward.sqrMagnitude < 0.000001f) return input;
        playerForward.Normalize();
        cameraForward.Normalize();
        Vector3 playerRight = Vector3.Cross(Vector3.up, playerForward);
        Vector3 world = input.z * cameraForward + input.x * Vector3.Cross(Vector3.up, cameraForward);
        return new Vector3(Vector3.Dot(world, playerRight), input.y, Vector3.Dot(world, playerForward));
    }

    private static bool IsAppearanceInputBlocked(PovCharacterView view)
    {
        InventoryGui gui = view.Gui;
        return ShouldBlockGlobalHotkeys(view.Player) || UnifiedPopup.IsVisible() || Hud.InRadial() ||
            gui.m_splitDialog != null && gui.m_splitDialog.gameObject.activeInHierarchy ||
            gui.m_variantDialog != null && gui.m_variantDialog.gameObject.activeInHierarchy ||
            gui.IsSkillsPanelOpen || gui.IsTextPanelOpen || gui.IsTrophisPanelOpen || gui.IsAchievementsPanelOpen ||
            _inventoryTrashConfirmDialog != null && _inventoryTrashConfirmDialog.activeInHierarchy;
    }

    private static Rect GetPathOfValheimanAppearanceArea(PovAppearanceCamera orbit)
    {
        float left = Screen.width * 0.04f, right = Screen.width * 0.96f;
        Include(orbit.View.Gui.m_player);
        InventoryGrid grid = orbit.View.Gui.m_playerGrid;
        if (grid != null)
        {
            int id = grid.GetInstanceID();
            if (InventoryPanels.CustomSlotPanels.TryGetValue(id, out RectTransform equipment)) Include(equipment);
            if (InventoryPanels.QuickSlotPanels.TryGetValue(id, out RectTransform quick)) Include(quick);
        }
        Include(orbit.View.Background);
        // Custom panel placement can cover the center entirely. Keep a stable
        // screen-center view rather than unbounded zoom/offset in that case.
        if (right - left < Screen.width * 0.18f)
        { left = Screen.width * 0.35f; right = Screen.width * 0.65f; }
        return Rect.MinMaxRect(left / Screen.width, 0.08f, right / Screen.width, 0.88f);

        void Include(RectTransform panel)
        {
            if (panel == null || !panel.gameObject.activeInHierarchy) return;
            Canvas canvas = panel.GetComponentInParent<Canvas>();
            Camera? uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            panel.GetWorldCorners(orbit.Corners);
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                float x = RectTransformUtility.WorldToScreenPoint(uiCamera, orbit.Corners[i]).x;
                min = Mathf.Min(min, x); max = Mathf.Max(max, x);
            }
            if ((min + max) * 0.5f < Screen.width * 0.5f) left = Mathf.Max(left, max + 12f);
            else right = Mathf.Min(right, min - 12f);
        }
    }

    private static void UpdatePathOfValheimanAppearanceCameraInput(PovAppearanceCamera orbit, Rect area)
    {
        if (orbit.InputFrame == Time.frameCount) return;
        bool wasClear = orbit.InputFrame == Time.frameCount - 1 && !orbit.HadItemDrag;
        // InventoryGui can drop/transfer an item during Update, before this
        // LateUpdate hook. Require a preceding clear frame as well as a new press.
        orbit.HadItemDrag = PovCharacterDragItem(orbit.View.Gui) != null || PovCharacterDragGo(orbit.View.Gui) != null;
        if (orbit.HadItemDrag) orbit.LastItemDragFrame = Time.frameCount;
        orbit.InputFrame = Time.frameCount;
        bool held = ZInput.GetKey(KeyCode.Mouse0);
        bool actionView = IsAppearanceActionView(orbit.View);
        if (!held || actionView) orbit.Dragging = false;
        bool down = ZInput.GetKeyDown(KeyCode.Mouse0);
        bool rotating = !actionView && held && (down || orbit.Dragging);
        // Read legacy wheel units consistently with the other inventory controls.
        // Do not turn a panel/item drag into camera input or reuse a UI-owned tick.
        float wheel = Input.mouseScrollDelta.y;
        bool zooming = wasClear && (!held || orbit.Dragging) && Mathf.Abs(wheel) >= 0.01f &&
            !IsMouseUiScrollConsumedForCurrentFrame() && !IsItemRuleScrollBlocked();
        if (!rotating && !zooming) return;
        Vector2 mouse = Input.mousePosition;
        bool blocked = orbit.HadItemDrag || down && !wasClear || IsAppearanceInputBlocked(orbit.View) ||
            ZInput.IsExclusiveGamepadActive();
        if (blocked || !IsAppearanceWorldPointer(orbit, area, mouse))
        { orbit.Dragging = false; return; }
        if (zooming)
        {
            // Keep fractional wheel input smooth and bound both the zoom and a
            // single high-resolution wheel burst. No native zoom/FOV is written.
            // Reverse immediately at the visible limit; retain the requested close-up
            // while orbiting to an angle where more zoom is possible.
            float from = wheel < 0f && orbit.PoseFrame >= 0 ? Mathf.Max(orbit.Zoom, orbit.ZoomAtPlayerLimit) : orbit.Zoom;
            orbit.Zoom = Mathf.Clamp(from * Mathf.Pow(0.9f, Mathf.Clamp(wheel, -10f, 10f)), 0.5f, 2f);
            ConsumeMouseUiScrollForCurrentFrame();
        }
        if (!rotating) return;
        if (down) { orbit.Dragging = true; return; } // Discard pre-click mouse motion.
        Vector2 delta = ZInput.GetMouseDelta() * (PlayerController.m_mouseSens * 2f);
        if (PlayerController.m_invertMouse) delta.y = -delta.y;
        orbit.Yaw = Mathf.Repeat(orbit.Yaw + delta.x, 360f);
        orbit.Pitch = Mathf.Clamp(orbit.Pitch - delta.y, -20f, AppearanceMaxPitch);
    }

    private static bool CanStartAppearanceActionPress(PovCharacterView view, bool requireWorldPointer)
    {
        if (_povAppearanceCamera is not { } orbit || orbit.View != view || orbit.HadItemDrag ||
            orbit.LastItemDragFrame >= Time.frameCount - 1 ||
            orbit.PoseFrame < 0 || Time.frameCount - orbit.PoseFrame > 1) return false;
        return !requireWorldPointer || IsAppearanceWorldPointer(orbit, GetPathOfValheimanAppearanceArea(orbit), Input.mousePosition);
    }

    internal static void RecordAppearanceItemDrag(InventoryGui gui, bool pickingUp)
    {
        // A drop can clear the native drag before either input handler polls this frame.
        if (_povAppearanceCamera is { } orbit && orbit.View.Gui == gui && (pickingUp || PovCharacterDragItem(gui) != null))
            orbit.LastItemDragFrame = Time.frameCount;
    }

    private static bool IsAppearanceWorldPointer(PovAppearanceCamera orbit, Rect area, Vector2 mouse) =>
        area.Contains(new Vector2(mouse.x / Screen.width, mouse.y / Screen.height)) &&
        !IsPathOfValheimanAppearancePointerOverUi(orbit, mouse);

    private static bool IsPathOfValheimanAppearancePointerOverUi(PovAppearanceCamera orbit, Vector2 mouse)
    {
        EventSystem events = EventSystem.current;
        if (events == null) return true;
        if (orbit.Events != events)
        {
            orbit.Events = events;
            orbit.Pointer = new PointerEventData(events);
        }
        orbit.Pointer!.Reset();
        orbit.Pointer.position = mouse;
        orbit.Hits.Clear();
        events.RaycastAll(orbit.Pointer, orbit.Hits);
        bool hit = false;
        GameObject? outsideDrop = orbit.View.Gui.m_dropButton != null ? orbit.View.Gui.m_dropButton.gameObject : null;
        Hud hud = Hud.instance;
        GameObject? hoverName = hud != null && hud.m_hoverName != null ? hud.m_hoverName.gameObject : null;
        foreach (RaycastResult result in orbit.Hits)
        {
            // Native outside-inventory drop surface also covers empty world space.
            // No item is held here; leave its drop handler intact. The native
            // display-only HoverName also retains a raycast rect when its text is
            // empty. Ignore just these objects in our orbit check, not their
            // children or other overlapping UI, without changing UI raycasting.
            if (result.gameObject != null && result.gameObject != outsideDrop && result.gameObject != hoverName)
            { hit = true; break; }
        }
        orbit.Hits.Clear();
        return hit;
    }

    private static void CalculatePathOfValheimanAppearancePose(Vector3 center, float height, float fov, float aspect,
        Rect area, float yaw, float pitch, float zoom, out Vector3 position, out Quaternion rotation)
    {
        height = Mathf.Max(1f, height);
        float vertical = Mathf.Tan(Mathf.Clamp(fov, 15f, 120f) * Mathf.Deg2Rad * 0.5f);
        float horizontal = vertical * Mathf.Max(0.5f, aspect);
        // Fit the full body with head/foot margins and room for held equipment.
        float distance = Mathf.Max((height + 0.4f) / (2f * vertical * area.height),
            1.4f / (2f * horizontal * area.width));
        // Zoom around the same screen-space center; retain body/near-plane room
        // even at the closest setting. Wall avoidance remains in the caller.
        distance = Mathf.Max(1f, Mathf.Max(2f, distance) * Mathf.Clamp(zoom, 0.5f, 2f));
        rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector2 screenCenter = area.center;
        Vector3 shift = new Vector3((screenCenter.x - 0.5f) * 2f * distance * horizontal,
            (screenCenter.y - 0.5f) * 2f * distance * vertical, distance);
        position = center - rotation * shift;
    }
}
