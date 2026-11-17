using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace InventoryActions;

public sealed partial class InventoryActionsPlugin
{
    private static readonly MethodInfo FavoriteGetButtonPos = AccessTools.DeclaredMethod(typeof(InventoryGrid), "GetButtonPos", new[] { typeof(GameObject) });
    private static readonly MethodInfo FavoriteGetPositionFromIndex = AccessTools.DeclaredMethod(typeof(InventoryGrid), "GetPositionFromIndex", new[] { typeof(int) });
    private static readonly AccessTools.FieldRef<InventoryGrid, int> FavoriteGridWidth = AccessTools.FieldRefAccess<InventoryGrid, int>("m_width");

    private static int GetUnpatchedFavoriteGridWidth(InventoryGrid grid)
    {
        // GetButtonPos scans the same element list for each cell. Use its native mapping only
        // while neither mapping method is patched; check again to respect late patch/unpatch.
        return FavoriteGetButtonPos != null && FavoriteGetPositionFromIndex != null &&
               Harmony.GetPatchInfo(FavoriteGetButtonPos) == null && Harmony.GetPatchInfo(FavoriteGetPositionFromIndex) == null
            ? FavoriteGridWidth(grid) : 0;
    }

    internal static bool HandleFavoriteClick(InventoryGrid grid, UIInputHandler clickHandler)
    {
        if (!ShouldHandleFavoriteClick(grid))
        {
            return true;
        }

        Player player = Player.m_localPlayer;
        Inventory? inventory = GetPlayerInventory(player);
        if (inventory == null || grid.m_inventory != inventory)
        {
            return true;
        }

        Vector2i pos = grid.GetButtonPos(clickHandler.gameObject);
        if (pos.x < 0 || pos.y < 0 || IsOutOfBounds(inventory, pos))
        {
            return true;
        }

        if (!CanFavoriteCell(inventory, pos))
        {
            return true;
        }

        ToggleFavoriteSlot(player, pos);
        return false;
    }

    private static bool ShouldHandleFavoriteClick(InventoryGrid grid)
    {
        if (grid == null || InventoryGui.instance == null || Player.m_localPlayer == null)
        {
            return false;
        }

        Player player = Player.m_localPlayer;
        if (player.m_isLoading || player.IsTeleporting())
        {
            return false;
        }

        if (InventoryGui.instance.m_dragGo != null || grid != InventoryGui.instance.m_playerGrid)
        {
            return false;
        }

        return _favoriteModifierKey != null && IsShortcutHeldAllowingAltPair(_favoriteModifierKey.Value);
    }

    private static void ToggleFavoriteSlot(Player player, Vector2i pos)
    {
        EnsureFavoritesLoaded(player);
        bool added = Runtime.FavoriteSlots.Add(pos);
        if (!added)
        {
            Runtime.FavoriteSlots.Remove(pos);
            FavoriteSlotItems.Remove(pos);
        }

        RefreshFavoriteSlotMemory(player, out _);
        SaveFavorites(player);
        RefreshFavoriteBorders();
    }

    private static bool IsFavoriteProtected(Player player, Inventory inventory, ItemDrop.ItemData item)
    {
        return item?.m_shared != null &&
               IsPlayerInventory(player, inventory) &&
               IsFavoriteSlot(player, inventory, item.m_gridPos);
    }

    private static bool IsFavoriteSlot(Player player, Inventory inventory, Vector2i pos)
    {
        EnsureFavoritesLoaded(player);
        return CanFavoriteCell(inventory, pos) && Runtime.FavoriteSlots.Contains(pos);
    }

    private static void RefreshFavoriteBorders()
    {
        InventoryGui? gui = InventoryGui.instance;
        if (gui?.m_playerGrid == null || Player.m_localPlayer == null)
        {
            return;
        }

        UpdateFavoriteBorders(gui.m_playerGrid, Player.m_localPlayer);
    }

    private static void UpdateFavoriteBorders(InventoryGrid grid, Player player)
    {
        Inventory? inventory = GetPlayerInventory(player);
        if (grid?.m_elements == null || inventory == null || grid.m_inventory != inventory)
        {
            return;
        }

        EnsureFavoritesLoaded(player);
        Color borderColor = FavoriteBorderColor;
        int width = GetUnpatchedFavoriteGridWidth(grid);
        for (int index = 0; index < grid.m_elements.Count; ++index)
        {
            InventoryElement element = grid.m_elements[index];
            if (element == null || IsUnityNull(element))
            {
                continue;
            }

            if (!element.gameObject.activeSelf)
            {
                HideFavoriteBorder(element);
                continue;
            }

            Vector2i pos = width > 0 ? new Vector2i(index % width, index / width) : grid.GetButtonPos(element.gameObject);
            if (!CanFavoriteCell(inventory, pos) || !Runtime.FavoriteSlots.Contains(pos))
            {
                HideFavoriteBorder(element);
                continue;
            }

            InventoryGridElementMarker marker = element.gameObject.GetComponent<InventoryGridElementMarker>() ?? element.gameObject.AddComponent<InventoryGridElementMarker>();
            RectTransform? border = EnsureFavoriteBorder(element, marker);
            if (border == null)
            {
                continue;
            }

            foreach (Image image in marker.FavoriteBorderImages)
            {
                if (image != null && image.color != borderColor)
                {
                    image.color = borderColor;
                }
            }

            UpdateRestockSlotMark(border, element, player, inventory, pos);
            if (!border.gameObject.activeSelf)
            {
                border.gameObject.SetActive(true);
            }

            if (border.GetSiblingIndex() != element.gameObject.transform.childCount - 1)
            {
                border.SetAsLastSibling();
            }
        }
    }

    private static RectTransform? EnsureFavoriteBorder(InventoryElement element, InventoryGridElementMarker marker)
    {
        if (element == null || IsUnityNull(element))
        {
            return null;
        }

        GameObject root = element.gameObject;
        RectTransform? border = marker.FavoriteBorder != null && !IsUnityNull(marker.FavoriteBorder)
            ? marker.FavoriteBorder
            : null;

        if (border == null)
        {
            Transform existing = root.transform.Find(FavoriteBorderName);
            border = existing != null ? existing.GetComponent<RectTransform>() : null;
        }

        if (border == null)
        {
            GameObject go = new(FavoriteBorderName, typeof(RectTransform));
            border = (RectTransform)go.transform;
            border.SetParent(root.transform, false);
            CreateFavoriteBorderSide(border, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, FavoriteBorderThickness));
            CreateFavoriteBorderSide(border, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, FavoriteBorderThickness));
            CreateFavoriteBorderSide(border, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(FavoriteBorderThickness, 0f));
            CreateFavoriteBorderSide(border, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(FavoriteBorderThickness, 0f));
        }

        if (border.parent != root.transform)
        {
            border.SetParent(root.transform, false);
        }

        if (border.anchorMin != Vector2.zero) border.anchorMin = Vector2.zero;
        if (border.anchorMax != Vector2.one) border.anchorMax = Vector2.one;
        if (border.offsetMin != Vector2.zero) border.offsetMin = Vector2.zero;
        if (border.offsetMax != Vector2.zero) border.offsetMax = Vector2.zero;
        if (border.localScale != Vector3.one) border.localScale = Vector3.one;
        if (border.localRotation != Quaternion.identity) border.localRotation = Quaternion.identity;
        bool refreshImages = marker.FavoriteBorder != border || marker.FavoriteBorderImages.Length == 0;
        if (!refreshImages)
        {
            foreach (Image image in marker.FavoriteBorderImages)
            {
                if (image == null || !image.transform.IsChildOf(border))
                {
                    refreshImages = true;
                    break;
                }
            }
        }

        if (refreshImages)
        {
            marker.FavoriteBorderImages = GetFavoriteBorderEdges(border);
        }

        marker.FavoriteBorder = border;
        return border;
    }

    private static void CreateFavoriteBorderSide(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta)
    {
        GameObject side = new(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)side.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = Vector2.zero;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        Image image = side.GetComponent<Image>();
        image.raycastTarget = false;
    }

    private static void HideFavoriteBorder(InventoryElement element)
    {
        if (element == null || IsUnityNull(element))
        {
            return;
        }

        InventoryGridElementMarker? marker = element.gameObject.GetComponent<InventoryGridElementMarker>();
        Transform? existing = marker?.FavoriteBorder != null && !IsUnityNull(marker.FavoriteBorder)
            ? marker.FavoriteBorder
            : element.gameObject.transform.Find(FavoriteBorderName);
        if (existing != null && existing.gameObject.activeSelf)
        {
            existing.gameObject.SetActive(false);
        }
    }
}
