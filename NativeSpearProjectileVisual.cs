using System.Collections.Generic;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed class SpearProjectileVisual
    {
        private readonly MeshRenderer[] _body;
        private readonly GameObject _look;
        private bool _restored;

        internal SpearProjectileVisual(MeshRenderer[] body, GameObject look)
        {
            _body = body;
            _look = look;
        }

        internal void Restore()
        {
            if (_restored) return;
            _restored = true;
            if (_look != null)
            {
                _look.SetActive(false);
                Object.Destroy(_look);
            }
            foreach (var renderer in _body)
                if (renderer != null) renderer.forceRenderingOff = false;
        }
    }

    private static bool TryShowSpearProjectileLook(Projectile projectile, GameObject lookPrefab, out SpearProjectileVisual? visual)
    {
        visual = null;
        var attach = lookPrefab.transform.Find("attach");
        var skin = lookPrefab.transform.Find("attach_skin");
        if (attach == null || (skin != null && skin.GetSiblingIndex() < attach.GetSiblingIndex()) ||
            attach.GetComponentInChildren<LODGroup>(true) != null ||
            attach.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) return false;

        // The elemental Splitner has an additional mesh under the shaft. Every native
        // flight mesh shares that one body's lifetime; the particle trail is separate.
        var bodies = projectile.GetComponentsInChildren<MeshRenderer>();
        if (bodies.Length == 0 || projectile.GetComponentInChildren<LODGroup>() != null ||
            projectile.GetComponentInChildren<SkinnedMeshRenderer>() != null) return false;
        MeshRenderer body = bodies[0];
        Transform flight = projectile.transform;
        var flightSpace = flight.worldToLocalMatrix;
        Bounds original = default;
        foreach (var part in bodies)
        {
            var nativeMesh = part.GetComponent<MeshFilter>()?.sharedMesh;
            if (nativeMesh == null || !part.enabled || part.forceRenderingOff || !part.transform.IsChildOf(body.transform)) return false;
            var bounds = SpearFlightBounds(nativeMesh.bounds, flightSpace * part.localToWorldMatrix);
            if (part == body) original = bounds;
            else original.Encapsulate(bounds);
        }
        var model = new GameObject("InventorySlots.SpearAppearance");
        var applied = new SpearProjectileVisual(bodies, model);
        bool installed = false;
        try
        {
            model.SetActive(false);
            model.layer = body.gameObject.layer;
            model.transform.SetParent(flight, false);
            // In the hand attachment frame the tip points down -Z. Projectiles fly along +Z.
            model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var equipOffset = lookPrefab.transform.Find("equipoffset");
            if (equipOffset != null) model.transform.localRotation *= equipOffset.localRotation;
            model.transform.localScale = attach.localScale;
            var copied = new Dictionary<Transform, Transform> { [attach] = model.transform };
            Bounds? appearance = null;
            foreach (var part in attach.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!part.enabled || part.forceRenderingOff || !IsActiveSpearPart(part.transform, attach)) continue;
                var mesh = part.GetComponent<MeshFilter>()?.sharedMesh;
                var materials = part.sharedMaterials;
                if (mesh == null || materials.Length == 0) return false;
                var target = CopySpearTransform(part.transform, copied, model.layer);
                target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = target.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = part.shadowCastingMode;
                renderer.receiveShadows = part.receiveShadows;
                Bounds bounds = SpearFlightBounds(mesh.bounds, flightSpace * target.localToWorldMatrix);
                if (appearance is { } combined)
                {
                    combined.Encapsulate(bounds);
                    appearance = combined;
                }
                else appearance = bounds;
            }

            if (appearance == null || !TryAlignSpearTip(original, appearance.Value, out var offset)) return false;
            model.transform.localPosition = offset;
            // Follow the native body's hit/rotation lifecycle; leave the flight root, effects,
            // colliders and all scripts on both prefabs alone.
            model.transform.SetParent(body.transform, true);
            model.SetActive(true);
            foreach (var part in bodies) part.forceRenderingOff = true;
            visual = applied;
            installed = true;
            return true;
        }
        finally
        {
            if (!installed) applied.Restore();
        }
    }

    private static Transform CopySpearTransform(Transform source, Dictionary<Transform, Transform> copied, int layer)
    {
        if (copied.TryGetValue(source, out var target)) return target;
        var parent = CopySpearTransform(source.parent, copied, layer);
        var part = new GameObject(source.name) { layer = layer };
        target = part.transform;
        target.SetParent(parent, false);
        target.localPosition = source.localPosition;
        target.localRotation = source.localRotation;
        target.localScale = source.localScale;
        copied.Add(source, target);
        return target;
    }

    private static bool IsActiveSpearPart(Transform part, Transform attach)
    {
        // VisEquipment activates the cloned attach root, even when the template is inactive.
        for (; part != attach; part = part.parent)
            if (!part.gameObject.activeSelf) return false;
        return true;
    }

    private static Bounds SpearFlightBounds(Bounds local, Matrix4x4 matrix)
    {
        var x = matrix.MultiplyVector(new Vector3(local.extents.x, 0f, 0f));
        var y = matrix.MultiplyVector(new Vector3(0f, local.extents.y, 0f));
        var z = matrix.MultiplyVector(new Vector3(0f, 0f, local.extents.z));
        return new Bounds(matrix.MultiplyPoint3x4(local.center), 2f * new Vector3(
            Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
            Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
            Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)));
    }

    private static bool TryAlignSpearTip(Bounds original, Bounds appearance, out Vector3 offset)
    {
        offset = original.center - appearance.center;
        offset.z = original.max.z - appearance.max.z;
        // Only accept a longitudinal mesh in each frame. Ambiguous mod presentations
        // keep their authored model and particles.
        return original.size.z > 2f * Mathf.Max(original.size.x, original.size.y) &&
               appearance.size.z > 2f * Mathf.Max(appearance.size.x, appearance.size.y);
    }
}
