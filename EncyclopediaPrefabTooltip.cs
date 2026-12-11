using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static void BindEncyclopediaTooltip(GameObject owner, EncyclopediaItem? item, int quality = 1, string extra = "")
    {
        var binding = owner.GetComponent<EncyclopediaPrefabTooltip>();
        if (binding == null && item == null) return;
        (binding ?? owner.AddComponent<EncyclopediaPrefabTooltip>()).Bind(item, quality, extra);
    }

    internal static string EncyclopediaTooltipBody(EncyclopediaItem item, int quality)
    {
        if (item.Data == null) return item.Description;
        try
        {
            var preview = CreateUpgradeTooltipPreviewItem(item.Data, quality);
            return GetLocalizedStaticItemTooltip(preview, quality, crafting: false, 1);
        }
        catch (Exception)
        {
            // Some modded tooltip providers require a live inventory instance.
            return item.Description;
        }
    }

    internal static bool CanInspectEncyclopediaItem(EncyclopediaItem item) =>
        Player.m_localPlayer != null && EncyclopediaCatalog.CanShowItem(Player.m_localPlayer, item, EncyclopediaKnownOnly);
}

internal sealed class EncyclopediaPrefabTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    ISelectHandler, IDeselectHandler, IPointerDownHandler, IPointerUpHandler
{
    private UITooltip _tip = null!;
    private InventorySlotsPlugin.EncyclopediaItem? _item;
    private int _quality;
    private string _extra = "";
    private bool _inside, _selected;
    private InventorySlotsPlugin.EncyclopediaItem? _pressedCheatItem;
    private int _pressedPointer, _pressedCheatQuality;

    internal void Bind(InventorySlotsPlugin.EncyclopediaItem? item, int quality, string extra)
    {
        if (_tip == null)
            _tip = GetComponent<UITooltip>() ?? gameObject.AddComponent<UITooltip>();
        if (item != null && _tip.m_tooltipPrefab == null)
            InventorySlotsPlugin.EnsureTooltipPrefab(_tip);
        bool available = item != null && _tip.m_tooltipPrefab != null;
        if (ReferenceEquals(_item, item) && _quality == quality && _extra == extra && _tip.enabled == available) return;
        _item = item;
        _quality = quality;
        _extra = extra;
        _tip.enabled = available;
        if (_tip.enabled && (_inside || _selected)) Fill();
        else
        {
            _tip.m_topic = item?.NameToken ?? "";
            _tip.m_text = "";
        }
    }

    private void Fill()
    {
        if (_item == null) return;
        if (_tip.m_tooltipPrefab == null) InventorySlotsPlugin.EnsureTooltipPrefab(_tip);
        if (_tip.m_tooltipPrefab == null) return;
        if (!InventorySlotsPlugin.CanInspectEncyclopediaItem(_item))
        {
            _tip.Set("", "");
            _tip.enabled = false;
            return;
        }
        if (!_tip.enabled) _tip.enabled = true;
        string text = InventorySlotsPlugin.EncyclopediaTooltipBody(_item, _quality);
        if (_extra.Length > 0) text = text.Length > 0 ? text + "\n\n" + _extra : _extra;
        _tip.Set(_item.NameToken, text);
    }

    public void OnPointerEnter(PointerEventData data) { _inside = true; Fill(); }
    public void OnPointerExit(PointerEventData data) => _inside = false;
    public void OnSelect(BaseEventData data)
    {
        _selected = true;
        Fill();
        // Some pooled grid cells acquire their Button after the native tooltip's Awake.
        if (_tip != null && _tip.enabled && ZInput.IsExclusiveGamepadActive()) _tip.OnHoverStart(gameObject);
    }
    public void OnDeselect(BaseEventData data)
    {
        _selected = false;
        if (_tip != null && _tip.enabled && ZInput.IsExclusiveGamepadActive())
        {
            _tip.enabled = false; // Native OnDisable clears only this tooltip's ownership.
            _tip.enabled = true;
        }
    }
    public void OnPointerDown(PointerEventData data)
    {
        if (ZInput.IsTouchActive()) { Fill(); return; }
        if (_item == null || !InventorySlotsPlugin.HandleCodexCheatClick(_item, _quality, data.button, submit: false)) return;
        _pressedCheatItem = _item;
        _pressedCheatQuality = _quality;
        _pressedPointer = data.pointerId;
        data.eligibleForClick = false;
    }

    public void OnPointerUp(PointerEventData data)
    {
        var pressed = _pressedCheatItem;
        if (pressed == null || data.button != PointerEventData.InputButton.Right || data.pointerId != _pressedPointer) return;
        _pressedCheatItem = null;
        data.eligibleForClick = false;
        data.pointerClick = null;
        if (!data.dragging && pressed == _item && _pressedCheatQuality == _quality &&
            ExecuteEvents.GetEventHandler<IPointerDownHandler>(data.pointerCurrentRaycast.gameObject) == gameObject)
            InventorySlotsPlugin.HandleCodexCheatClick(pressed, _pressedCheatQuality, data.button, submit: true);
    }

    private void OnDisable() { _selected = false; _inside = false; _pressedCheatItem = null; }
}
