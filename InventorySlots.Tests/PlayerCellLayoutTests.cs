using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class PlayerCellLayoutTests
{
    public static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "PlayerGridCellLayout.cs")))
            root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        string code = File.ReadAllText(Path.Combine(root.FullName, "PlayerGridCellLayout.cs"));
        string Methods(string file, params string[] names) => string.Concat(
            CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot()
                .DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(m => names.Contains(m.Identifier.ValueText)).Select(m => m.ToFullString()));
        string update = Methods("InventoryUiController.cs", "UpdateInventoryGridUi") +
            Methods("InventoryRows.cs", "UpdatePlayerInventoryScroll", "HandlePlayerInventoryExpandableWheel",
                "IsMouseOverPlayerInventory", "ContainerOwnsRowScroll", "GetLastExpandableInventoryRows", "SetExpandableInventoryRows") +
            Methods("InventoryHoverTooltipScroll.cs", "HasScrollableInventoryTooltip") +
            Methods("UiLayout.cs", "RectContainsScreenPoint");
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("PlayerCellsContract",
            new[] { CSharpSyntaxTree.ParseText(code), CSharpSyntaxTree.ParseText(Host.Replace("/* GRID CONTROLLER */", update)) }, refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var dll = new MemoryStream();
        var result = compilation.Emit(dll);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(dll.ToArray()).GetType("InventorySlots.InventorySlotsPlugin")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException e) { throw e.InnerException!; }
    }

    // Execute the production binding and stable passes. Count geometry and UI
    // writes at the Unity boundary, including changes made without growing a list.
    private const string Host = """
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using ItemData = Item;
namespace HarmonyLib {
    public static class AccessTools {
        public delegate ref F FieldRef<T,F>(T obj);
        public static FieldRef<T,F> FieldRefAccess<T,F>(string field) {
            var dm=new DynamicMethod("version",typeof(F).MakeByRefType(),new[]{typeof(T)},typeof(AccessTools),true);
            var il=dm.GetILGenerator(); il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldflda,typeof(T).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance)!);
            il.Emit(OpCodes.Ret); return (FieldRef<T,F>)dm.CreateDelegate(typeof(FieldRef<T,F>));
        }
    }
}
namespace UnityEngine {
    public record struct Vector3(float x,float y,float z) {
        public static Vector3 one=>new(1,1,1);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
    }
    public record struct Quaternion(int value) { public static Quaternion identity=>default; }
    public record struct Vector2(float x,float y);
    public record struct Rect(float height,float yMax=0,float width=512) {
        public float yMin { get=>yMax-height; set=>height=yMax-value; }
        public bool Contains(Vector2 p)=>p.x>=0 && p.x<width && p.y>=yMin && p.y<yMax;
    }
    public static class Mathf {
        public static bool Approximately(float a,float b)=>Math.Abs(a-b)<.001f;
        public static float Abs(float value)=>Math.Abs(value);
        public static int Clamp(int value,int min,int max)=>Math.Clamp(value,min,max);
    }
    public class RectTransform {
        public enum Axis { Vertical }
        public RectTransform? parent;
        public GameObject gameObject=new(); public Rect rect;
        public void SetSizeWithCurrentAnchors(Axis axis,float size)=>rect=new(size);
        public Vector3 localPosition, localScale=Vector3.one; public Quaternion localRotation;
        public Vector3 lossyScale=>localScale;
        public ScrollRect? ScrollOwner;
        public int OwnerLookups;
        public T? GetComponentInParent<T>() where T:class { OwnerLookups++; return ScrollOwner as T; }
        public Vector2 InverseTransformPoint(Vector2 p)=>new((p.x-localPosition.x)/localScale.x,(p.y-localPosition.y)/localScale.y);
        public void SetParent(RectTransform? p,bool world)=>parent=p;
    }
}
public record struct Vector2i(int x,int y);
public class Humanoid { public Inventory Inventory=new(); public Inventory GetInventory()=>Inventory; }
public class Player : Humanoid { }
public class Item { public Vector2i m_gridPos; }
public class Inventory {
    public readonly List<Item> Items=new(); public List<Item> GetAllItems()=>Items;
    public int GetHeight()=>4; public int GetWidth()=>4;
}
public class GameObject { public bool activeSelf=true; public bool activeInHierarchy=>activeSelf; }
public class Scrollbar { public bool isActiveAndEnabled=true; public object transform=new RectTransform(); }
public class ScrollRect {
    public bool isActiveAndEnabled=true, vertical=true;
    public float scrollSensitivity=1f;
    public RectTransform? viewport,content; public object transform=new RectTransform();
    public Scrollbar? verticalScrollbar;
}
public class UITooltip { public static UITooltip? m_current; public static GameObject? m_tooltip; }
public class InventoryGui {
    public static InventoryGui instance=new(); public static bool IsVisible()=>true;
    public InventoryGrid? m_playerGrid,m_containerGrid;
    public InventoryGrid? ContainerGrid=>m_containerGrid;
    public RectTransform? m_player,m_container;
}
public class InventoryGrid {
    public RectTransform m_gridRoot=new(); public List<InventoryElement> m_elements=new(); public float m_elementSpace=64;
}
public class TestIcon { public RectTransform rectTransform=new(); }
public class Tooltip { public string m_text="",m_topic=""; }
public class InventoryElement {
    public GameObject gameObject=new(); public RectTransform transform=new();
    public bool m_used; public Tooltip m_tooltip=new(); public TestIcon m_icon=new();
    public CellCache Cache=new(); public bool Mark,Pin;
}
public class CellCache { public Action? PlayerGridLayoutChanged; public bool WatchCellDimensions; }
public enum SlotKind { Equipment, Quick }
public class SlotDefinition { public bool Small; public SlotKind Kind; public string? PovCell; }
namespace InventorySlots {
public sealed partial class InventorySlotsPlugin {
    static class InventoryDefinitions { internal static int SlotDefinitionVersion; }
    static readonly List<SlotDefinition> SlotDefinitions=new(),FullEquipmentPanelSlots=new(),SmallEquipmentPanelSlots=new(),PovVisibleActions=new();
    static readonly HashSet<Vector2i> FavoriteSlots=new();
    static class PinnedTooltips { internal static class Inventory { internal static Vector2i[] Positions=new Vector2i[2]; } }
    const int PinnedTooltipSlotCount=2; const float SmallEquipmentSlotScale=.5f;
    static int GeometryWrites,Bindings,WalletUpdates,Pins; static Vector2i Recovery;
    static Vector2i? External;
    static int GetVisibleInventoryPinMask(InventoryGrid g)=>Pins;
    static CellCache GetInventoryGridElementUiCache(InventoryElement e)=>e.Cache;
    static bool IsPathOfValheimanWalletSlot(SlotDefinition s)=>s.PovCell=="wallet";
    static bool IsSmallEquipmentPanelSlot(SlotDefinition s)=>s.Small;
    static bool IsEquipmentPanelSlot(SlotDefinition s)=>s.Kind==SlotKind.Equipment;
    static bool TryGetBetterArcheryQuiverApi(out object? api) { api=null; return External.HasValue; }
    static bool IsManagedQuiverSlot(Vector2i pos) => pos.y==5 && (uint)pos.x<3;
    static bool IsExternalReservedCell(Vector2i p,bool includeRestockableSlots)=>p==External;
    static bool ShouldShowLockedInventoryCellForRecovery(Player p,Inventory i,Vector2i pos)=>pos==Recovery;
    static void SetLocalPositionIfChanged(RectTransform r,Vector3 pos) { GeometryWrites++; r.localPosition=pos; }
    static void SetInventoryCellActive(GameObject go,bool active)=>go.activeSelf=active;
    static void HidePlayerGridCell(InventoryElement e,bool clearBinding=false) { e.gameObject.activeSelf=false;e.m_used=true;e.Mark=false;e.Pin=false; }
    static Vector3 GetSmallEquipmentPanelPosition(int index,float spacing,Rect rect)=>new(index*spacing,0,0);
    static Vector3 GetCustomSlotPanelElementPosition(int index,float spacing)=>new(index*spacing,0,0);
    static Vector3 GetPathOfValheimanActionPosition(int index,float spacing)=>new(index*spacing,0,0);
    static Vector3 GetQuickSlotPanelElementPosition(int index,float spacing)=>new(index*spacing,0,0);
    static bool UpdateEquipmentSlotElementState(InventoryElement e,Player p,Inventory i,SlotDefinition s,Vector2i pos)=>false;
    static bool IsOccupiedSlot(Inventory i,SlotDefinition s)=>false;
    static void SetEmptySmallEquipmentSlotTooltip(InventoryElement e,SlotDefinition s)=>e.m_tooltip.m_text="empty";
    static void UpdateSlotBindingLabel(InventoryElement e,SlotDefinition s,bool hide)=>Bindings++;
    static void UpdateFavoriteBorder(InventoryElement e,Player p,Inventory i,Vector2i pos)=>e.Mark=FavoriteSlots.Contains(pos);
    static void UpdateInventoryPinnedTooltipBorder(InventoryGrid g,InventoryElement e,Vector2i pos,int pins)=>e.Pin=(pins&1)!=0&&PinnedTooltips.Inventory.Positions[0]==pos;
    static void LayoutPathOfValheimanWallet(InventoryGrid g,InventoryElement e,Player p,Inventory i,SlotDefinition s,Vector3 origin,int rows,int pins) { WalletUpdates++;e.Mark=false;e.m_used=true; }
    /* GRID CONTROLLER */
    static bool HidePanels, Dragging;
    static bool AreAppearanceSlotPanelsHidden(InventoryGui gui) => HidePanels && gui == InventoryGui.instance;
    static bool IsInventoryClosingLayoutPending(InventoryGui gui)=>false;
    static int UsableRows=2, FixedRows=3;
    static int GetUsableRegularRows(Player player)=>UsableRows;
    static int GetFixedRegularRows()=>FixedRows;
    static class InventorySlotSafetyCore { internal static int GetRecoveryDisplayRows(int rows,int y)=>Math.Max(rows,y+1); }
    const int BaseRows=4,MaxSupportedExtraRows=5;
    static bool UseExpandableInventoryRows()=>true;
    static int GetInventoryViewportRows(int rows)=>Math.Min(rows,InventoryPanels.LastExpandableInventoryRows);
    static void EnsureLastExpandableInventoryRowsLoaded() { }
    static void SaveLastExpandableInventoryRows() { }
    static bool IsGamepadUiScrollActive()=>Pad!=0;
    static Vector2 Mouse;
    static Vector2 GetUiMousePosition()=>Mouse;
    enum UiScrollInputMode { Discrete }
    static float Wheel,Pad;
    static float GetUiScrollDelta(UiScrollInputMode mode,bool allowGamepad=true)=>Wheel!=0 ? Wheel : allowGamepad ? Pad : 0;
    static bool IsUnityNull(object? value)=>value==null;
    static bool _inventoryHoverTooltipNeedsScroll;
    static bool IsInventoryContainerTooltipSource(UITooltip tooltip)=>true;
    static bool HasTooltipScrollRect(GameObject? tooltip)=>false;
    static Vector3 GetGridOrigin(InventoryGrid grid)=>default;
    static readonly List<SlotDefinition> QuickSlots=new();
    static List<SlotDefinition> GetQuickPanelSlots(Player player)=>QuickSlots;
    static class InventoryPanels {
        internal static int LastExpandableInventoryRows=5;
        internal static readonly RectTransform CustomSlotPanels=new(),QuickSlotPanels=new();
        internal static Vector3 EquipmentSlotsPanelRuntimeOffset;
    }
    const string CustomSlotPanelName="equipment",QuickSlotPanelName="quick";
    static RectTransform EnsureSlotPanel(InventoryGrid grid,string name,RectTransform root) {
        root.gameObject.activeSelf=true; return root;
    }
    static RectTransform? DisableSlotPanel(InventoryGrid grid,string name,RectTransform root) {
        root.gameObject.activeSelf=false; return null;
    }
    static bool UpdateInventoryPanelDragging()=>Dragging;
    static bool TryUpdateDraggedInventoryPanelPositionOnly(InventoryGrid grid,Vector3 origin,int width)=>true;
    static void HideInventorySideHints() { }
    static void UpdateInventoryPanelSlots(Player player,Inventory inventory,int quickSlots) { }
    static void UpdateItemRuleUi(InventoryGui gui,Vector3 origin,int rows) { }
    static void UpdatePlayerInventoryPanelBackground(int rows) { }
    static void UpdateContainerPanelPosition(int rows,float spacing) { }
    static void PrepareWalletFrame(InventoryGrid grid) { }
    static void EnsureFavoritesLoaded(Player player) { }
    const int _equipmentPanelColumns=1,_equipmentPanelRows=1,_povQuickColumns=1,_povQuickContentRows=1;
    static Vector3 GetSidePanelBasePosition(Vector3 origin,int width,float spacing)=>default;
    static Vector3 GetQuickSlotPanelDisplayOffset(float spacing)=>default;
    static int GetSmallEquipmentPanelRows()=>1;
    static void UpdateVanillaPanelBackground(RectTransform panel,float width,float height) { }
    static void UpdatePlayerStatPanels(RectTransform panel,int cols,float spacing) { }
    static void RestorePlayerStatPanels() { }
    static void PositionQuickSlotPanel(InventoryGrid grid,RectTransform panel,Vector3 position,float spacing) { }
    static void UpdateInventorySideHints(InventoryGrid grid,Vector3 origin,float spacing,int rows) { }
    static void UpdateInventoryActionPanels(InventoryGrid grid,Player player,Vector3 origin,int rows) { }
    static void EnsureInventoryPinnedTooltipHandlers(InventoryGrid? grid) { }
    static void UpdateInventoryPinnedTooltipGridBorders(InventoryGrid? grid) { }
    static void UpdateContainerWeightPanelPosition() { }
    public static void Check() {
        void Expect(bool ok,string message) { if (!ok) throw new Exception(message); }
        var grid=new InventoryGrid(); var player=new Player(); var inventory=new Inventory();
        var eq=new RectTransform(); var quick=new RectTransform(); var quickSlots=new List<SlotDefinition>();
        for (int i=0;i<16;i++) grid.m_elements.Add(new InventoryElement());
        var a=new SlotDefinition(); var b=new SlotDefinition();
        SlotDefinitions.AddRange(new[]{a,b,new SlotDefinition{PovCell="wallet"}});
        FullEquipmentPanelSlots.AddRange(new[]{a,b});
        int viewport=1,total=2;
        void Tick()=>UpdatePlayerGridCells(grid,player,inventory,default,4,3,2,total,viewport,eq,quick,quickSlots);
        Tick(); int start=GeometryWrites;
        Expect(start==6 && Bindings==2 && !grid.m_elements[6].gameObject.activeSelf,"initial geometry");
        grid.m_elements[6].m_used=false; Tick();
        Expect(start==GeometryWrites && Bindings==4 && grid.m_elements[6].m_used && WalletUpdates==2,"stable layout still projects native resets and active equipment");
        FavoriteSlots.Add(new(0,0)); FavoriteSlots.Add(new(2,3)); Pins=1; PinnedTooltips.Inventory.Positions[0]=new(1,0); Tick();
        Expect(grid.m_elements[0].Mark && grid.m_elements[1].Pin && !grid.m_elements[14].Mark && GeometryWrites==start,"favorite and pin updates without binding geometry; wallet keeps its own border");
        FavoriteSlots.Remove(new(0,0)); PinnedTooltips.Inventory.Positions[0]=new(2,0); Tick();
        Expect(!grid.m_elements[0].Mark && !grid.m_elements[1].Pin && grid.m_elements[2].Pin,"old markers cleared");
        var replacement=new InventoryElement(); grid.m_elements[1]=replacement;
        Tick(); Expect(replacement.transform.parent==grid.m_gridRoot && GeometryWrites>start,"same-count middle element replacement");
        viewport=2; Tick(); Expect(grid.m_elements[6].gameObject.activeSelf,"viewport expansion");
        FullEquipmentPanelSlots.Reverse(); Tick(); Expect(grid.m_elements[12].transform.localPosition.x==64,"equal-count ordered slot replacement");
        b.Small=true; FullEquipmentPanelSlots.Remove(b); SmallEquipmentPanelSlots.Add(b); Tick();
        Expect(grid.m_elements[13].transform.localScale==Vector3.one*.5f && grid.m_elements[13].m_tooltip.m_text=="empty","small slot tooltip and sizing");
        Recovery=new(1,2); var recoverItem=new Item{m_gridPos=Recovery}; inventory.Items.Add(recoverItem);
        total=viewport=3; Tick();
        Expect(grid.m_elements[9].gameObject.activeSelf && !grid.m_elements[10].gameObject.activeSelf,"recovery row");
        start=GeometryWrites; Tick(); Expect(start==GeometryWrites,"unchanged occupied locked row reuses geometry");
        External=new(0,2); Tick(); Expect(grid.m_elements[8].gameObject.activeSelf,"empty externally reserved cell is exposed inside recovery extent");
        start=GeometryWrites; Tick(); Expect(start==GeometryWrites,"stable external reservation uses cached geometry");
        External=new(3,2); Tick(); Expect(!grid.m_elements[8].gameObject.activeSelf && grid.m_elements[11].gameObject.activeSelf,"empty external reservation moves");
        Recovery=new(2,2); recoverItem.m_gridPos=Recovery; Tick();
        Expect(!grid.m_elements[9].gameObject.activeSelf && grid.m_elements[10].gameObject.activeSelf,"unversioned recovery slots remain live");
        total=viewport=2; Tick();
        replacement.transform.SetParent(quick,false); replacement.Cache.PlayerGridLayoutChanged!(); Tick();
        Expect(replacement.transform.parent==grid.m_gridRoot,"externally reparented cell");
        replacement.transform.localPosition=default;
        for (int i=0;i<16;i++) Tick();
        Expect(replacement.transform.localPosition.x==64,"external coordinate change reconciled");
        viewport=1; Tick(); grid.m_elements[6].transform.SetParent(quick,false);
        for (int i=0;i<16;i++) Tick();
        Expect(grid.m_elements[6].transform.parent==grid.m_gridRoot,"inactive viewport cell reparent reconciled without Unity callbacks");

        var quickSlot = new SlotDefinition { Kind = SlotKind.Quick };
        SlotDefinitions.Add(quickSlot); QuickSlots.Add(quickSlot);
        player.Inventory=inventory; InventoryGui.instance.m_playerGrid=grid;
        var equipmentRoot=InventoryPanels.CustomSlotPanels; var quickRoot=InventoryPanels.QuickSlotPanels;
        UpdateInventoryGridUi(grid,player);
        var equipmentCell = grid.m_elements[12];
        var quickCell = grid.m_elements[15];
        Expect(equipmentCell.transform.parent == equipmentRoot && quickCell.transform.parent == quickRoot,
            "Equipment and quick cells initially belong to their inventory panels");
        HidePanels = Dragging = true; FavoriteSlots.Add(new(1,0));
        UpdateInventoryGridUi(grid,player);
        Expect(!equipmentRoot.gameObject.activeSelf && !quickRoot.gameObject.activeSelf &&
            !equipmentCell.gameObject.activeSelf && !quickCell.gameObject.activeSelf &&
            replacement.gameObject.activeSelf && replacement.Mark && replacement.transform.parent == grid.m_gridRoot,
            "Hiding both inventory panels during a drag still updates regular inventory cells");
        HidePanels = Dragging = false; UpdateInventoryGridUi(grid,player);
        Expect(equipmentCell.gameObject.activeSelf && quickCell.gameObject.activeSelf &&
            equipmentRoot.gameObject.activeSelf && quickRoot.gameObject.activeSelf &&
            equipmentCell.transform.parent == equipmentRoot && quickCell.transform.parent == quickRoot,
            "Restoring both panel roots rebinds their cells on the next update");

        for (int i=16; i<24; i++) grid.m_elements.Add(new InventoryElement());
        foreach (var e in grid.m_elements.Skip(16)) e.gameObject.activeSelf=true;
        Tick();
        Expect(grid.m_elements.Skip(16).Take(4).All(e=>!e.gameObject.activeSelf) &&
            grid.m_elements.Skip(20).Take(3).All(e=>e.gameObject.activeSelf) && !grid.m_elements[23].gameObject.activeSelf,
            "Layout must leave the three Better Archery cells under the quiver UI's control");

        // Five visible rows on a scaled panel. The pointer stays over the seventh
        // row as the grid expands and contracts, without any layout writes.
        var wheelGrid=new InventoryGrid();
        var root=wheelGrid.m_gridRoot;
        root.localPosition=new(40,900,0); root.localScale=Vector3.one*1.5f;
        root.rect=new(5*64,16);
        int Scroll(float row,float delta,float x=100,int unlocked=7) {
            Mouse=new(40+x*1.5f,900+(16-(row-.5f)*64)*1.5f);
            Wheel=delta;
            return UpdatePlayerInventoryScroll(wheelGrid,unlocked);
        }
        Expect(Scroll(7,-1)==6 && Scroll(7,-1)==7 && Scroll(7,-1)==7,"expand up to unlocked row seven");
        Expect(Scroll(7,1)==6 && Scroll(6,1)==5 && Scroll(6,1)==4 && Scroll(1,1)==4,"collapse to four rows");
        Expect(root.rect==new Rect(5*64,16),"wheel hit testing never resizes the visible grid");
        root.rect=new(12*64,16);
        Expect(Scroll(8,-1)==4 && Scroll(9,-1)==4 && Scroll(7,-1,513)==4,"exclude locked rows and adjacent panels even with stale grid height");
        var chest=InventoryGui.instance.m_containerGrid=new InventoryGrid();
        var panel=InventoryGui.instance.m_container=new RectTransform { localPosition=root.localPosition, localScale=root.localScale, rect=root.rect };
        var content=chest.m_gridRoot;
        content.localScale=root.localScale;
        content.rect=new(128);
        Expect(Scroll(6,0)==4 && Scroll(7,-1,513)==4 && content.OwnerLookups==0,"skip chest checks without wheel input in the player area");
        Expect(Scroll(6,-1)==5 && Scroll(6,1)==4,"ordinary chest permits expansion and collapse");
        Expect(Scroll(8,-1)==4,"an open chest cannot expand from a locked eighth row");
        for(int rows=5;rows<=8;rows++)
            Expect(Scroll(8,-1,unlocked:8)==rows,"expand through row eight over an ordinary chest");
        for(int rows=7;rows>=4;rows--)
            Expect(Scroll(8,1,unlocked:8)==rows,"collapse to four without moving the pointer");
        var view=new RectTransform { localPosition=new(40,540,0), localScale=root.localScale, rect=new(128,0,300) };
        var scroll=content.ScrollOwner=new ScrollRect { content=content,viewport=view };
        Expect(Scroll(6,-1)==5,"matching content and viewport heights leave the wheel to the player");
        content.rect=new(256);
        content.localPosition=new(40,540,0);
        Expect(Scroll(6,1)==5,"chest at top keeps wheel up");
        content.localPosition=new(40,732,0);
        Expect(Scroll(6,-1)==5,"chest at bottom keeps wheel down");
        Expect(Scroll(7,-1)==6 && Scroll(6,1,430)==5,"clipped content and panel padding do not capture the wheel");
        var track=new RectTransform { localPosition=new(490,540,0), localScale=root.localScale, rect=new(128,0,20) };
        scroll.verticalScrollbar=new Scrollbar { transform=track };
        Expect(Scroll(6,-1,310)==5,"visible scrollbar retains the wheel outside the viewport");
        scroll.viewport=null; scroll.transform=view;
        Expect(Scroll(6,-1)==5,"missing explicit viewport uses the scroll rect");
        content.localScale=Vector3.one*.75f;
        Expect(Scroll(6,1)==4,"content that fits after scaling does not capture the wheel");
        content.localScale=root.localScale;
        scroll.isActiveAndEnabled=false;
        Expect(Scroll(6,-1)==5,"disabled chest scroll does not block expansion");
        scroll.isActiveAndEnabled=true; scroll.vertical=false;
        Expect(Scroll(6,1)==4,"no vertical scrolling does not block collapse");
        scroll.vertical=true; scroll.scrollSensitivity=0;
        Expect(Scroll(6,-1)==5,"disabled wheel sensitivity does not block expansion");
        scroll.scrollSensitivity=1; panel.gameObject.activeSelf=false;
        Expect(Scroll(6,1)==4,"hidden chest does not capture the wheel");
        panel.gameObject.activeSelf=true; content.ScrollOwner=null;
        Pad=-1;
        Expect(Scroll(6,0)==4,"a chest still excludes controller row input");
        Pad=0;
        UITooltip.m_current=new(); _inventoryHoverTooltipNeedsScroll=true;
        Expect(Scroll(6,-1)==4,"scrollable tooltip owns wheel over an ordinary chest");
        UITooltip.m_current=null;
        Expect(Scroll(5,-1)==5,"wheel resumes after tooltip closes");
        InventoryGui.instance.m_container=null;
        InventoryGui.instance.m_containerGrid=null;
        UsableRows=7; FixedRows=9;
        var recovering=new Player();
        recovering.Inventory.Items.Add(new Item { m_gridPos=new(0,8) });
        UpdateInventoryGridUi(wheelGrid,recovering);
        Expect(InventoryPanels.LastExpandableInventoryRows==5,"forced recovery does not overwrite remembered rows");
    }
}
}
""";
}
