using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;
using Object = UnityEngine.Object;

#if INVENTORY_SLOTS
namespace InventorySlots;
public sealed partial class InventorySlotsPlugin
#else
namespace InventoryActions;
public sealed partial class InventoryActionsPlugin
#endif
{
    private static Dictionary<string, int>? _markLimits;
    private static ObjectDB? _markObjectDb;
    private static readonly Dictionary<(GameObject?, string), int> MarkRuleCache = new();
    private static readonly Dictionary<string, ItemData> RememberedItemPreviews = new();
    private static Material? _rememberedItemMaterial;

    private static Image[] GetFavoriteBorderEdges(RectTransform border) =>
        border.GetComponentsInChildren<Image>(true).Where(image => image.transform.parent == border).ToArray();

    private static void UpdateRestockSlotMark(RectTransform border, InventoryElement element, Player player,
        Inventory inventory, Vector2i cell)
    {
#if INVENTORY_SLOTS
        var limits = InventoryDefinitions.RestockTargetStackLimits;
#else
        var limits = Runtime.RestockTargetStackLimits;
#endif
        if (limits.Count == 0 && _markLimits == null) return;
        var mark = border.GetComponent<RestockSlotMark>();
        var db = ObjectDB.instance;
        if (!ReferenceEquals(limits, _markLimits) || !ReferenceEquals(db, _markObjectDb))
        {
            if (_markLimits == null) Localization.OnLanguageChange += MarkRuleCache.Clear;
            _markLimits = limits;
            _markObjectDb = db;
            MarkRuleCache.Clear();
            RememberedItemPreviews.Clear();
        }
        if (limits.Count == 0) { mark?.Hide(); return; }

        ItemData? item = inventory.GetItemAt(cell.x, cell.y);
        bool empty = item == null;
        GameObject? prefab = item?.m_dropPrefab;
        string? remembered = null;
        if (empty && db != null && FavoriteSlotItems.TryGetValue(cell, out remembered))
        {
            prefab = db.GetItemPrefab(remembered);
            if (prefab != null &&
                (!RememberedItemPreviews.TryGetValue(remembered, out item) || item.m_dropPrefab != prefab))
            {
                item = prefab.GetComponent<ItemDrop>()?.m_itemData;
                if (item != null)
                {
                    // An inactive ObjectDB template may not have run ItemDrop.Awake.
                    // Named quick-slot rules need the prefab on the preview too.
                    if (item.m_dropPrefab != prefab)
                    {
                        item = item.Clone();
                        item.m_dropPrefab = prefab;
                    }
                    RememberedItemPreviews[remembered] = item;
                }
            }
        }

        if (item?.m_shared == null || (empty && item.m_shared.m_maxStackSize <= 1))
        {
            mark?.Hide();
            return;
        }

        var identity = (prefab, item.m_shared.m_name);
        if (!MarkRuleCache.TryGetValue(identity, out int target))
        {
            string? key = RestockTargetLimitCore.ResolveConfiguredKey(limits, GetRestockTargetLookupTokens(item, remembered));
            target = key == null ? -1 : limits[key];
            MarkRuleCache[identity] = target;
        }

        bool visible = empty
            ? target > 0 && CanRestoreFavoriteAt(player, inventory, item, cell)
            : target == 0 && IsEligibleFavoriteRestockCell(player, inventory, cell);
        if (!visible)
        {
            mark?.Hide();
            return;
        }

        if (mark == null) mark = border.gameObject.AddComponent<RestockSlotMark>();
        Sprite? ghost = empty && item.m_shared.m_icons is { Length: > 0 } ? item.m_shared.m_icons[0] : null;
        var mode = empty ? RestockRuleMode.IncludeEmpty : RestockRuleMode.Off;
        mark.Show(ghost, GetRestockModeIcon(mode), ghost != null ? GetRememberedItemMaterial(element.m_icon) : null);
    }

    private static Material? GetRememberedItemMaterial(Image icon)
    {
        if (_rememberedItemMaterial != null) return _rememberedItemMaterial;
        Material? original = icon != null ? icon.material : null;
        Shader? shader = Shader.Find("Custom/icon");
        if (shader == null) return null;
        _rememberedItemMaterial = original != null && original.shader == shader ? new Material(original) : new Material(shader);
        _rememberedItemMaterial.SetInteger("_UseNewDesaturation", 1);
        _rememberedItemMaterial.SetFloat("_Brightness", 1f);
        return _rememberedItemMaterial;
    }

    private static void ReleaseRestockSlotMarks()
    {
        if (_markLimits == null) return;
        Localization.OnLanguageChange -= MarkRuleCache.Clear;
        _markLimits = null;
        _markObjectDb = null;
        MarkRuleCache.Clear();
        RememberedItemPreviews.Clear();
        foreach (var mark in Resources.FindObjectsOfTypeAll<RestockSlotMark>()) mark.Release();
        if (_rememberedItemMaterial != null) Object.Destroy(_rememberedItemMaterial);
        _rememberedItemMaterial = null;
    }
}

// The favorite border owns both images. Neither takes part in hit testing or inventory state.
internal sealed class RestockSlotMark : MonoBehaviour
{
    [SerializeField] private RectTransform _root = null!;
    [SerializeField] private Image _ghost = null!;
    [SerializeField] private Image _badge = null!;

    internal void Show(Sprite? ghost, Sprite badge, Material? grayscale)
    {
        if (_root == null)
        {
            _root = (RectTransform)new GameObject("RestockMark", typeof(RectTransform)).transform;
            _root.SetParent(transform, false);
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = _root.offsetMax = Vector2.zero;
            _ghost = CreateImage("RememberedItem");
            _ghost.rectTransform.anchorMin = new Vector2(0.08f, 0.08f);
            _ghost.rectTransform.anchorMax = new Vector2(0.92f, 0.92f);
            _ghost.rectTransform.offsetMin = _ghost.rectTransform.offsetMax = Vector2.zero;
            _badge = CreateImage("RestockMode");
            RectTransform rect = _badge.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(2f, 2f);
            rect.sizeDelta = new Vector2(22f, 22f);
        }
        if (_ghost.sprite != ghost) _ghost.sprite = ghost;
        if (_ghost.enabled != (ghost != null)) _ghost.enabled = ghost != null;
        if (ghost != null)
        {
            if (grayscale != null && _ghost.material != grayscale) _ghost.material = grayscale;
            // The native icon shader uses vertex blue for saturation in this mode.
            _ghost.color = grayscale != null ? new Color(1f, 1f, 0f, 0.42f) : new Color(0.6f, 0.6f, 0.6f, 0.42f);
        }
        if (_badge.sprite != badge) _badge.sprite = badge;
        if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
    }

    private Image CreateImage(string name)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(_root, false);
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    internal void Hide()
    {
        if (_root != null && _root.gameObject.activeSelf) _root.gameObject.SetActive(false);
    }

    internal void Release()
    {
        Hide();
        if (_root != null) Destroy(_root.gameObject);
        Destroy(this);
    }
}
