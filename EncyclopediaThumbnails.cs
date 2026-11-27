using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Entry = InventorySlots.InventorySlotsPlugin.EncyclopediaItem;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static Sprite? GetEncyclopediaNativeIcon(EncyclopediaItem? item)
    {
        Sprite? native = item?.Data != null ? GetAppearanceItemIcon(item.Data) : item?.NativeIcon;
        if (item != null && (native == null || item.Kind is EncyclopediaKind.Piece or EncyclopediaKind.World))
        {
            var piece = item.Prefab.GetComponent<Piece>();
            if (piece != null) native = piece.m_icon;
        }
        return native;
    }

    private static void BindEncyclopediaIcon(Image image, EncyclopediaItem? item)
    {
        var native = GetEncyclopediaNativeIcon(item);
        var thumbnails = image.GetComponentInParent<EncyclopediaThumbnails>(true);
        if (thumbnails != null) thumbnails.Bind(image, item, native);
        else { image.sprite = native; image.enabled = native != null; }
    }
}

// The page owns its in-memory snapshots. Borrowed sprites stay with their provider.
internal sealed class EncyclopediaThumbnails : MonoBehaviour
{
    private const int PreviewLayer = 31, CacheLimit = 192;
    private readonly Dictionary<Image, Entry> _bindings = new();
    private readonly HashSet<Image> _pending = new();
    private readonly List<Image> _done = new();
    private readonly Dictionary<GameObject, Sprite> _cache = new();
    private readonly Dictionary<GameObject, (int Attempts, float RetryAt)> _failures = new();
    private readonly List<GameObject> _age = new();
    private IconSnapshot? _refit;
    private readonly IconProvider _provider = new();
    private const int MaxCapturesPerFrame = 8;
    private const float FrameBudget = .004f;

    internal void Bind(Image image, Entry? item, Sprite? native)
    {
        var provided = item != null ? _provider.Resolve(item, native) : null;
        if (provided != null || item == null)
        {
            if (provided != null && image.sprite == provided && image.enabled && !_bindings.ContainsKey(image)) return;
            _pending.Remove(image);
            _bindings.Remove(image);
            Show(image, provided);
        }
        else
        {
            bool sameItem = _bindings.TryGetValue(image, out var previous) && ReferenceEquals(previous, item);
            if (!sameItem) _bindings[image] = item;
            _pending.Remove(image);
            if (_cache.TryGetValue(item.Prefab, out var sprite))
            {
                if (sameItem && image.sprite == sprite && image.enabled) return;
                _age.Remove(item.Prefab);
                _age.Add(item.Prefab);
            }
            else
            {
                sprite = item.IsSharedPieceIcon(native) ? native : null;
                if (!Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                    (!_failures.TryGetValue(item.Prefab, out var failure) || failure.Attempts < 2 || Time.unscaledTime >= failure.RetryAt))
                    _pending.Add(image);
            }
            Show(image, sprite);
        }
    }

    private static void Show(Image image, Sprite? sprite)
    {
        if (image.sprite != sprite) image.sprite = sprite;
        if (image.enabled != (sprite != null)) image.enabled = sprite != null;
    }

    internal sealed class IconProvider
    {
        private Sprite? _hammer;

        internal Sprite? Resolve(Entry item, Sprite? native)
        {
            if (native != null && !item.IsSharedPieceIcon(native) && !IsPlaceholder(native, item)) return native;
            // VNEI can return the very same Piece sprite that this thumbnail is meant to distinguish.
            var icon = ExistingVneiIcon(item);
            return item.IsSharedPieceIcon(icon) || IsPlaceholder(icon, item) ? null : icon;
        }

        private bool IsPlaceholder(Sprite? sprite, Entry item)
        {
            if (sprite == null) return false;
            if (sprite.name == "mapicon_hildir1" && item.Prefab.GetComponent<Piece>() != null) return true;
            if (item.Kind != InventorySlotsPlugin.EncyclopediaKind.Piece &&
                (item.Kind != InventorySlotsPlugin.EncyclopediaKind.World || item.Prefab.GetComponent<Piece>() == null)) return false;
            if (_hammer == null && ObjectDB.instance?.GetItemPrefab("Hammer")?.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_icons is { Length: > 0 } icons)
                _hammer = icons[0];
            return sprite == _hammer;
        }

        private bool _checkedVnei;
        private Func<Entry, Sprite?>? _vneiIcon;

        // When both browsers are enabled VNEI may already have rendered the entire current page.
        // These sprites belong to VNEI and must never enter our owned texture cache.
        private Sprite? ExistingVneiIcon(Entry item)
        {
            try
            {
                if (!_checkedVnei)
                {
                    _checkedVnei = true;
                    if (!Chainloader.PluginInfos.TryGetValue("com.maxsch.valheim.vnei", out var plugin) || plugin.Instance == null) return null;
                    var pluginType = plugin.Instance.GetType();
                    var getItem = pluginType.Assembly.GetType("VNEI.Logic.Indexing")?
                        .GetMethod("GetItem", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                    var prefab = getItem?.ReturnType.GetField("prefab");
                    var getIcon = getItem?.ReturnType.GetMethod("GetIcon", Type.EmptyTypes);
                    var placeholder = pluginType.GetField("noIconSprite");
                    if (prefab?.FieldType != typeof(GameObject) || getIcon?.ReturnType != typeof(Sprite) ||
                        placeholder?.FieldType != typeof(Sprite)) return null;
                    _vneiIcon = entry =>
                    {
                        var record = getItem!.Invoke(null, new object[] { entry.Id });
                        if (record == null || (GameObject?)prefab.GetValue(record) != entry.Prefab) return null;
                        var sprite = (Sprite?)getIcon.Invoke(record, null);
                        return sprite == (Sprite?)placeholder.GetValue(plugin.Instance) ? null : sprite;
                    };
                }
                return _vneiIcon?.Invoke(item);
            }
            catch (Exception error)
            {
                InventorySlotsPlugin.Log.LogDebug("Item Browser VNEI icon lookup: " + error.GetBaseException().Message);
                _vneiIcon = null;
                return null;
            }
        }
    }

    private void LateUpdate()
    {
        if (_pending.Count == 0) { CancelRefit(); return; }
        int captures = 0;
        float deadline = Time.realtimeSinceStartup + FrameBudget;
        if (_refit != null)
        {
            var prefab = _refit.Prefab;
            var sprite = Advance(_refit);
            if (prefab != null)
            {
                if (sprite != null) Remember(prefab, sprite);
                else RecordFailure(prefab);
            }
            captures++;
        }
        foreach (var image in _pending)
        {
            if (image == null) { _done.Add(image!); continue; }
            var item = _bindings[image];
            if (item.Prefab == null) { _done.Add(image); continue; }
            if (!image.gameObject.activeInHierarchy) continue;
            if (!_cache.TryGetValue(item.Prefab, out var sprite))
            {
                _failures.TryGetValue(item.Prefab, out var failure);
                if (Time.unscaledTime < failure.RetryAt)
                {
                    if (failure.Attempts >= 2) _done.Add(image);
                    continue;
                }
                if (captures >= MaxCapturesPerFrame || captures > 0 && Time.realtimeSinceStartup >= deadline) continue;
                captures++;
                // A build table or VNEI can finish indexing after this cell was bound.
                var native = item.Prefab.GetComponent<Piece>()?.m_icon;
                var provided = _provider.Resolve(item, native);
                if (provided != null)
                {
                    Show(image, provided);
                    _bindings.Remove(image);
                    _failures.Remove(item.Prefab);
                    _done.Add(image);
                    continue;
                }
                if (!InventorySlotsPlugin.CanResolveBrowserSnapshotOwner(item)) continue;
                string? path = SnapshotPath(item);
                try
                {
                    if (path != null) sprite = PrefabIconPng.Read(path);
                    if (sprite == null && PrepareCapture(item, path) is { } job)
                    {
                        sprite = Advance(job);
                        if (_refit != null)
                        {
                            if (captures >= MaxCapturesPerFrame || Time.realtimeSinceStartup >= deadline) break;
                            captures++;
                            sprite = Advance(job);
                        }
                    }
                }
                catch (Exception error) { InventorySlotsPlugin.Log.LogDebug($"Item Browser icon {item.Id}: {error.GetBaseException().Message}"); }
                if (sprite == null)
                {
                    Show(image, item.IsSharedPieceIcon(native) ? native : null);
                    if (RecordFailure(item.Prefab) >= 2) _done.Add(image);
                    continue;
                }
                Remember(item.Prefab, sprite);
            }
            Show(image, sprite);
            _done.Add(image);
        }
        foreach (var image in _done)
        {
            _pending.Remove(image);
            if (image == null) _bindings.Remove(image!);
        }
        _done.Clear();
        while (_cache.Count > CacheLimit && EvictUnusedIcon()) { }
    }

    private Sprite? Advance(IconSnapshot job)
    {
        _refit = null;
        try
        {
            if (job.Prefab == null) return null;
            if (!job.Step(out var sprite)) _refit = job;
            return sprite;
        }
        catch (Exception error)
        {
            InventorySlotsPlugin.Log.LogDebug("Item Browser icon capture: " + error.GetBaseException().Message);
            return null;
        }
        finally { if (_refit == null) job.Dispose(); }
    }

    private void Remember(GameObject prefab, Sprite sprite)
    {
        _failures.Remove(prefab);
        _cache.Add(prefab, sprite);
        _age.Add(prefab);
    }

    private int RecordFailure(GameObject prefab)
    {
        _failures.TryGetValue(prefab, out var failure);
        int attempts = failure.Attempts + 1;
        _failures[prefab] = (attempts, Time.unscaledTime + (attempts == 1 ? 1f : 30f));
        return attempts;
    }

    private void CancelRefit()
    {
        _refit?.Dispose();
        _refit = null;
    }

    private void OnDisable() => CancelRefit();

    private bool EvictUnusedIcon()
    {
        for (int i = 0; i < _age.Count; i++)
        {
            var key = _age[i];
            bool visible = false;
            foreach (var pair in _bindings)
                if (pair.Value.Prefab == key && pair.Key != null && pair.Key.gameObject.activeInHierarchy) { visible = true; break; }
            if (visible) continue;
            foreach (var pair in _bindings)
                if (pair.Key != null && pair.Value.Prefab == key)
                {
                    var prefab = pair.Value.Prefab;
                    var fallback = pair.Value.SharedPieceIcon != null && prefab != null ? prefab.GetComponent<Piece>()?.m_icon : null;
                    Show(pair.Key, fallback);
                    _pending.Add(pair.Key);
                }
            Free(_cache[key]);
            _cache.Remove(key);
            _age.RemoveAt(i);
            return true;
        }
        return false;
    }

    private static string? SnapshotPath(Entry item)
    {
        try
        {
            var owner = InventorySlotsPlugin.GetBrowserPrefabOwner(item);
            string path = PrefabIconPng.PathFor(owner, item.Id, item.Kind.ToString());
            // Both categories use the same framing. A changed build menu can move the same prefab between them.
            if (item.Kind is InventorySlotsPlugin.EncyclopediaKind.World or InventorySlotsPlugin.EncyclopediaKind.Piece &&
                !System.IO.File.Exists(path))
            {
                var other = item.Kind == InventorySlotsPlugin.EncyclopediaKind.World
                    ? InventorySlotsPlugin.EncyclopediaKind.Piece : InventorySlotsPlugin.EncyclopediaKind.World;
                string cached = PrefabIconPng.PathFor(owner, item.Id, other.ToString());
                if (System.IO.File.Exists(cached)) return cached;
            }
            return path;
        }
        catch (Exception error)
        {
            InventorySlotsPlugin.Log.LogDebug("Item Browser icon source: " + error.Message);
            return null;
        }
    }

    private static void Free(Sprite? sprite)
    {
        if (sprite == null) return;
        Object.Destroy(sprite.texture);
        Object.Destroy(sprite);
    }

    internal static byte[]? ExportSnapshot(Entry item)
    {
        string? path = SnapshotPath(item);
        if (path != null)
        {
            var cached = PrefabIconPng.Read(path, out var png);
            if (cached != null) { Free(cached); return png; }
        }
        using var job = PrepareCapture(item, path);
        if (job == null) return null;
        if (!job.StepForExport(out var captured)) job.StepForExport(out captured);
        return captured;
    }

    private void OnDestroy()
    {
        CancelRefit();
        foreach (var sprite in _cache.Values) Free(sprite);
    }

    private static IconSnapshot? PrepareCapture(Entry item, string? path)
    {
        var prefab = item.Prefab;
        bool building = item.Kind is InventorySlotsPlugin.EncyclopediaKind.Piece or InventorySlotsPlugin.EncyclopediaKind.World;
        var stage = new GameObject("InventorySlots browser thumbnail") { hideFlags = HideFlags.HideAndDontSave };
        var ignored = new HashSet<Renderer>();
        var selectedLods = new HashSet<Renderer>();
        IconSnapshot? job = null;
        try
        {
            // Vegetation shaders use world height to apply snow. Keep the preview at the origin.
            if (building) stage.transform.rotation = Quaternion.Euler(23f, 51f, 25.8f);
            foreach (var group in prefab.GetComponentsInChildren<LODGroup>(true))
            {
                bool found = false;
                foreach (var lod in group.GetLODs())
                {
                    ignored.UnionWith(lod.renderers);
                    if (found) continue;
                    foreach (var renderer in lod.renderers)
                        if (CanDraw(renderer, prefab.transform))
                        {
                            selectedLods.Add(renderer);
                            found = true;
                        }
                }
            }
            ignored.ExceptWith(selectedLods);
            // Copy visual geometry only. The game prefab (and its scripts, effects and network view) never runs.
            CopyMeshes(prefab.transform, stage.transform, ignored);
            var renderers = stage.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return null;
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            float radius = bounds.extents.magnitude;
            if (!(radius > 0f) || float.IsInfinity(radius)) return null;
            var cameraNode = new GameObject("Camera");
            cameraNode.transform.SetParent(stage.transform, false);
            var cam = cameraNode.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.clear;
            cam.cullingMask = 1 << PreviewLayer;
            // Valheim materials can render transparent in an orthographic camera.
            cam.aspect = 1f;
            GameObject lightNode = cameraNode;
            if (building)
            {
                // Frame the rotated silhouette with the same margin as the HarnessPrefabs Hammer icon.
                cam.fieldOfView = .5f;
                var extents = bounds.extents;
                float distance = Mathf.Max(extents.x, extents.y) * 1.1f /
                    Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad) + extents.z + 1f;
                cam.nearClipPlane = .01f;
                cam.farClipPlane = distance + extents.z + 1f;
                cam.transform.SetPositionAndRotation(bounds.center + Vector3.forward * distance, Quaternion.Euler(0f, 180f, 0f));
                lightNode = new GameObject("Light");
                lightNode.transform.SetParent(stage.transform, false);
                lightNode.transform.rotation = Quaternion.Euler(5f, 180f, 5f);
            }
            else
            {
                cam.fieldOfView = 5f;
                float distance = Mathf.Max(.1f, radius * 1.06f / Mathf.Sin(cam.fieldOfView * .5f * Mathf.Deg2Rad));
                cam.nearClipPlane = Mathf.Max(.01f, distance - radius * 1.5f);
                cam.farClipPlane = distance + radius * 1.5f + 1f;
                cam.transform.position = bounds.center + new Vector3(1f, .65f, 1.5f).normalized * distance;
                cam.transform.LookAt(bounds.center);
            }
            var light = lightNode.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = cam.cullingMask;
            light.shadows = LightShadows.None;
            light.intensity = building ? 1f : 1.4f;
            return job = new IconSnapshot(prefab, stage, cam, path);
        }
        finally
        {
            if (job == null) { stage.SetActive(false); Object.Destroy(stage); }
        }
    }

    private static bool CanDraw(Renderer renderer, Transform root)
    {
        if (renderer == null || !renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly) return false;
        var ancestor = renderer.transform;
        while (ancestor != null && ancestor != root && ancestor.gameObject.activeSelf) ancestor = ancestor.parent;
        if (ancestor != root) return false;
        return renderer is SkinnedMeshRenderer skin ? skin.sharedMesh != null && skin.sharedMesh.vertexCount > 0 :
            renderer is MeshRenderer && renderer.GetComponent<MeshFilter>()?.sharedMesh is { vertexCount: > 0 };
    }

    private static void CopyMeshes(Transform root, Transform stage, HashSet<Renderer> ignored)
    {
        var transforms = new Dictionary<Transform, Transform>();
        var block = new MaterialPropertyBlock();
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (ignored.Contains(renderer) || !CanDraw(renderer, root)) continue;
            var node = VisualTransform(renderer.transform);
            Renderer copy;
            if (renderer is SkinnedMeshRenderer skin)
            {
                var skinned = node.gameObject.AddComponent<SkinnedMeshRenderer>();
                skinned.sharedMesh = skin.sharedMesh;
                var bones = skin.bones;
                for (int i = 0; i < bones.Length; i++)
                    bones[i] = CopyBone(bones[i]);
                skinned.bones = bones;
                skinned.rootBone = CopyBone(skin.rootBone);
                skinned.localBounds = skin.localBounds;
                skinned.updateWhenOffscreen = true;
                for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                    skinned.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                copy = skinned;
            }
            else
            {
                node.gameObject.AddComponent<MeshFilter>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                copy = node.gameObject.AddComponent<MeshRenderer>();
            }
            copy.sharedMaterials = renderer.sharedMaterials;
            renderer.GetPropertyBlock(block);
            copy.SetPropertyBlock(block);
            copy.shadowCastingMode = ShadowCastingMode.Off;
            copy.receiveShadows = false;
        }
        Transform? CopyBone(Transform bone) =>
            bone != null && (bone == root || bone.IsChildOf(root)) ? VisualTransform(bone) : null;

        // Copy only transforms used by visible meshes and their skeletons.
        Transform VisualTransform(Transform source)
        {
            if (transforms.TryGetValue(source, out var existing)) return existing;
            var parent = source == root ? stage : VisualTransform(source.parent);
            var copy = new GameObject(source.name) { layer = PreviewLayer }.transform;
            copy.SetParent(parent, false);
            copy.localScale = source.localScale;
            if (source != root) { copy.localPosition = source.localPosition; copy.localRotation = source.localRotation; }
            return transforms[source] = copy;
        }
    }
}
