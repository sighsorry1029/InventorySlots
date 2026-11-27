using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static void RebuildStationInputTokens(bool force = false)
    {
        ObjectDB? db = ObjectDB.instance;
        ZNetScene? scene = ZNetScene.instance;
        int itemCount = db != null ? db.m_items?.Count ?? -1 : -1;
        int recipeCount = db != null ? db.m_recipes?.Count ?? -1 : -1;
        int prefabCount = scene != null ? scene.m_prefabs?.Count ?? -1 : -1;
        int sceneId = scene != null ? scene.GetInstanceID() : 0;
        if (force) RefreshFoodItems(force: true);
        if (!force && InventoryDefinitions.StationInputTokensInitialized &&
            InventoryDefinitions.CachedStationInputObjectDbItemCount == itemCount &&
            InventoryDefinitions.CachedStationInputRecipeCount == recipeCount &&
            InventoryDefinitions.CachedStationInputPrefabCount == prefabCount &&
            InventoryDefinitions.CachedStationInputSceneId == sceneId) return;

        var inputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (scene != null && scene.m_prefabs != null)
        {
            foreach (var prefab in scene.m_prefabs)
            {
                if (prefab == null) continue;
                foreach (var station in prefab.GetComponentsInChildren<Fermenter>(includeInactive: true))
                    AddFermenterConversionTokens(station, inputs, outputs);
            }
        }

        InventoryDefinitions.StationInputTokensInitialized = true;
        InventoryDefinitions.CachedStationInputObjectDbItemCount = itemCount;
        InventoryDefinitions.CachedStationInputRecipeCount = recipeCount;
        InventoryDefinitions.CachedStationInputPrefabCount = prefabCount;
        InventoryDefinitions.CachedStationInputSceneId = sceneId;
        if (FermenterInputTokens.SetEquals(inputs) && FermenterOutputTokens.SetEquals(outputs)) return;
        FermenterInputTokens.Clear();
        FermenterInputTokens.UnionWith(inputs);
        FermenterOutputTokens.Clear();
        FermenterOutputTokens.UnionWith(outputs);
        ClearCraftingRecipeCaches();
    }

    private static void AddFermenterConversionTokens(Fermenter? station, HashSet<string> inputTokens, HashSet<string> outputTokens)
    {
        if (IsUnityNull(station))
        {
            return;
        }

        FieldInfo? conversionField = GetConversionField(station!.GetType(), "m_conversion", "conversion", "conversions", "m_conversions");
        if (conversionField == null)
        {
            return;
        }

        object? value;
        try
        {
            value = conversionField.GetValue(station);
        }
        catch
        {
            return;
        }

        if (value is not System.Collections.IEnumerable conversions || value is string)
        {
            return;
        }

        foreach (object conversion in conversions)
        {
            try
            {
                ItemDrop? input = GetStationConversionItemDrop(conversion, "m_from", "from", "m_input", "input");
                ItemDrop? output = GetStationConversionItemDrop(conversion, "m_to", "to", "m_output", "output", "m_result", "result");
                AddItemIdentityTokens(inputTokens, input);
                AddItemIdentityTokens(outputTokens, output);
            }
            catch
            {
                // Some modded station conversion objects expose unusual fields; skip those entries only.
            }
        }
    }

    private static ItemDrop? GetStationConversionItemDrop(object? conversion, params string[] fieldNames)
    {
        if (conversion == null)
        {
            return null;
        }

        FieldInfo? itemField = GetConversionField(conversion.GetType(), fieldNames);
        if (itemField == null)
        {
            return null;
        }

        return TryGetItemDrop(itemField.GetValue(conversion));
    }

    private static FieldInfo? GetConversionField(Type type, params string[] names)
    {
        foreach (string name in names)
        {
            FieldInfo? field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase);
            if (field != null)
            {
                return field;
            }
        }

        return null;
    }

    private static ItemDrop? TryGetItemDrop(object? value)
    {
        switch (value)
        {
            case ItemDrop itemDrop:
                return itemDrop;
            case GameObject gameObject:
                return gameObject.GetComponent<ItemDrop>();
            case Component component:
                return component.GetComponent<ItemDrop>();
            default:
                return null;
        }
    }

    private static void AddItemIdentityTokens(HashSet<string>? targetTokens, ItemDrop? itemDrop)
    {
        if (targetTokens == null || itemDrop == null || itemDrop.m_itemData?.m_shared == null)
        {
            return;
        }

        AddStationInputToken(targetTokens, itemDrop.name);
        AddStationInputToken(targetTokens, itemDrop.m_itemData.m_dropPrefab != null ? itemDrop.m_itemData.m_dropPrefab.name : "");
        AddExactStationInputToken(targetTokens, itemDrop.m_itemData.m_shared.m_name);
    }

    private static void AddStationInputToken(HashSet<string> targetTokens, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        string clean = CleanPrefabName(token!.Trim());
        if (!string.IsNullOrWhiteSpace(clean))
        {
            targetTokens.Add(clean);
        }

        string stripped = StripLocalizationToken(clean);
        if (!string.IsNullOrWhiteSpace(stripped))
        {
            targetTokens.Add(stripped);
        }

        string normalized = NormalizeResourceToken(clean);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            targetTokens.Add(normalized);
        }
    }

    private static void AddExactStationInputToken(HashSet<string> targetTokens, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        string clean = CleanPrefabName(token!.Trim());
        if (!string.IsNullOrWhiteSpace(clean))
        {
            targetTokens.Add(clean);
        }
    }
}
