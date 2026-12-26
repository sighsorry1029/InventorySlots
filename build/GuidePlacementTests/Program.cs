using System;
using UnityEngine;
#if INVENTORY_SLOTS
using Guide = InventorySlots.InventorySlotsPlugin;
#else
using Guide = InventoryActions.InventoryActionsPlugin;
#endif

internal static class Program
{
    private static int _checks;
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        _checks++;
    }
    private static void Equal(Rect a, Rect b, string name) => Check(
        Math.Abs(a.xMin - b.xMin) < .001 && Math.Abs(a.yMin - b.yMin) < .001 &&
        Math.Abs(a.width - b.width) < .001 && Math.Abs(a.height - b.height) < .001, name);
    private static RectTransform Panel(RectTransform parent, Vector2 size, Vector2 anchor, Vector2 position) =>
        new() { parent = parent, Size = size, Anchor = anchor, Pivot = anchor, anchoredPosition = position };

    private sealed class Fixture
    {
        public readonly RectTransform Hud = new() { Size = new(1920, 1080) };
        public readonly RectTransform Canvas = new() { Size = new(1920, 1080) };
        public readonly InventoryGui Gui = new();
        public readonly RectTransform Quick;
        public Fixture()
        {
            Gui.m_player = Panel(Canvas, new(550, 400), new(0, 1), new(40, -40));
            Gui.m_info = Panel(Canvas, new(550, 130), new(1, 1), new(-40, -40));
            Gui.m_crafting = Panel(Canvas, new(550, 750), new(1, 1), new(-40, -200));
            Quick = Panel(Canvas, new(200, 180), new(0, 1), new(620, -680));
#if INVENTORY_SLOTS
            var equipment = Panel(Gui.m_player, new(190, 350), new(0, 1), new(560, 0));
            var rail = Panel(Gui.m_crafting, new(35, 500), new(0, 1), new(-40, 0));
            Guide.ExtraPanels(equipment, Quick, rail);
#endif
            // Move a native stat panel under Player, as InventorySlots does.
            Gui.m_armor = Panel(Gui.m_player, new(60, 80), new(0, 1), new(560, 0));
            Gui.m_repairPanel = Panel(Gui.m_crafting, new(30, 80), new(0, 1), new(-32, -100));
            InventoryGui.instance = Gui;
            Guide.Awake(Gui);
        }
        public void Slide(float progress)
        {
            Gui.m_player!.anchoredPosition = new(40, -40 + 390 * progress);
            Gui.m_info!.anchoredPosition = new(-40, -40 + 390 * progress);
            Gui.m_crafting!.anchoredPosition = new(-40 + 670 * progress, -200);
            Quick.anchoredPosition = new(620, -680 - 2000 * progress);
        }
        public void Settled()
        {
            Slide(0);
            Gui.Animator!.Visible = true;
            Gui.Animator.State = new("inventory_show", 1);
        }
    }

    private static void CheckSizing()
    {
        var hud = new RectTransform { Size = new(1920, 1080) };
        var root = new RectTransform();
        var title = new TMPro.TMP_Text();
        var body = new TMPro.TMP_Text();
        Rect area = Guide.Area(hud);
        Check(area.xMin == -48 && area.xMax == 720 && Math.Abs(area.yMin - 21.6f) < .01f, "Guide viewport");
        const string shortGuide = "Guide\nShort text";
        string longGuide = "Guide\n" + new string('a', 1250);
        Check(Guide.Layout(hud, root, title, body, shortGuide) && body.fontSize == 22 && title.fontSize == 24 &&
            body.lineSpacing == 4 && body.paragraphSpacing == 15 && body.Measures == 1, "Start at full size");
        Check(Guide.Layout(hud, root, title, body, longGuide) && body.fontSize == 21 && body.Measures == 3 &&
            root.Size.y <= area.height && body.rectTransform.Size.x == 720, "Use the largest fitting wrapped size");
        Check(Guide.Layout(hud, root, title, body, longGuide) && body.Measures == 3, "Cache unchanged measurements");
        hud.Size = new(1920, 1440);
        Check(Guide.Layout(hud, root, title, body, longGuide) && body.fontSize == 22, "Regrow when height permits");
        hud.Size = new(1920, 1080);
        var map = Panel(hud, new(300, 200), new(1, 1), new(-40, -40));
        Minimap.instance = new() { m_mapImageSmall = new() { rectTransform = map } };
        Check(Guide.Layout(hud, root, title, body, longGuide) && root.localPosition.x == 608 &&
            root.Size.x <= Guide.Area(hud).width && body.fontSize < 21, "Reserve a gap left of the small map");
        map.anchoredPosition = new(-40, -600);
        Equal(area, Guide.Area(hud), "Lower map does not constrain the guide");
        Minimap.instance = null;
        int before = body.Measures;
        Check(Guide.Layout(hud, root, title, body, longGuide, true, 160) && !body.gameObject.activeSelf &&
            body.Measures == before && root.Size.x < area.width && title.rectTransform.Size.x >= 60,
            "Collapsed controller header skips body measurements and reserves toggle width");
        Check(Guide.Layout(hud, root, title, body, shortGuide) && body.gameObject.activeSelf &&
            body.fontSize == 22, "Expand with fresh text");
        Check(Guide.Layout(hud, root, title, body, "Guide\n" + new string('x', 20000)) &&
            body.overflowMode == TMPro.TextOverflowModes.Ellipsis && root.Size.y <= area.height,
            "Extreme translations remain inside the guide");
        Check(Guide.Layout(hud, root, title, body, shortGuide) && body.fontSize == 22 &&
            body.overflowMode == TMPro.TextOverflowModes.Overflow, "Restore layout after overflow");
    }

    private static void CheckWrapping()
    {
        var hud = new RectTransform { Size = new(1920, 1440) };
        var root = new RectTransform();
        var title = new TMPro.TMP_Text();
        var body = new TMPro.TMP_Text();
        void Expect(string text, int columns, params string[] expected)
        {
            hud.Size = new((columns * 11 + 28) * 2.5f, 1440);
            Check(Guide.Layout(hud, root, title, body, "Title\n" + text) && body.fontSize == 22 &&
                System.Linq.Enumerable.SequenceEqual(body.Lines, expected),
                text + " => " + string.Join(" | ", body.Lines));
        }
        const string sentences = "Store matching items. Favorites keep their target.";
        Expect(sentences, 56, sentences);
        Expect(sentences, 34, "Store matching items.", "Favorites keep their target.");
        int measured = body.Measures;
        Check(Guide.Layout(hud, root, title, body, "Title\n" + sentences) && body.Measures == measured,
            "Unchanged guide skips clause measurements");
        Expect("상자에 보관. 즐겨찾기는 목표량 유지", 16, "상자에 보관.", "즐겨찾기는 목표량 유지");
        Expect("주변 상자에서 즐겨찾기 스택 보충", 10, "주변 상자에서", "즐겨찾기 스택", "보충");
        Expect("Choose a slot; press to sort", 19, "Choose a slot;", "press to sort");
        Expect("Pin tooltip → Press Enter", 18, "Pin tooltip", "→ Press Enter");
        Expect("Pin item → Press Enter to send", 11, "Pin item", "→ Press", "Enter to", "send");
        Expect("보충 대상 · 자동 줍기 제외", 13, "보충 대상", "· 자동 줍기 제외");
        Expect("보충 대상 · <color=#FFA94D>자동 줍기 제외</color>", 8, "보충 대상", "· 자동", "줍기 제외");
        Expect("Press <color=#FFA94D>[Alt + Mouse1]</color> now", 16, "Press", "[Alt + Mouse1]", "now");
        Check(body.text.Contains("<color=#FFA94D><nobr>[Alt + Mouse1]</nobr></color>"), "Keep binding color");
        Expect("Use <color=#FFA94D>[Hold Alt+E]</color>\nSecond action", 15, "Use", "[Hold Alt+E]", "Second action");
        Expect("Select [LT + X] to sort", 12, "Select", "[LT + X]", "to sort");
        Expect("Go; [LT + X] to sort this chest", 14, "Go; [LT + X]", "to sort this", "chest");
        Expect("1234567890 12345 abc\n1234567890", 10, "1234567890", "12345", "abc", "1234567890");
        Expect("12345678901234567890", 10, "1234567890", "12345678", "90");

        const string marked = "a를 하려면, b를 추가하고{wrap}c를 해제한 다음 d를 활성화하면 된다.";
        Expect(marked, 38, marked.Replace("{wrap}", " "));
        Expect(marked, 37, "a를 하려면, b를 추가하고", "c를 해제한 다음 d를 활성화하면 된다.");
        Check(body.text.Contains('\u2028') && !body.text.Contains('\n'), "Continue without paragraph spacing");
        measured = body.Measures;
        Check(Guide.Layout(hud, root, title, body, "Title\n" + marked) && body.Measures == measured,
            "Cache the chosen translation break");
        Expect("Use <color=#FFA94D>[Alt + Mouse1]</color>{wrap}to sort this chest\nUp{wrap}or down", 24,
            "Use [Alt + Mouse1]", "to sort this chest", "Up or down");
        Check(body.text.Contains("<color=#FFA94D><nobr>[Alt + Mouse1]</nobr></color>\u2028") &&
            body.text.Contains("</indent>\n<indent=16>"), "Keep key styling and distinct guide rows");
        Expect("보충:{wrap}주변 상자에서 즐겨찾기 스택 보충", 10, "보충:", "주변 상자에서", "즐겨찾기 스택", "보충");
        Expect("Pin{wrap}→ Click{wrap}→ Send", 12, "Pin", "→ Click", "→ Send");
        hud.Size = new(620, 285); // 220 wide, 40 high: one line fits at 20, two won't fit at 21.
        Check(Guide.Layout(hud, root, title, body, "Title\n1234567890{wrap}1234567890") &&
            body.fontSize == 20 && body.Lines.Length == 1 && body.Lines[0] == "1234567890 1234567890",
            "Re-evaluate breaks when fitting the guide to a smaller font");
    }

    private static void Main()
    {
        CheckSizing();
        CheckWrapping();
        Check(Guide.Settled(null), "No animator permits live anchor capture");
        var animation = new Animator { Visible = true, State = new("inventory_show", 1) };
        Check(Guide.Settled(animation), "Completed native show permits anchor capture");
        animation.Visible = false;
        Check(!Guide.Settled(animation), "Closing before animator evaluation forbids anchor capture");
        animation.Visible = true;
        animation.State = new("inventory_hidden", 3);
        Check(!Guide.Settled(animation), "Rapid reopen forbids anchor capture");
        animation.State = new("inventory_show", .99f);
        Check(!Guide.Settled(animation), "Partial native slide forbids anchor capture");
        animation.State = new("inventory_show", 1);
        animation.Transition = true;
        Check(!Guide.Settled(animation), "Transition forbids anchor capture");
        animation.isActiveAndEnabled = false;
        Check(Guide.Settled(animation), "Disabled animator permits current pose");
        animation.isActiveAndEnabled = true;
        animation.runtimeAnimatorController = null;
        Check(Guide.Settled(animation), "No controller permits current pose");

        var f = new Fixture();
        Rect initial = Guide.Area(f.Hud);
        Check(initial.width > 160 && initial.yMax == 500, "Initial guide has readable space and a fixed top inset");
        foreach (string state in new[] { "inventory_hidden", "inventory_show", "inventory_hide" })
        {
            f.Gui.Animator!.Visible = state == "inventory_show";
            for (int i = 0; i <= 10; i++)
            {
                f.Gui.Animator.State = new(state, i / 11f);
                f.Slide(i / 10f);
                Equal(initial, Guide.Area(f.Hud), state + " frame " + i);
            }
        }
        // Show has changed the bool but the previous hidden state still runs.
        f.Gui.Animator!.Visible = true;
        f.Gui.Animator.State = new("inventory_hidden", 3);
        Equal(initial, Guide.Area(f.Hud), "Rapid reopen before animator evaluation");
        f.Gui.Animator.State = new("inventory_show", 2);
        f.Gui.Animator.Visible = false;
        Equal(initial, Guide.Area(f.Hud), "Hide before animator evaluation");
        f.Gui.Animator.Visible = true;
        f.Gui.Animator.Transition = true;
        Equal(initial, Guide.Area(f.Hud), "Transition must not record intermediate pose");
        f.Gui.Animator.Transition = false;
        f.Settled();
        Equal(initial, Guide.Area(f.Hud), "Completed show");
        Check(f.Gui.Lookups == 1, "Animator lookup is cached");

#if INVENTORY_SLOTS
        // Freely positioned quick slots must not resize the fixed guide, even
        // when they are below it, dragged across the screen, or animating out.
        foreach (Vector2 position in new[] { new Vector2(1000, -680), new Vector2(1100, -40), new Vector2(1200, -2680) })
        {
            f.Quick.anchoredPosition = position;
            Equal(initial, Guide.Area(f.Hud), "Quick-slot position does not change guide bounds: " + position);
        }
        f.Quick.Size = new(500, 350);
        Equal(initial, Guide.Area(f.Hud), "Quick-slot size does not change guide bounds");
        f.Quick.Size = new(200, 180);
        f.Settled();
#endif

        // Panels can overlap the guide, but never move it or reflow its text.
        f.Gui.m_crafting!.anchoredPosition = new(-100, -200);
        Rect moved = Guide.Area(f.Hud);
        Equal(initial, moved, "Settled crafting position does not change guide bounds");
        f.Gui.Animator.Visible = false;
        f.Slide(1);
        Equal(moved, Guide.Area(f.Hud), "Close retains the edited settled pose");
        f.Gui.m_crafting.Size = new(600, 750);
        Equal(initial, Guide.Area(f.Hud), "Crafting width does not change guide bounds");
        foreach (RectTransform? panel in new[] { f.Gui.m_player, f.Gui.m_info, f.Gui.m_armor as RectTransform, f.Gui.m_repairPanel as RectTransform })
        {
            panel!.anchoredPosition = new(0, 0);
            panel.Size = new(1920, 1080);
            Equal(initial, Guide.Area(f.Hud), "Overlapping native panel does not change guide bounds");
        }
#if INVENTORY_SLOTS
        var coveringPanel = Panel(f.Canvas, new(1920, 1080), new(0, 1), new(0, 0));
        Guide.ExtraPanels(coveringPanel, coveringPanel, coveringPanel);
        Equal(initial, Guide.Area(f.Hud), "Equipment, quick slots and crafting rail can overlap the guide");
#endif

        // Inventory transforms must not affect placement.
        f = new Fixture();
        f.Canvas.Size = f.Hud.Size = new(2560, 1440);
        f.Canvas.Scale = new(.9f, .9f);
        f.Hud.Scale = new(1.1f, 1.1f);
        Rect resized = Guide.Area(f.Hud);
        Check(resized.xMax > initial.xMax && resized.yMax > initial.yMax, "Guide follows resized HUD viewport");
        f.Slide(.75f);
        Equal(resized, Guide.Area(f.Hud), "Live anchors and parent transforms while animating");
        f.Settled();
        Equal(resized, Guide.Area(f.Hud), "Same layout after resize finishes opening");
        f.Gui.Animator!.Visible = false;
        f.Canvas.Rotation = .04f;
        Rect rotated = Guide.Area(f.Hud);
        Equal(resized, rotated, "Inventory canvas rotation does not move the guide");
        f.Slide(.5f);
        // The independent quick-slot motion is vertical in inventory space;
        // rotation intentionally moves it horizontally in HUD space as well.
        f.Quick.anchoredPosition = new(620, -680);
        Equal(rotated, Guide.Area(f.Hud), "Native descendant correction under rotated ancestors");

        // Different HUD and inventory owners cannot inherit a previous pose.
        var old = f.Gui;
        f = new Fixture();
        Guide.Destroy(old);
        f.Slide(1);
        Equal(initial, Guide.Area(f.Hud), "Old GUI destruction does not clear new owner's cache");
        Guide.Destroy(f.Gui);
        Guide.ClearFeatureGuideLayout();
        f = new Fixture();
        Equal(initial, Guide.Area(f.Hud), "GUI recreation resets all captured positions");

        foreach (int mode in new[] { 0, 1, 2 })
        {
            f = new Fixture();
            if (mode == 0) f.Gui.Animator = null;
            if (mode == 1) f.Gui.Animator!.isActiveAndEnabled = false;
            if (mode == 2) f.Gui.Animator!.runtimeAnimatorController = null;
            Guide.Awake(f.Gui);
            f.Gui.m_info!.anchoredPosition = new(-40, -90);
            f.Gui.m_player!.anchoredPosition = new(40, -90);
            Equal(initial, Guide.Area(f.Hud), "Unanimated UI layout does not move the guide " + mode);
        }
        f = new Fixture();
        f.Gui.m_player = f.Gui.m_info = f.Gui.m_crafting = null;
        Equal(initial, Guide.Area(f.Hud), "Missing optional panels do not move the guide");
        InventoryGui.instance = null;
        Equal(initial, Guide.Area(f.Hud), "Guide area does not require an inventory GUI");
#if INVENTORY_SLOTS
        QuickSlotHudTests.Run();
#endif
        Console.WriteLine($"Guide placement: {_checks} checks passed ({typeof(Guide).Namespace}).");
    }
}
