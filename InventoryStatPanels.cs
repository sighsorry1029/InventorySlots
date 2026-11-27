using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static readonly List<MovedPlayerStatPanel> PlayerStatLayout = new();
    private static readonly List<RectTransform> PlayerStatRoots = new();
    private readonly record struct PlayerStatLayoutInputs(RectTransform Host, Transform PlayerPanel, Transform InfoPanel,
        TMP_Text Armor, TMP_Text Weight, int Columns, float ElementSpace);
    private static PlayerStatLayoutInputs? _playerStatLayoutInputs;

    private static float GetAdvancedConfigFloat(ConfigEntry<float>? config, float fallback) =>
        config?.Value ?? fallback;

    private static void UpdatePlayerStatPanels(RectTransform equipmentPanel, int equipmentColumns, float elementSpace)
    {
        InventoryGui? gui = InventoryGui.instance;
        if (IsInventoryClosingLayoutPending(gui)) return;
        if (gui == null || equipmentPanel == null || IsInventoryPanelClosing(gui))
        {
            RestorePlayerStatPanels();
            return;
        }

        if (gui.m_armor == null || gui.m_weight == null || !equipmentPanel.gameObject.activeInHierarchy)
        {
            RestorePlayerStatPanels();
            return;
        }

        RectTransform host = EnsurePlayerStatPanelHost(equipmentPanel);
        var inputs = new PlayerStatLayoutInputs(host, gui.m_player, gui.m_infoPanel, gui.m_armor, gui.m_weight,
            equipmentColumns, elementSpace);
        if (_playerStatLayoutInputs == inputs) return;
        // Publish before changing the hierarchy. If a callback adds a badge during
        // layout, its invalidation survives and is handled on the next frame.
        _playerStatLayoutInputs = inputs;
        WatchPlayerStatLayout(gui.m_player, host);
        WatchPlayerStatLayout(gui.m_infoPanel, host);
        WatchPlayerStatLayout(host, host);

        float width = Mathf.Max(1, equipmentColumns) * elementSpace;
        SetLocalPositionIfChanged(host, new Vector3(width + SidePanelBackgroundPadding + PlayerStatPanelGap, -SidePanelBackgroundPadding, 0f) + (Vector3)PlayerStatPanelsFixedOffset);
        var size = host.rect.size;
        if (!Mathf.Approximately(size.x, elementSpace * 1.35f))
            host.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, elementSpace * 1.35f);
        if (!Mathf.Approximately(size.y, elementSpace * 1.6f))
            host.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, elementSpace * 1.6f);
        if (!host.gameObject.activeSelf) host.gameObject.SetActive(true);
        if (host.GetSiblingIndex() != 0) host.SetAsFirstSibling();

        InventoryPanels.MovedPlayerStatPanels.RemoveAll(panel => panel.Rect == null);
        MovePlayerStatPanelGroup(gui, host);
        LayoutPlayerStatPanels(elementSpace);
    }

    private static void WatchPlayerStatLayout(Transform? target, RectTransform host)
    {
        if (target == null) return;
        if (!target.TryGetComponent(out PlayerStatLayoutObserver observer))
            observer = target.gameObject.AddComponent<PlayerStatLayoutObserver>();
        observer.Host = host;
    }

    internal static void InvalidatePlayerStatLayout(RectTransform? host)
    {
        if (_playerStatLayoutInputs is { } inputs && ReferenceEquals(inputs.Host, host))
            _playerStatLayoutInputs = null;
    }

    private static RectTransform EnsurePlayerStatPanelHost(RectTransform equipmentPanel)
    {
        if (InventoryPanels.PlayerStatPanelHost != null && !IsUnityNull(InventoryPanels.PlayerStatPanelHost) && InventoryPanels.PlayerStatPanelHost!.parent == equipmentPanel)
        {
            return InventoryPanels.PlayerStatPanelHost;
        }

        Transform? existing = equipmentPanel.Find(PlayerStatPanelHostName);
        InventoryPanels.PlayerStatPanelHost = existing != null ? existing.GetComponent<RectTransform>() : null;
        if (InventoryPanels.PlayerStatPanelHost == null)
        {
            InventoryPanels.PlayerStatPanelHost = new GameObject(PlayerStatPanelHostName, typeof(RectTransform)).GetComponent<RectTransform>();
        }

        InventoryPanels.PlayerStatPanelHost.SetParent(equipmentPanel, false);
        InventoryPanels.PlayerStatPanelHost.anchorMin = new Vector2(0f, 1f);
        InventoryPanels.PlayerStatPanelHost.anchorMax = new Vector2(0f, 1f);
        InventoryPanels.PlayerStatPanelHost.pivot = new Vector2(0f, 1f);
        InventoryPanels.PlayerStatPanelHost.localScale = Vector3.one;
        InventoryPanels.PlayerStatPanelHost.localRotation = Quaternion.identity;
        return InventoryPanels.PlayerStatPanelHost;
    }

    private static void MovePlayerStatPanelGroup(InventoryGui gui, RectTransform host)
    {
        RectTransform? armorRoot = GetPlayerStatPanelRoot(gui, gui.m_armor);
        RectTransform? weightRoot = GetPlayerStatPanelRoot(gui, gui.m_weight);
        if (armorRoot == null || weightRoot == null)
        {
            return;
        }

        if (armorRoot.parent != null && armorRoot.parent == weightRoot.parent)
        {
            Transform sourceParent = armorRoot.parent;
            int armorIndex = armorRoot.GetSiblingIndex();
            int weightIndex = weightRoot.GetSiblingIndex();
            int start = Mathf.Min(armorIndex, weightIndex);
            int end = Mathf.Max(armorIndex, weightIndex);
            List<RectTransform> roots = PlayerStatRoots;
            roots.Clear();
            for (int i = start; i <= end && i < sourceParent.childCount; i++)
            {
                if (sourceParent.GetChild(i) is RectTransform sibling && ShouldMovePlayerStatSibling(gui, sibling))
                {
                    roots.Add(sibling);
                }
            }

            for (int i = 0; i < roots.Count; i++)
            {
                PlayerStatPanelKind kind = roots[i] == armorRoot ? PlayerStatPanelKind.Armor : roots[i] == weightRoot ? PlayerStatPanelKind.Weight : IsSynergyStatPanel(roots[i]) ? PlayerStatPanelKind.Synergy : PlayerStatPanelKind.Between;
                MovePlayerStatPanelRoot(roots[i], kind, host, i);
            }

            int nextSortOrder = roots.Count;
            roots.Clear();
            MoveNamedPlayerStatPanelExtras(gui, host, nextSortOrder);
            return;
        }

        MovePlayerStatPanelRoot(armorRoot, PlayerStatPanelKind.Armor, host, 0);
        MovePlayerStatPanelRoot(weightRoot, PlayerStatPanelKind.Weight, host, 1);
        MoveNamedPlayerStatPanelExtras(gui, host, 2);
    }

    private static void MoveNamedPlayerStatPanelExtras(InventoryGui gui, RectTransform host, int nextSortOrder)
    {
        Transform playerPanel = gui.m_player;
        foreach (string name in PlayerStatPanelExtraNames)
        {
            if (playerPanel.Find(name) is RectTransform extra && ShouldMovePlayerStatSibling(gui, extra))
            {
                MovePlayerStatPanelRoot(extra, IsSynergyStatPanel(extra) ? PlayerStatPanelKind.Synergy : PlayerStatPanelKind.Between, host, nextSortOrder++);
            }
        }

        int quickButtonOrder = Math.Max(nextSortOrder, 100);
        foreach (string name in QuickStackStoreMiniButtonNames)
        {
            if (playerPanel.Find(name) is RectTransform quickButton)
            {
                MovePlayerStatPanelRoot(quickButton, PlayerStatPanelKind.QuickStackMiniButton, host, quickButtonOrder++);
            }
        }
    }

    private static void MovePlayerStatPanelRoot(RectTransform root, PlayerStatPanelKind kind, RectTransform host, int sortOrder)
    {
        WatchPlayerStatLayout(root, host);
        MovedPlayerStatPanel? moved = null;
        foreach (var panel in InventoryPanels.MovedPlayerStatPanels)
            if (panel.Rect == root) { moved = panel; break; }
        if (moved == null)
        {
            moved = new MovedPlayerStatPanel(kind, root, sortOrder);
            InventoryPanels.MovedPlayerStatPanels.Add(moved);
        }
        else
        {
            moved.Kind = kind;
            moved.SortOrder = sortOrder;
        }

        if (root.parent != host)
        {
            root.SetParent(host, false);
        }
    }

    private static bool ShouldMovePlayerStatSibling(InventoryGui gui, RectTransform sibling)
    {
        if (sibling == null ||
            sibling == InventoryPanels.PlayerStatPanelHost ||
            sibling.name.StartsWith("InventorySlots_", StringComparison.Ordinal) ||
            string.Equals(sibling.name, CurrencyPocketPanelName, StringComparison.Ordinal))
        {
            return false;
        }

        if (gui.m_pvp != null && (sibling.transform == gui.m_pvp.transform || gui.m_pvp.transform.IsChildOf(sibling)))
        {
            return false;
        }

        return true;
    }

    private static bool IsSynergyStatPanel(RectTransform rect)
    {
        return rect != null && rect.name.IndexOf("Synergy", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static RectTransform? GetPlayerStatPanelRoot(InventoryGui gui, TMP_Text text)
    {
        if (text == null)
        {
            return null;
        }

        Transform cursor = text.transform;
        foreach (var panel in InventoryPanels.MovedPlayerStatPanels)
            if (panel.Rect != null && cursor.IsChildOf(panel.Rect)) return panel.Rect;

        RectTransform? candidate = cursor as RectTransform;
        while (cursor.parent != null && cursor.parent != gui.m_infoPanel && cursor.parent != gui.m_player)
        {
            cursor = cursor.parent;
            if (cursor is RectTransform rect)
            {
                candidate = rect;
            }
        }

        return candidate;
    }

    private static void LayoutPlayerStatPanels(float elementSpace)
    {
        int row = 0;
        int quickButtonIndex = 0;
        // Native/mod UI siblings can appear between Armor and Weight. Their
        // hierarchy order must not push the core stats apart (including when
        // Jewelcrafting inserts its Synergy clone before Armor).
        PlayerStatLayout.Clear();
        foreach (MovedPlayerStatPanel panel in InventoryPanels.MovedPlayerStatPanels)
        {
            if (IsUnityNull(panel.Rect) || !panel.Rect.gameObject.activeSelf)
            {
                continue;
            }

            // Stable insertion keeps equal-key ordering and the original
            // snapshot list intact for restoration, without per-frame LINQ buffers.
            int index = PlayerStatLayout.Count;
            int order = GetPlayerStatPanelLayoutOrder(panel.Kind);
            while (index > 0)
            {
                MovedPlayerStatPanel previous = PlayerStatLayout[index - 1];
                int previousOrder = GetPlayerStatPanelLayoutOrder(previous.Kind);
                if (previousOrder < order || previousOrder == order && previous.SortOrder <= panel.SortOrder) break;
                index--;
            }
            PlayerStatLayout.Insert(index, panel);
        }

        foreach (MovedPlayerStatPanel panel in PlayerStatLayout)
        {
            RectTransform rect = panel.Rect;
            Vector2 topLeft = new(0f, 1f);
            if (rect.anchorMin != topLeft) rect.anchorMin = topLeft;
            if (rect.anchorMax != topLeft) rect.anchorMax = topLeft;
            if (rect.pivot != topLeft) rect.pivot = topLeft;
            if (rect.localScale != Vector3.one) rect.localScale = Vector3.one;
            if (rect.localRotation != Quaternion.identity) rect.localRotation = Quaternion.identity;
            if (panel.Kind == PlayerStatPanelKind.QuickStackMiniButton)
            {
                SetLocalPositionIfChanged(rect, new Vector3(quickButtonIndex * 40f, -row * elementSpace * 0.72f, 0f));
                quickButtonIndex++;
            }
            else
            {
                SetLocalPositionIfChanged(rect, new Vector3(0f, -row * elementSpace * 0.72f, 0f) + GetPlayerStatPanelOffset(panel.Kind));
                row++;
            }

        }

        // Place the active suffix from the back so earlier moves cannot shift
        // already-positioned entries; an unchanged layout performs no reorder.
        for (int i = PlayerStatLayout.Count - 1; i >= 0; i--)
        {
            RectTransform rect = PlayerStatLayout[i].Rect;
            Transform? parent = rect.parent;
            if (parent == null) continue;
            int index = parent.childCount - 1;
            for (int j = i + 1; j < PlayerStatLayout.Count; j++)
            {
                if (PlayerStatLayout[j].Rect.parent == parent) index--;
            }
            if (rect.GetSiblingIndex() != index) rect.SetSiblingIndex(index);
        }
        PlayerStatLayout.Clear();
    }

    private static int GetPlayerStatPanelLayoutOrder(PlayerStatPanelKind kind) => kind switch
    {
        PlayerStatPanelKind.Armor => 0,
        PlayerStatPanelKind.Weight => 1,
        PlayerStatPanelKind.Synergy => 2,
        PlayerStatPanelKind.Between => 3,
        _ => 4
    };

    private static Vector3 GetPlayerStatPanelOffset(PlayerStatPanelKind kind)
    {
        return kind switch
        {
            PlayerStatPanelKind.Armor => ArmorPanelFixedOffset,
            PlayerStatPanelKind.Weight => WeightPanelFixedOffset,
            PlayerStatPanelKind.Synergy => SynergyPanelFixedOffset,
            _ => Vector3.zero
        };
    }

    internal static void RestorePlayerStatPanels()
    {
        _playerStatLayoutInputs = null;
        for (int i = InventoryPanels.MovedPlayerStatPanels.Count - 1; i >= 0; i--)
        {
            InventoryPanels.MovedPlayerStatPanels[i].Restore();
        }

        InventoryPanels.MovedPlayerStatPanels.Clear();
        if (InventoryPanels.PlayerStatPanelHost != null && !IsUnityNull(InventoryPanels.PlayerStatPanelHost))
        {
            if (InventoryPanels.PlayerStatPanelHost!.gameObject.activeSelf) InventoryPanels.PlayerStatPanelHost.gameObject.SetActive(false);
        }
    }

}

internal sealed class PlayerStatLayoutObserver : MonoBehaviour
{
    internal RectTransform? Host { get; set; }

    private void OnTransformChildrenChanged() => InventorySlotsPlugin.InvalidatePlayerStatLayout(Host);
    private void OnTransformParentChanged() => InventorySlotsPlugin.InvalidatePlayerStatLayout(Host);
    private void OnRectTransformDimensionsChange() => InventorySlotsPlugin.InvalidatePlayerStatLayout(Host);
    private void OnEnable() => InventorySlotsPlugin.InvalidatePlayerStatLayout(Host);
    private void OnDisable() => InventorySlotsPlugin.InvalidatePlayerStatLayout(Host);
}
