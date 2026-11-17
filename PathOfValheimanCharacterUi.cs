using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static PathOfValheimanCharacterPanelFactory? _povSkillsFactory, _povStatsFactory;
    private static Action? _povCloseEnchant;
    private static Func<bool>? _povEnchantOpen;
    private static readonly Action<InventoryGui> PovSelectCraftTab = AccessTools.MethodDelegate<Action<InventoryGui>>(AccessTools.DeclaredMethod(typeof(InventoryGui), "OnTabCraftPressed", Type.EmptyTypes));
    private static readonly AccessTools.FieldRef<InventoryGui, float> PovCharacterCraftTimer = AccessTools.FieldRefAccess<InventoryGui, float>("m_craftTimer");
    private static readonly AccessTools.FieldRef<InventoryGui, ItemData> PovCharacterDragItem = AccessTools.FieldRefAccess<InventoryGui, ItemData>("m_dragItem");
    private static readonly AccessTools.FieldRef<InventoryGui, GameObject> PovCharacterDragGo = AccessTools.FieldRefAccess<InventoryGui, GameObject>("m_dragGo");
    private static PovCharacterView? _povCharacterView;
    private static InventoryGui? _povCharacterFailedGui;
    private const int CraftingTab = -1, AppearanceTab = 0, SkillsTab = 1, StatsTab = 2, PovStatsTab = 3;
    private static readonly int[] CharacterNavigationTabs = { CraftingTab, AppearanceTab, StatsTab, SkillsTab };
    private static (RectTransform? Panel, float HeightDelta, float AnchorSpan) _appearancePanelBaseline;

    private sealed class PovCharacterView
    {
        internal InventoryGui Gui = null!;
        internal Player Player = null!;
        internal RectTransform Root = null!;
        internal RectTransform Background = null!;
        internal RectTransform? CraftingBackground;
        internal RectTransform Navigation = null!;
        internal readonly CharacterPanelButton[] NavigationButtons = new CharacterPanelButton[CharacterNavigationTabs.Length];
        internal readonly CharacterPanelButton[] StatsChoices = new CharacterPanelButton[2];
        internal int PreferredStatsTab = StatsTab;
        internal int NavigationMask = -1;
        internal float NavigationWidth = -1f;
        internal readonly RectTransform[] Pages = new RectTransform[4];
        internal readonly bool[] Failed = new bool[4];
        internal readonly PathOfValheimanCharacterPanelFactory.Panel?[] Native = new PathOfValheimanCharacterPanelFactory.Panel?[4];
        internal CharacterStatsPage? Stats;
        internal AppearanceGallery? Gallery;
        internal int AvailableTabs = -1;
        internal CanvasGroup CraftingGroup = null!;
        internal bool OwnGroup, OriginalInteractable, OriginalRaycasts, Active, Closing;
        // Remember navigation for this player/GUI, independently of visible UI and preview state.
        internal bool CharacterSelected;
        internal AppearanceActionPhase ActionPhase;
        internal readonly AppearanceCombatInput CombatInput = new();
        internal float OriginalAlpha;
        internal int Tab, Language = -1;
        internal Vector2 Size;
        internal ItemData? Target;
        internal Vector2i TargetCell;
        internal float RefreshAt;
    }

    private static void InitializePathOfValheimanCharacter(Assembly assembly)
    {
        if (IsDedicatedServer) return;
        InstallPathOfValheimanCapability("character-skills", harmony =>
        {
            var factory = new PathOfValheimanCharacterPanelFactory(assembly, skills: true);
            MethodInfo show = RequirePathOfValheimanMethod(assembly.GetType("PassiveTree.Gear.Module", true)!, "ShowSkills", typeof(void));
            harmony.Patch(show, postfix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(OpenPathOfValheimanSkills)));
            _povSkillsFactory = factory;
        });
        InstallPathOfValheimanCapability("character-stats", _ => _povStatsFactory = new PathOfValheimanCharacterPanelFactory(assembly, skills: false));
        InstallPathOfValheimanCapability("character-navigation", _ =>
        {
            var closeEnchant = (Action)Delegate.CreateDelegate(typeof(Action), RequirePathOfValheimanMethod(
                assembly.GetType("PassiveTree.UI.EnchantWindow", true)!, "Close", typeof(void)));
            var enchantOpen = PathOfValheimanStaticField<bool>(assembly.GetType("PassiveTree.UI.EnchantWindow", true)!, "open");
            _povCloseEnchant = closeEnchant;
            _povEnchantOpen = enchantOpen;
        });
    }

    private static string PovCharacterText(string key) => Localization.instance.Localize("$inventoryslots_pov_" + key);

    private static void InitializeCharacterAppearanceCamera(Harmony harmony)
    {
        if (IsDedicatedServer) return;
        try { InstallAppearanceHeadLook(harmony); }
        catch (Exception error)
        {
            Log.LogWarning("Appearance forward head look unavailable: " + error.GetBaseException().Message);
        }
        try { InstallPathOfValheimanAppearanceCamera(harmony); }
        catch (Exception error)
        {
            Log.LogWarning("Appearance orbit camera unavailable: " + error.GetBaseException().Message);
            return;
        }
        InstallAppearanceActionInput(harmony);
    }

    private static bool CanShowPathOfValheimanCharacter(Player player) =>
        player != null && player == Player.m_localPlayer && !FavoriteMemoryAccess.IsLoading(player) && !player.IsDead();

    private static int AvailableCharacterTabs(Player player)
    {
        bool stats = ShowStatsTab;
        int tabs = stats ? 1 << StatsTab : 0;
        if (NativeTransmogEnabled) tabs |= 1 << AppearanceTab;
        if (_povCloseEnchant == null) return tabs;
        try
        {
            if (PovCanMutate(player) && _pov!.Enabled())
            {
                if (_povSkillsFactory != null) tabs |= 1 << SkillsTab;
                if (stats && _povStatsFactory != null) tabs |= 1 << PovStatsTab;
            }
        }
        catch (Exception error) { DisablePovCharacterNavigation(error); }
        return tabs;
    }

    private static void DisablePovCharacterNavigation(Exception error)
    {
        _povCloseEnchant = null;
        _povEnchantOpen = null;
        Log.LogWarning("PoV character navigation unavailable: " + error.GetBaseException().Message);
    }

    private static bool CanUseCharacterTab(PovCharacterView view, int tab) =>
        (view.AvailableTabs & (1 << tab)) != 0 && !view.Failed[tab];

    private static int FirstCharacterTab(PovCharacterView view)
    {
        foreach (int destination in CharacterNavigationTabs)
        {
            if (destination == CraftingTab) continue;
            int tab = destination == StatsTab ? StatsNavigationTarget(view) : destination;
            if (CanUseCharacterTab(view, tab)) return tab;
        }
        return -1;
    }

    private static int StatsNavigationTarget(PovCharacterView view)
    {
        if (CanUseCharacterTab(view, view.PreferredStatsTab)) return view.PreferredStatsTab;
        return CanUseCharacterTab(view, StatsTab) ? StatsTab : PovStatsTab;
    }

    private static void SelectCharacterNavigation(PovCharacterView view, int tab)
    {
        if (tab == StatsTab) tab = StatsNavigationTarget(view);
        SetPathOfValheimanCharacter(view, tab != CraftingTab, tab);
    }

    internal static bool IsPathOfValheimanCharacterActive(InventoryGui? gui) =>
        _povCharacterView is { Active: true } view && view.Gui == gui;

    private static void UpdatePathOfValheimanCharacterUi()
    {
        InventoryGui gui = InventoryGui.instance;
        if (gui != null && gui == _povCharacterFailedGui) return;
        try { UpdatePathOfValheimanCharacterUiCore(); }
        catch (Exception error)
        {
            _povCharacterFailedGui = gui;
            Log.LogWarning("Character UI unavailable for this GUI: " + error.GetBaseException().Message);
            ClearPathOfValheimanCharacterUi();
        }
    }

    private static void UpdatePathOfValheimanCharacterUiCore()
    {
        if (IsDedicatedServer) return;
        ValidatePathOfValheimanAppearanceCamera();
        InventoryGui gui = InventoryGui.instance;
        Player player = Player.m_localPlayer;
        if (_povCharacterView != null && (_povCharacterView.Gui != gui || _povCharacterView.Player != player))
            ClearPathOfValheimanCharacterUi();
        if (IsPathOfValheimanAnvilActive(gui))
        {
            ClosePathOfValheimanCharacterUi();
            return;
        }
        try { UpdateAppearanceActionView(); }
        catch (Exception error)
        {
            AppearanceActionInputAvailable = false;
            if (_povCharacterView is { } viewWithAction)
                SetAppearanceActionPhase(viewWithAction, AppearanceActionPhase.None);
            Log.LogWarning("Appearance combat input unavailable: " + error.GetBaseException().Message);
        }
        // IsVisible ends before the animator's outro. Preserve the page and the
        // masked crafting panel until the actual inventory root has disappeared.
        if (_povCharacterView is { Closing: true } closing && gui != null &&
            gui.m_inventoryRoot != null && gui.m_inventoryRoot.gameObject.activeInHierarchy)
        {
            // This runs in LateUpdate, after the native animator. Keep following its
            // pose without refreshing content, enabling input or reopening the page.
            if (closing.Active && gui.m_crafting != null && closing.Root != null)
            {
                SyncCharacterPanelRect(closing);
                SyncPathOfValheimanCharacterBackground(closing);
            }
            return;
        }
        if (gui == null || !CanShowPathOfValheimanCharacter(player) || !InventoryGui.IsVisible())
        {
            ClosePathOfValheimanCharacterUi();
            return;
        }
        if (IsInventoryPanelClosing(gui)) return;
        int available = AvailableCharacterTabs(player);
        if (available == 0)
        {
            if (_povCharacterView != null) ClearPathOfValheimanCharacterUi();
            return;
        }
        if (_povCharacterView == null) _povCharacterView = CreatePathOfValheimanCharacterView(gui, player);
        PovCharacterView view = _povCharacterView;
        if (view.Closing) ClosePathOfValheimanCharacterUi();
        if (view.AvailableTabs != available)
        {
            view.AvailableTabs = available;
            if (!CanUseCharacterTab(view, view.Tab))
            {
                if (view.Active) ClosePathOfValheimanCharacterUi();
                int fallback = view.Tab == PovStatsTab && CanUseCharacterTab(view, StatsTab) ? StatsTab : FirstCharacterTab(view);
                view.Tab = Math.Max(0, fallback);
            }
            view.Size = Vector2.zero;
        }
        if (view.CharacterSelected && !view.Active) SetPathOfValheimanCharacter(view, true, view.Tab);
        RectTransform craft = gui.m_crafting;
        SyncCharacterPanelRect(view);
        SyncPathOfValheimanCharacterBackground(view);
        PlacePovCharacterAfter(gui.m_crafting, view.Root);
        PlacePovCharacterAfter(view.Root, view.Navigation);
        UpdateCharacterNavigation(view, craft);
        if (view.Language != _uiLocalizationVersion)
        {
            view.Language = _uiLocalizationVersion;
            for (int i = 0; i < CharacterNavigationTabs.Length; i++)
            {
                string key = CharacterNavigationTabs[i] switch
                {
                    CraftingTab => "crafting", AppearanceTab => "appearance", SkillsTab => "skills", _ => "stats"
                };
                view.NavigationButtons[i].GetComponentInChildren<TMP_Text>(true).text = PovCharacterText(key);
            }
            view.StatsChoices[0].GetComponentInChildren<TMP_Text>(true).text = AppearanceText("base_stats");
            view.StatsChoices[1].GetComponentInChildren<TMP_Text>(true).text = AppearanceText("pov_stats");
            view.RefreshAt = 0f;
        }
        if (!view.Active) return;
        ValidatePathOfValheimanLookPreview();
        view.CraftingGroup.alpha = 0f;
        view.CraftingGroup.blocksRaycasts = view.CraftingGroup.interactable = false;
        Vector2 size = view.Root.rect.size;
        if (view.Size != size)
        {
            view.Size = size;
            LayoutPathOfValheimanCharacter(view);
        }
        try
        {
            if (view.Tab == SkillsTab || view.Tab == PovStatsTab) view.Native[view.Tab]?.Tick(player);
            else
            {
                if (view.Tab == AppearanceTab) view.Gallery?.HandleWheel();
                if (Time.unscaledTime >= view.RefreshAt)
                {
                    view.RefreshAt = Time.unscaledTime + 0.5f;
                    if (view.Tab == StatsTab) view.Stats?.Refresh(player);
                    else view.Gallery?.Refresh();
                }
            }
        }
        catch (Exception error) { FailPathOfValheimanCharacterTab(view, view.Tab, error); }
    }

    private static PovCharacterView CreatePathOfValheimanCharacterView(InventoryGui gui, Player player)
    {
        var view = new PovCharacterView { Gui = gui, Player = player };
        // Publish our cleanup owner before any Unity allocation can fail.
        _povCharacterView = view;
        RectTransform craft = gui.m_crafting;
        view.Root = NewPovCharacterRect("InventorySlots Character", craft.parent);
        // Content follows the crafting layout root, while its visible wood follows Bkg's margins.
        view.Background = NewPovCharacterRect("Background", view.Root);
        view.CraftingBackground = craft.Find("Bkg") as RectTransform;
        SyncPathOfValheimanCharacterBackground(view);
        Image background = view.Background.gameObject.AddComponent<Image>();
        // Native panels keep their wooden Image on Bkg, not on the layout root.
        Image? original = craft.Find("Bkg")?.GetComponent<Image>();
        if (original == null || original.sprite == null) original = craft.GetComponent<Image>();
        if (original == null || original.sprite == null) original = gui.m_player?.Find("Bkg")?.GetComponent<Image>();
        if (original == null || original.sprite == null) original = gui.m_splitDialog?.transform.Find("win_bkg/border (1)")?.GetComponent<Image>();
        if (original != null && original.sprite != null)
        {
            background.sprite = original.sprite;
            background.type = original.type;
            background.material = original.material;
            background.color = original.color;
            background.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
            background.fillCenter = original.fillCenter;
            background.preserveAspect = original.preserveAspect;
        }
        else background.color = new Color(0.13f, 0.09f, 0.055f, 0.98f);
        view.CraftingGroup = craft.GetComponent<CanvasGroup>();
        view.OwnGroup = view.CraftingGroup == null;
        if (view.OwnGroup) view.CraftingGroup = craft.gameObject.AddComponent<CanvasGroup>();
        // A sibling of both pages keeps direct navigation available while the crafting CanvasGroup is masked.
        view.Navigation = NewPovCharacterRect("InventorySlots character navigation", craft.parent);
        for (int i = 0; i < CharacterNavigationTabs.Length; i++)
        {
            int tab = CharacterNavigationTabs[i];
            view.NavigationButtons[i] = NewPovCharacterButton(gui, view.Navigation, "Navigate " + tab,
                () => SelectCharacterNavigation(view, tab), CharacterButtonStyle.Tab);
        }
        for (int i = 0; i < view.Pages.Length; i++)
        {
            view.Pages[i] = NewPovCharacterRect("Page " + i, view.Root);
            view.Pages[i].gameObject.SetActive(false);
        }
        view.StatsChoices[0] = NewPovCharacterButton(gui, view.Root, "Base stats",
            () => SetPathOfValheimanCharacter(view, true, StatsTab), CharacterButtonStyle.Tab);
        view.StatsChoices[1] = NewPovCharacterButton(gui, view.Root, "PoV stats",
            () => SetPathOfValheimanCharacter(view, true, PovStatsTab), CharacterButtonStyle.Tab);
        view.Root.gameObject.SetActive(false);
        return view;
    }

    internal static void CaptureAppearancePanelBaseline(InventoryGui gui)
    {
        if (gui.m_crafting is { } craft)
            RememberAppearancePanelBaseline(craft, craft.sizeDelta.y);
    }

    private static void RememberAppearancePanelBaseline(RectTransform craft, float baseHeightDelta) =>
        _appearancePanelBaseline = (craft, baseHeightDelta, craft.anchorMax.y - craft.anchorMin.y);

    private static float GetAppearancePanelHeightDelta(RectTransform craft)
    {
        // The serialized rect is captured before the first tab opens. The normal
        // crafting redesign also supplies its base if a UI theme resizes it later.
        if (_appearancePanelBaseline.Panel != craft)
            RememberAppearancePanelBaseline(craft, _craftingPanelRootSnapshot?.Rect == craft
                ? _craftingPanelOriginalSizeDelta.y : craft.sizeDelta.y);
        float currentSpan = craft.anchorMax.y - craft.anchorMin.y;
        float parentHeight = craft.parent is RectTransform parent ? parent.rect.height : 0f;
        return _appearancePanelBaseline.HeightDelta + CraftingPanelBottomFixedExtension +
            (_appearancePanelBaseline.AnchorSpan - currentSpan) * parentHeight;
    }

    private static void SyncCharacterPanelRect(PovCharacterView view)
    {
        RectTransform craft = view.Gui.m_crafting;
        Vector2 sizeDelta = craft.sizeDelta;
        if (view.Active && view.Tab == AppearanceTab) sizeDelta.y = GetAppearancePanelHeightDelta(craft);
        CopyPovCharacterRect(craft, view.Root, sizeDelta);
    }

    private static void CopyPovCharacterRect(RectTransform source, RectTransform target, Vector2 sizeDelta)
    {
        target.anchorMin = source.anchorMin; target.anchorMax = source.anchorMax; target.pivot = source.pivot;
        target.sizeDelta = sizeDelta; target.anchoredPosition3D = source.anchoredPosition3D;
        target.localScale = source.localScale; target.localRotation = source.localRotation;
    }

    private static void SyncPathOfValheimanCharacterBackground(PovCharacterView view)
    {
        if (view.CraftingBackground != null && view.CraftingBackground.parent == view.Gui.m_crafting)
        {
            RectTransform source = view.CraftingBackground;
            CopyPovCharacterRect(source, view.Background, source.sizeDelta);
            // Stretch backgrounds already follow the root. Preserve the original
            // edge margins for themes that anchor their wood to one side instead.
            float extra = view.Root.rect.height - view.Gui.m_crafting.rect.height;
            if (extra != 0f)
            {
                if (source.anchorMin.y != 0f) view.Background.offsetMin -= Vector2.up * (extra * source.anchorMin.y);
                if (source.anchorMax.y != 1f) view.Background.offsetMax += Vector2.up * (extra * (1f - source.anchorMax.y));
            }
            return;
        }
        // A theme may omit the native Bkg. Other panels supply style only, never their coordinates.
        view.Background.anchorMin = Vector2.zero;
        view.Background.anchorMax = Vector2.one;
        view.Background.offsetMin = view.Background.offsetMax = Vector2.zero;
        view.Background.localScale = Vector3.one;
        view.Background.localRotation = Quaternion.identity;
    }

    private static void PlacePovCharacterAfter(Transform anchor, Transform target)
    {
        // Stay with the crafting branch, below native split/confirmation dialogs
        // and hover tooltips. Never compete for the root's last sibling slot.
        int current = target.GetSiblingIndex(), previous = anchor.GetSiblingIndex();
        int wanted = previous + (current > previous ? 1 : 0);
        if (current != wanted) target.SetSiblingIndex(wanted);
    }

    private static RectTransform NewPovCharacterRect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        return rect;
    }

    private static TMP_Text NewPovCharacterText(Transform parent, string name, float size)
    {
        RectTransform rect = CreateTextRect(name, parent, out TMP_Text text);
        ApplyDefaultFontAsset(text);
        text.fontSize = size; text.color = new Color(1f, 0.85f, 0.5f);
        text.alignment = TextAlignmentOptions.TopLeft;
        text.raycastTarget = false;
        return text;
    }

    private enum CharacterButtonStyle { Control, Action, Tab }

    private static CharacterPanelButton NewPovCharacterButton(InventoryGui gui, Transform parent, string name, Action click,
        CharacterButtonStyle style = CharacterButtonStyle.Control)
    {
        RectTransform rect = NewPovCharacterRect(name, parent);
        rect.gameObject.AddComponent<Image>();
        CharacterPanelButton button = rect.gameObject.AddComponent<CharacterPanelButton>();
        ApplyCraftingHeaderButtonStyle(gui, button);
        Button? source = style == CharacterButtonStyle.Action ? gui.m_craftButton :
            gui.m_tabCraft != null ? gui.m_tabCraft : gui.m_tabUpgrade;
        CreateTextRect("Label", rect, out TMP_Text label);
        ApplyCraftingHeaderButtonLabelStyle(label);
        if (style != CharacterButtonStyle.Control && source != null)
        {
            // Keep the destination's own click handler. Native crafting controls also carry
            // pointer events for starting a craft, which must never run on a character tab.
            ApplyVanillaButtonImage(source, button.image);
            if (source.transition != Selectable.Transition.Animation)
            {
                button.transition = source.transition;
                button.spriteState = source.spriteState;
                button.colors = source.colors;
            }
            if (GetInventoryButtonCaptionTexts<TMP_Text>(source).FirstOrDefault() is { } caption)
            {
                if (caption.font != null)
                {
                    label.font = caption.font;
                    label.fontSharedMaterial = caption.fontSharedMaterial;
                }
                label.fontStyle = caption.fontStyle;
                label.fontSizeMax = caption.enableAutoSizing ? caption.fontSizeMax : caption.fontSize;
                label.fontSizeMin = Mathf.Min(label.fontSizeMin, label.fontSizeMax);
            }
        }
        Color normalLabel = style != CharacterButtonStyle.Control && source != null
            ? GetCraftingActionButtonTextStateColor(source, true) : label.color;
        Color disabledLabel = gui.m_craftButton != null ? GetCraftingActionButtonTextStateColor(gui.m_craftButton, false) : Color.grey;
        Color selectedLabel = style == CharacterButtonStyle.Tab && source != null
            ? GetCraftingActionButtonTextStateColor(source, false) : normalLabel;
        button.BindStyle(label, source, gui.m_craftButton, normalLabel, disabledLabel, selectedLabel);
        button.onClick.AddListener(() =>
        {
            try { click(); }
            catch (Exception error)
            {
                if (_povCharacterView is { } view) FailPathOfValheimanCharacterTab(view, view.Tab, error);
            }
        });
        return button;
    }

    private static void UpdateCharacterNavigation(PovCharacterView view, RectTransform craft)
    {
        RectTransform nav = view.Navigation;
        RectTransform header = view.Gui.m_info;
        nav.position = header != null && header.gameObject.activeInHierarchy
            ? header.TransformPoint(new Vector3(header.rect.xMin, header.rect.yMin - 2f, 0f))
            : craft.TransformPoint(new Vector3(craft.rect.xMin, craft.rect.yMax + 32f, 0f));
        nav.localScale = craft.localScale;
        int mask = 0;
        int count = 0;
        bool canNavigate = PovCharacterCraftTimer(view.Gui) < 0f && PovCharacterDragItem(view.Gui) == null;
        for (int i = 0; i < CharacterNavigationTabs.Length; i++)
        {
            int tab = CharacterNavigationTabs[i];
            if (tab == StatsTab) tab = StatsNavigationTarget(view);
            if (tab != CraftingTab && !CanUseCharacterTab(view, tab)) continue;
            mask |= 1 << i;
            count++;
            bool selected = view.Active ? tab == view.Tab : tab == CraftingTab;
            view.NavigationButtons[i].SetTabState(selected, canNavigate);
        }
        nav.gameObject.SetActive(count > 1 && craft.gameObject.activeInHierarchy);
        float width = craft.rect.width;
        if (view.NavigationMask == mask && view.NavigationWidth == width) return;
        view.NavigationMask = mask;
        view.NavigationWidth = width;
        const float gap = 2f;
        float buttonWidth = Mathf.Clamp((width - (count - 1) * gap) / count, 1f, 90f);
        nav.sizeDelta = new Vector2((buttonWidth + gap) * count - gap, 30f);
        int column = 0;
        for (int i = 0; i < view.NavigationButtons.Length; i++)
        {
            Button button = view.NavigationButtons[i];
            bool visible = (mask & (1 << i)) != 0;
            button.gameObject.SetActive(visible);
            if (visible)
                SetTopLeftRectLayout((RectTransform)button.transform, new Vector2((buttonWidth + gap) * column++, 0f), new Vector2(buttonWidth, 30f));
        }
    }

    private static void LayoutPathOfValheimanCharacter(PovCharacterView view)
    {
        float width = view.Size.x, height = view.Size.y;
        bool chooseStats = view.Tab is StatsTab or PovStatsTab && CanUseCharacterTab(view, StatsTab) && CanUseCharacterTab(view, PovStatsTab);
        float halfWidth = (width - 16f) * .5f;
        for (int i = 0; i < view.StatsChoices.Length; i++)
        {
            CharacterPanelButton choice = view.StatsChoices[i];
            choice.gameObject.SetActive(chooseStats);
            if (!chooseStats) continue;
            choice.SetTabState(view.Tab == (i == 0 ? StatsTab : PovStatsTab), true);
            SetTopLeftRectLayout((RectTransform)choice.transform, new Vector2(8f + i * halfWidth, -8f), new Vector2(halfWidth - 4f, 32f));
        }
        RectTransform page = view.Pages[view.Tab];
        float top = chooseStats ? 48f : 4f;
        SetTopLeftRectLayout(page, new Vector2(8f, -top), new Vector2(width - 16f, height - top - 8f));
        if (view.Native[view.Tab] is { } panel) panel.Fit(Vector2.zero, page.rect.size);
        if (view.Tab == AppearanceTab) view.Gallery?.Layout();
    }

    private static void SetPathOfValheimanCharacter(PovCharacterView view, bool active, int tab)
    {
        if (IsPathOfValheimanAnvilActive(view.Gui)) return;
        if (view.Closing || !CanShowPathOfValheimanCharacter(view.Player) || PovCharacterCraftTimer(view.Gui) >= 0f || PovCharacterDragItem(view.Gui) != null) return;
        if (!active) { view.CharacterSelected = false; ClosePathOfValheimanCharacterUi(); return; }
        if (!CanUseCharacterTab(view, tab)) return;
        if (view.Active && view.Tab == tab) return;
        view.ActionPhase = AppearanceActionPhase.None;
        ResetPathOfValheimanAppearanceCamera();
        ClearPathOfValheimanLookPreview();
        if (!view.Active)
        {
            try
            {
                if (_povEnchantOpen?.Invoke() == true)
                {
                    _povCloseEnchant?.Invoke();
                    PovSelectCraftTab(view.Gui);
                }
            }
            catch (Exception error)
            {
                DisablePovCharacterNavigation(error);
                if (tab == SkillsTab || tab == PovStatsTab) return;
            }
            ClearCraftingQueue();
            CraftingController.ClearHoveredRecipe();
            HideCraftingPinnedTooltips();
            view.OriginalAlpha = view.CraftingGroup.alpha;
            view.OriginalInteractable = view.CraftingGroup.interactable;
            view.OriginalRaycasts = view.CraftingGroup.blocksRaycasts;
        }
        if (view.Native[view.Tab] is { } previous) { previous.Show(false); previous.Closed?.Invoke(); }
        view.Gallery?.ReleaseTarget();
        view.CharacterSelected = view.Active = true; view.Tab = tab; view.Language = -1;
        if (tab is StatsTab or PovStatsTab) view.PreferredStatsTab = tab;
        view.Root.gameObject.SetActive(true);
        SyncCharacterPanelRect(view);
        SyncPathOfValheimanCharacterBackground(view);
        view.Size = view.Root.rect.size;
        LayoutPathOfValheimanCharacter(view);
        for (int i = 0; i < view.Pages.Length; i++)
            view.Pages[i].gameObject.SetActive(i == tab);
        try
        {
            if (tab == AppearanceTab)
            {
                view.Gallery ??= new AppearanceGallery(view);
                view.Gallery.Layout();
                view.Gallery.Refresh();
            }
            else if (tab == StatsTab)
            {
                view.Stats ??= new CharacterStatsPage(view.Pages[tab]);
                view.Stats.Refresh(view.Player);
            }
            else
            {
                if (view.Native[tab] == null)
                {
                    var factory = tab == SkillsTab ? _povSkillsFactory! : _povStatsFactory!;
                    view.Native[tab] = factory.Create(view.Gui, view.Pages[tab], view.NavigationButtons[0].GetComponentInChildren<TMP_Text>(true).font);
                }
                view.Native[tab]!.Fit(Vector2.zero, view.Pages[tab].rect.size);
                view.Native[tab]!.Show(true);
            }
        }
        catch (Exception error) { FailPathOfValheimanCharacterTab(view, tab, error); }
    }

    private static void OpenPathOfValheimanSkills()
    {
        if (_povSkillsFactory == null || !InventoryGui.IsVisible()) return;
        UpdatePathOfValheimanCharacterUi();
        if (_povCharacterView is { Closing: false } view) SelectCharacterNavigation(view, SkillsTab);
    }

    private static bool ValidatePathOfValheimanLookTarget(PovCharacterView view) =>
        NativeTransmogEnabled && CanShowPathOfValheimanCharacter(view.Player) &&
        view.Target != null && IsEquippedAppearanceTarget(view.Player, view.Target) && view.Target.m_gridPos == view.TargetCell &&
        ReferenceEquals(view.Player.GetInventory().GetItemAt(view.TargetCell.x, view.TargetCell.y), view.Target);

    private static void FailPathOfValheimanCharacterTab(PovCharacterView view, int tab, Exception error)
    {
        if (!view.Failed[tab]) Log.LogWarning($"Character tab {tab} disabled for this GUI: {error.GetBaseException().Message}");
        view.Failed[tab] = true;
        try { view.Native[tab]?.Show(false); view.Native[tab]?.Dispose(); }
        catch (Exception cleanup) { Log.LogWarning("PoV character view cleanup: " + cleanup.GetBaseException().Message); }
        view.Native[tab] = null;
        view.Pages[tab].gameObject.SetActive(false);
        view.CharacterSelected = false;
        ClosePathOfValheimanCharacterUi();
        view.Tab = Math.Max(0, FirstCharacterTab(view));
    }

    internal static void SuspendPathOfValheimanCharacterUi()
    {
        ResetPathOfValheimanAppearanceCamera();
        ClearPathOfValheimanLookPreview();
        if (_povCharacterView is not { } view) return;
        view.ActionPhase = AppearanceActionPhase.None;
        view.Closing = true;
        view.Navigation.gameObject.SetActive(false);
        // Keep the rendered page during the inventory outro; do not flash crafting.
        // PoV's own GemHand hooks own settlement of any held gem.
        foreach (var panel in view.Native)
        {
            try { panel?.Closed?.Invoke(); }
            catch (Exception error) { Log.LogWarning("PoV character view closing: " + error.GetBaseException().Message); }
        }
    }

    internal static void ClosePathOfValheimanCharacterUi()
    {
        ResetPathOfValheimanAppearanceCamera();
        ClearPathOfValheimanLookPreview();
        if (_povCharacterView is not { } view) return;
        view.ActionPhase = AppearanceActionPhase.None;
        if (!view.Active && !view.Closing) { if (view.Navigation != null) view.Navigation.gameObject.SetActive(false); return; }
        foreach (var panel in view.Native)
        {
            try { panel?.Show(false); panel?.Closed?.Invoke(); }
            catch (Exception error) { Log.LogWarning("PoV character view hide: " + error.GetBaseException().Message); }
        }
        view.Target = null;
        view.Gallery?.ReleaseTarget();
        if (view.Active && view.CraftingGroup != null)
        {
            view.CraftingGroup.alpha = view.OriginalAlpha;
            view.CraftingGroup.interactable = view.OriginalInteractable;
            view.CraftingGroup.blocksRaycasts = view.OriginalRaycasts;
        }
        view.Active = view.Closing = false; view.Language = -1;
        if (view.Root != null) view.Root.gameObject.SetActive(false);
        if (view.Navigation != null) view.Navigation.gameObject.SetActive(false);
    }

    internal static void ClearPathOfValheimanCharacterUi()
    {
        ResetPathOfValheimanAppearanceCamera();
        _povAppearanceCameraFailedView = null;
        if (_povCharacterView is not { } view) return;
        ClosePathOfValheimanCharacterUi();
        foreach (var panel in view.Native)
        {
            try { panel?.Dispose(); }
            catch (Exception error) { Log.LogWarning("PoV character view disposal: " + error.GetBaseException().Message); }
        }
        if (view.OwnGroup && view.CraftingGroup != null) UnityEngine.Object.Destroy(view.CraftingGroup);
        if (view.Root != null) UnityEngine.Object.Destroy(view.Root.gameObject);
        if (view.Navigation != null) UnityEngine.Object.Destroy(view.Navigation.gameObject);
        _povCharacterView = null;
    }

}

[HarmonyPatch(typeof(InventoryGui), "Awake")]
internal static class AppearancePanelBaselinePatch
{
    private static void Prefix(InventoryGui __instance) => InventorySlotsPlugin.CaptureAppearancePanelBaseline(__instance);
}
