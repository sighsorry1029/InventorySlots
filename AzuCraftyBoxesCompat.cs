using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Requirement = Piece.Requirement;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static bool HasAzuCraftyBoxesCraftingSource() =>
        TryGetAzuCraftyBoxesApi(out AzuCraftyBoxesApi? api) && api != null && !api.ShouldPrevent();

    private static List<(Container Chest, HashSet<string> AllowedPrefabs)> GetNativeAzuMaterialSources(
        Player player, NativeTransmogCost cost, out bool leaveOne)
    {
        var sources = new List<(Container, HashSet<string>)>();
        leaveOne = false;
        if (!TryGetAzuCraftyBoxesApi(out var api) || api == null) return sources;
        try
        {
            if (AzuContainerPersistence.Save == null || !api.TryGetAppearancePullPolicy(out float range, out leaveOne) ||
                api.GetNearbyContainers(player, range) is not { } nearby) return sources;
            var seen = new HashSet<Inventory> { player.GetInventory() };
            foreach (object? wrapper in nearby)
            {
                var chest = api.GetAppearanceChest(wrapper);
                if (chest == null || !IsContainerAreaEligible(chest, requirePlayerPlaced: false) ||
                    (chest.transform.position - player.transform.position).sqrMagnitude > range * range ||
                    IsContainerInUse(chest)) continue;

                var view = GetContainerAreaView(chest);
                if (view == null || !view.IsValid() || !view.IsOwner()) continue;
                var zdo = view.GetZDO();
                if (zdo == null || HasContainerAreaLease(zdo) || ContainerAreaLoadedRevision(chest) != zdo.DataRevision ||
                    !api.AllowsAppearanceChest(chest, view) ||
                    !HasContainerPlayerAccess(player, chest, flashGuardStone: false) ||
                    !seen.Add(chest.GetInventory())) continue;

                string name = api.InvokeString(wrapper!, "GetPrefabName");
                if (string.IsNullOrEmpty(name)) continue;
                var allowed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (prefab, _) in cost.Items)
                    if (api.CanItemBePulled(name, prefab)) allowed.Add(prefab);
                if (allowed.Count > 0) sources.Add((chest, allowed));
            }
        }
        catch (Exception error)
        {
            sources.Clear();
            if (!_warnedAzuAppearanceQuery)
            {
                _warnedAzuAppearanceQuery = true;
                Log.LogWarning("Appearance chest materials are unavailable: " + error.GetBaseException().Message);
            }
        }
        return sources;
    }

    private static bool _warnedAzuAppearanceQuery;

    // Resolve the original private Container.Save only when the Azu integration is used.
    private static class AzuContainerPersistence
    {
        internal static readonly Action<Container>? Save = Bind();

        private static Action<Container>? Bind()
        {
            try
            {
                var save = AccessTools.DeclaredMethod(typeof(Container), "Save", Type.EmptyTypes);
                if (save != null && !save.IsStatic && save.ReturnType == typeof(void))
                    return AccessTools.MethodDelegate<Action<Container>>(save);
                throw new MissingMethodException(typeof(Container).FullName, "Save");
            }
            catch (Exception error)
            {
                Log.LogWarning("Appearance chest materials unavailable: " + error.GetBaseException().Message);
                return null;
            }
        }
    }

    private static void SaveNativeAzuContainer(Container chest) => AzuContainerPersistence.Save!(chest);

    private static int GetAzuCraftyBoxesAvailableCraftingRequirementAmount(Requirement requirement, string sharedName)
    {
        Player? player = Player.m_localPlayer;
        if (player == null ||
            requirement.m_resItem == null ||
            !TryGetAzuCraftyBoxesApi(out AzuCraftyBoxesApi? api) ||
            api == null ||
            api.ShouldPrevent())
        {
            return 0;
        }

        try
        {
            IEnumerable? containers = api.GetNearbyContainers(player, api.GetRange());
            if (containers == null)
            {
                return 0;
            }

            string prefabName = GetPrefabNameForAzuCraftyBoxes(requirement.m_resItem.name);
            bool leaveOne = api.GetLeaveOne();
            int total = 0;
            foreach (object? container in containers)
            {
                if (container == null)
                {
                    continue;
                }

                string containerPrefab = api.InvokeString(container, "GetPrefabName");
                if (string.IsNullOrWhiteSpace(containerPrefab) || !api.CanItemBePulled(containerPrefab, prefabName))
                {
                    continue;
                }

                int count = api.InvokeInt(container, "ItemCount", sharedName);
                if (leaveOne && count > 0)
                {
                    count--;
                }

                if (count > 0)
                {
                    total += count;
                }
            }

            return total;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static bool TryGetAzuCraftyBoxesApi(out AzuCraftyBoxesApi? api)
    {
        const string capability = "AzuCraftyBoxes";
        return TryGetCompatApi(
            AzuCraftyBoxesGuid,
            capability,
            CompatRuntime.AzuCraftyBoxes,
            AzuCraftyBoxesApi.TryCreate,
            "AzuCraftyBoxes compatibility disabled",
            out api);
    }

    private static bool TryGetAzuCraftyBoxesRequirementFlashColor(out Color color)
    {
        color = default;
        if (!TryGetAzuCraftyBoxesApi(out AzuCraftyBoxesApi? api) || api == null || api.ShouldPrevent())
        {
            return false;
        }

        return api.TryGetRequirementFlashColor(out color);
    }

    private static string GetPrefabNameForAzuCraftyBoxes(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "";
        }

        int index = name.IndexOfAny(new[] { '(', ' ' });
        return index >= 0 ? name.Substring(0, index) : name;
    }
}
