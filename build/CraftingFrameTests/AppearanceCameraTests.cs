using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class AppearanceCameraTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "PathOfValheimanAppearanceCamera.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var production = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "PathOfValheimanAppearanceCamera.cs")))
            .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First();
        // Actual session, guards, input and pose code. UI raycast, screen bounds,
        // physics and game objects are boundary doubles, not a renderer simulation.
        string members = string.Concat(production.Members.Where(m => m is not MethodDeclarationSyntax method ||
            method.Identifier.ValueText is not ("InstallPathOfValheimanAppearanceCamera" or "InstallAppearanceHeadLook" or
                "GetPathOfValheimanAppearanceArea")));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create("AppearanceCameraRegression",
            [CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", members))], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("Host")!.GetMethod("Run")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
using System.Collections.Generic;
public static class Host
{
    /* PRODUCTION */
    private static int Checks, Warnings;
    private static bool IsDedicatedServer;
    private static Plugin _instance = new();
    private class Plugin { public bool isActiveAndEnabled=true; }
    private static PovCharacterView _povCharacterView;
    private static bool UiHit;
    private static bool ActionView;
    private static bool IsAppearanceActionView(PovCharacterView view) => ActionView && view == _povCharacterView;
    private static bool RuleScrollBlocked;
    private static int WheelConsumedFrame = -1, WheelConsumptions;
    private static bool IsItemRuleScrollBlocked() => RuleScrollBlocked;
    private static bool IsMouseUiScrollConsumedForCurrentFrame() => WheelConsumedFrame == Time.frameCount;
    private static void ConsumeMouseUiScrollForCurrentFrame() { WheelConsumedFrame = Time.frameCount; WheelConsumptions++; }
    private static Rect Area = new(0.35f,0.08f,0.3f,0.8f);
    private static Rect GetPathOfValheimanAppearanceArea(PovAppearanceCamera orbit) => Area;
    private static bool IsInventoryPanelClosing(InventoryGui gui) => gui.Closing;
    private static object PovCharacterDragItem(InventoryGui gui) => gui.Drag;
    private static object PovCharacterDragGo(InventoryGui gui) => gui.DragGo;
    private static GameObject _inventoryTrashConfirmDialog;
    private static bool ShouldBlockGlobalHotkeys(Player player) => Menu.Visible || Console.Visible || TextInput.Visible ||
        StoreGui.Visible || Minimap.Open || Chat.instance != null && Chat.instance.Focus;
    private static class Log { public static void LogWarning(string s) => Warnings++; }
    private class PovCharacterView
    {
        public bool Active=true, Closing; public int Tab; public bool[] Failed=new bool[3];
        public InventoryGui Gui=InventoryGui.instance; public Player Player=Player.m_localPlayer;
        public RectTransform Root=new();
    }
    private class RectTransform { public GameObject gameObject=new(); }
    internal class GameObject { public bool activeInHierarchy=true; public Transform transform=new(); }
    internal class Button { public GameObject gameObject=new(); public Transform transform=>gameObject.transform; }
    internal class Dialog { public GameObject gameObject=new(); }
    private class Character { public Transform transform=new() { position=new(10f,0f,20f) }; }
    private class CharacterAnimEvent { public bool m_headRotation=true; }
    private class Animator
    {
        public Vector3 LookTarget;
        public void SetLookAtPosition(Vector3 target) => LookTarget = target;
    }
    private class Player : Character
    {
        public static Player m_localPlayer=new();
        public CapsuleCollider capsule = new();
        public CapsuleCollider GetCollider()=>capsule;
        public Vector3 PhysicsCenterLag;
        public object Ship;
        public object GetStandingOnShip()=>Ship;
        public bool Dead, Teleport, Intro, Cutscene, Attached, m_autoRun;
        public object Doodad;
        public object GetDoodadController()=>Doodad;
        public bool IsDead()=>Dead; public bool IsTeleporting()=>Teleport; public bool InIntro()=>Intro;
        public bool InCutscene()=>Cutscene; public bool IsAttached()=>Attached;
        public Vector3 GetCenterPoint()=>transform.position+transform.TransformVector(capsule.center)+PhysicsCenterLag;
        public float GetHeight()=>1.8f;
    }
    private class CapsuleCollider { public Vector3 center=new(0f,1f,0f); }
    internal class Transform
    {
        public Vector3 position, eulerAngles, forward=new(0f,0f,1f); public Transform parent;
        public Vector3 scale = new(1,1,1);
        public Vector3 TransformVector(Vector3 v)=>Quaternion.Euler(eulerAngles.x,eulerAngles.y,eulerAngles.z) *
            new Vector3(v.x*scale.x,v.y*scale.y,v.z*scale.z);
        public bool IsChildOf(Transform other)=>this==other||parent!=null&&parent.IsChildOf(other);
    }
    internal class InventoryGui
    {
        public static InventoryGui instance=new(); public static bool Visible=true;
        public bool Closing; public object Drag, DragGo; public static bool IsVisible()=>Visible;
        public Dialog m_splitDialog, m_variantDialog;
        public Button m_dropButton=new();
        public bool IsSkillsPanelOpen, IsTextPanelOpen, IsTrophisPanelOpen, IsAchievementsPanelOpen;
    }
    private class Camera { public float fieldOfView=65, aspect=16f/9, nearClipPlane=0.5f; }
    private class GameCamera
    {
        public static GameCamera instance=new(); public static bool FreeFly; public Transform transform=new();
        public static bool InFreeFly()=>FreeFly; public float m_raycastWidth=0.35f; public int m_blockCameraMask=1;
    }
    private class EventSystem
    {
        public static EventSystem current=new(); public static List<RaycastResult> Results=new();
        public void RaycastAll(PointerEventData data,List<RaycastResult> results)
        { results.AddRange(Results); if(UiHit) results.Add(new(){gameObject=new()}); }
    }
    private class PointerEventData { public Vector2 position; public PointerEventData(EventSystem events){} public void Reset(){} }
    private class RaycastResult { public GameObject gameObject; }
    private static class Application { public static bool isFocused=true; }
    private static class Screen { public static int width=1920, height=1080; }
    private static class Time { public static int frameCount; }
    private enum KeyCode { Mouse0, Mouse1 }
    private enum QueryTriggerInteraction { Ignore }
    private struct RaycastHit { public float distance; public Vector3 normal; }
    private static class Physics
    {
        public static bool Inside, Wall, Throw, Ground;
        public static float Distance=1, GroundSlope;
        public static Vector3 GroundNormal => new Vector3(-GroundSlope,1,0).normalized;
        public static float AboveGround(Vector3 p) => Vector3.Dot(p-new Vector3(10f,0f,20f),GroundNormal);
        public static bool CheckSphere(Vector3 p,float r,int mask,QueryTriggerInteraction q)
        { if(Throw) throw new Exception("physics unavailable"); return Inside || Ground && AboveGround(p)<=r; }
        public static bool SphereCast(Vector3 p,float r,Vector3 d,out RaycastHit hit,float max,int mask,QueryTriggerInteraction q)
        {
            hit=default;
            bool wallHit=Wall && Distance<=max;
            if(wallHit) hit=new(){distance=Distance,normal=new(1,0,0)};
            if(Ground)
            {
                float approach=-Vector3.Dot(d,GroundNormal);
                if(approach>0)
                {
                    float contact=(AboveGround(p)-r)/approach;
                    if(contact>=0 && contact<=max && (!wallHit || contact < hit.distance))
                    { hit=new(){distance=contact,normal=GroundNormal}; return true; }
                }
            }
            return wallHit;
        }
    }
    private static class ZInput
    {
        public static bool Held, Down, Gamepad; public static Vector2 Delta;
        public static KeyCode Button=KeyCode.Mouse0;
        public static bool GetKey(KeyCode k)=>k==Button&&Held; public static bool GetKeyDown(KeyCode k)=>k==Button&&Down;
        public static Vector2 GetMouseDelta()=>Delta; public static bool IsExclusiveGamepadActive()=>Gamepad;
        public static bool IsGamepadActive()=>Gamepad;
    }
    private static class PlayerController { public static float m_mouseSens=1; public static bool m_invertMouse; }
    private static class Input { public static Vector2 mousePosition=new(960,540), mouseScrollDelta; }
    private static class Menu { public static bool Visible; public static bool IsVisible()=>Visible; }
    private static class Console { public static bool Visible; public static bool IsVisible()=>Visible; }
    private static class TextInput { public static bool Visible; public static bool IsVisible()=>Visible; }
    private static class UnifiedPopup { public static bool Visible; public static bool IsVisible()=>Visible; }
    private static class StoreGui { public static bool Visible; public static bool IsVisible()=>Visible; }
    private static class Minimap { public static bool Open; public static bool IsOpen()=>Open; }
    private class Hud
    {
        public static Hud instance=new(); public static bool Radial; public static bool InRadial()=>Radial;
        public Text m_hoverName=new();
    }
    private class Text { public GameObject gameObject=new(); public string text=""; public bool raycastTarget=true; }
    private class Chat { public static Chat instance; public bool Focus; public bool HasFocus()=>Focus; }
    private record struct Vector2(float x,float y)
    { public static Vector2 operator *(Vector2 v,float n)=>new(v.x*n,v.y*n); }
    internal record struct Vector3(float x,float y,float z)
    {
        public static Vector3 zero=>new(); public static Vector3 up=>new(0,1,0); public static Vector3 forward=>new(0,0,1);
        public float sqrMagnitude=>x*x+y*y+z*z; public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized=>this*(1f/Math.Max(0.000001f,magnitude));
        public void Normalize()=>this=normalized;
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 v,float n)=>new(v.x*n,v.y*n,v.z*n);
        public static Vector3 operator /(Vector3 v,float n)=>new(v.x/n,v.y/n,v.z/n);
        public static Vector3 operator *(float n,Vector3 v)=>v*n;
    }
    private record struct Quaternion(System.Numerics.Quaternion Value)
    {
        public static Quaternion Euler(float x,float y,float z)=>new(System.Numerics.Quaternion.CreateFromYawPitchRoll(y*Mathf.Deg2Rad,x*Mathf.Deg2Rad,z*Mathf.Deg2Rad));
        public static Vector3 operator *(Quaternion q,Vector3 p)
        { var v=System.Numerics.Vector3.Transform(new(p.x,p.y,p.z),q.Value); return new(v.X,v.Y,v.Z); }
        public Quaternion Inverse()=>new(System.Numerics.Quaternion.Inverse(Value));
    }
    private record struct Rect(float x,float y,float width,float height)
    {
        public Vector2 center=>new(x+width/2,y+height/2);
        public bool Contains(Vector2 p)=>p.x>=x&&p.x<=x+width&&p.y>=y&&p.y<=y+height;
    }
    private static class Mathf
    {
        public const float Deg2Rad=MathF.PI/180;
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float n,float a,float b)=>Math.Clamp(n,a,b);
        public static float Repeat(float n,float max)=>n-MathF.Floor(n/max)*max;
        public static float Tan(float n)=>MathF.Tan(n);
        public static float Sqrt(float n)=>MathF.Sqrt(n);
        public static float Abs(float n)=>MathF.Abs(n);
        public static float Pow(float n,float power)=>MathF.Pow(n,power);
    }
    private static void Expect(bool value,string label) { if(!value) throw new Exception(label); Checks++; }
    private static bool Near(float a,float b)=>Math.Abs(a-b)<0.0001f;
    private static void ExpectDirection(Vector3 actual,Vector3 expected,string label) =>
        Expect((actual-expected).sqrMagnitude<0.0000001f, $"{label} ({actual.x}, {actual.y}, {actual.z})");
    private static void Fresh()
    {
        ResetPathOfValheimanAppearanceCamera(); _povAppearanceCameraFailedView=null;
        Player.m_localPlayer=new(); InventoryGui.instance=new(); GameCamera.instance=new();
        _povCharacterView=new(); InventoryGui.Visible=true; GameCamera.FreeFly=false;
        Physics.Wall=Physics.Inside=Physics.Throw=Physics.Ground=false; Physics.GroundSlope=0;
        ActionView=UiHit=ZInput.Held=ZInput.Down=false; Input.mousePosition=new(960,540); Time.frameCount++;
        Input.mouseScrollDelta=new(); RuleScrollBlocked=false; WheelConsumedFrame=-1; WheelConsumptions=0;
        ZInput.Button=KeyCode.Mouse0;
        Hud.instance=new();
        EventSystem.current=new(); EventSystem.Results.Clear();
    }
    private static (Vector3,Quaternion) Frame(bool original=true, Vector3? followRoot=null)
    {
        Vector3 p=new(99,98,97); Quaternion r=Quaternion.Euler(0,30,0);
        ApplyPathOfValheimanAppearanceCamera(GameCamera.instance,new Camera(),
            followRoot ?? Player.m_localPlayer.transform.position,original,ref p,ref r);
        GameCamera.instance.transform.forward = r * Vector3.forward;
        Time.frameCount++; return (p,r);
    }
    public static void Run()
    {
        Fresh(); var p=Frame().Item1;
        Expect(p.z>20,"First view is in front of unchanged player");
        Expect(Player.m_localPlayer.transform.eulerAngles==new Vector3(),"No player rotation write");
        CheckVisibleActionCamera();
        foreach(float aspect in new[]{4f/3,16f/9,21f/9})
        foreach(float x in new[]{0.22f,0.5f,0.76f})
        foreach(float yaw in new[]{0f,125f,270f})
        foreach(float zoom in new[]{0.5f,1f,2f})
        {
            var area=new Rect(x-0.1f,0.08f,0.2f,0.8f); var center=new Vector3(10,1,20);
            CalculatePathOfValheimanAppearancePose(center,1.8f,65,aspect,area,yaw,5,zoom,out var pos,out var rot);
            var local=rot.Inverse()*(center-pos); float tan=MathF.Tan(65*Mathf.Deg2Rad/2);
            Expect(Near(0.5f+local.x/(2*local.z*tan*aspect),x),"Center projects into free screen gap across aspect/yaw");
            Expect(Near(0.5f+local.y/(2*local.z*tan),area.center.y),"Vertical framing is stable");
        }
        foreach(Action<PovCharacterView> block in new Action<PovCharacterView>[] {
            v=>v.Active=false,v=>v.Closing=true,v=>v.Tab=1,v=>v.Tab=2,v=>v.Failed[0]=true,
            v=>v.Root.gameObject.activeInHierarchy=false,v=>v.Gui.Closing=true,
            v=>v.Player.Dead=true,v=>v.Player.Teleport=true,v=>v.Player.Intro=true,
            v=>v.Player.Cutscene=true,v=>v.Player.Attached=true,
            v=>Player.m_localPlayer=new(),v=>InventoryGui.instance=new(),v=>GameCamera.instance=new() })
        {
            Fresh(); Frame(); block(_povCharacterView); ValidatePathOfValheimanAppearanceCamera();
            Expect(_povAppearanceCamera==null,"Invalid session released even if camera branch bypasses hook");
            // A new ordinary camera may establish a fresh session; other identity/state changes may not.
        }
        Fresh(); Frame(); GameCamera.FreeFly=true; ValidatePathOfValheimanAppearanceCamera();
        Expect(_povAppearanceCamera==null&&Frame().Item1.x==99,"Freefly keeps native output");
        Fresh(); Frame(); Application.isFocused=false; ValidatePathOfValheimanAppearanceCamera();
        Expect(_povAppearanceCamera==null,"Focus loss releases drag/session"); Application.isFocused=true;
        Fresh(); Frame(); Expect(Frame(false).Item1.x==99&&_povAppearanceCamera==null,"Other camera prefix wins");
        Fresh(); IsDedicatedServer=true; Expect(Frame().Item1.x==99,"No dedicated camera work"); IsDedicatedServer=false;
        Fresh(); _instance.isActiveAndEnabled=false; Expect(Frame().Item1.x==99,"Disabled plugin yields"); _instance.isActiveAndEnabled=true;
        Fresh(); Physics.Wall=true; Physics.Distance=2f; p=Frame().Item1;
        Expect(Near((p-Player.m_localPlayer.GetCenterPoint()).magnitude,1.95f),"Wall limits distance with clearance when the local player stays visible");
        Physics.Distance=1f; Expect(Frame().Item1.x==99 && _povAppearanceCamera.PoseFrame<0,
            "An obstruction inside the player hide radius releases the preview pose");
        Physics.Distance=0.2f; Expect(Frame().Item1.x==99,"Too close wall keeps native pose"); Physics.Distance=1;
        Physics.Inside=true; Expect(Frame().Item1.x==99,"Initial overlap keeps native pose");
        Fresh(); Physics.Throw=true; Expect(Frame().Item1.x==99,"Failure leaves native output");
        Physics.Throw=false; Expect(Frame().Item1.x==99&&Warnings==1,"Failure isolated and logged once per view");
        Fresh(); Frame(); ZInput.Held=true; ZInput.Delta=new(10,3); Frame();
        Expect(!_povAppearanceCamera.Dragging&&Near(_povAppearanceCamera.Yaw,180),"Held LMB on entry does not capture");
        ZInput.Down=true; Frame(); ZInput.Down=false; Frame();
        Expect(_povAppearanceCamera.Dragging&&Near(_povAppearanceCamera.Yaw,200),"Fresh central left drag rotates camera");
        var orbit=_povAppearanceCamera; int frame=Time.frameCount; UpdatePathOfValheimanAppearanceCameraInput(orbit,Area);
        float yawNow=orbit.Yaw; UpdatePathOfValheimanAppearanceCameraInput(orbit,Area);
        Expect(Near(yawNow,orbit.Yaw),"Multiple pose evaluations consume mouse delta only once per frame");
        Time.frameCount++; UiHit=true; Frame(); UiHit=false; Frame();
        Expect(!orbit.Dragging&&Near(yawNow,orbit.Yaw),"Entering UI cancels, holding cannot reacquire");
        Fresh(); Frame(); ZInput.Button=KeyCode.Mouse1; ZInput.Held=ZInput.Down=true;
        Frame(); ZInput.Down=false; Frame();
        Expect(!_povAppearanceCamera.Dragging&&Near(_povAppearanceCamera.Yaw,180),"Right drag leaves orbit unchanged");
        Fresh(); Frame(); UiHit=true; ZInput.Held=ZInput.Down=true; Frame();
        UiHit=ZInput.Down=false; Frame();
        Expect(!_povAppearanceCamera.Dragging&&Near(_povAppearanceCamera.Yaw,180),"Left drag begun on a panel cannot become orbit in empty space");
        Fresh(); Frame(); ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false; Frame();
        yawNow=_povAppearanceCamera.Yaw; ZInput.Held=false; Frame();
        Expect(!_povAppearanceCamera.Dragging&&Near(_povAppearanceCamera.Yaw,yawNow),"Releasing left button stops rotation");
        foreach(Action block in new Action[] {()=>UiHit=true,()=>UnifiedPopup.Visible=true,()=>Menu.Visible=true,
            ()=>InventoryGui.instance.Drag=new(),()=>InventoryGui.instance.DragGo=new(),()=>ZInput.Gamepad=true,
            ()=>Input.mousePosition=new(10,10),()=>InventoryGui.instance.m_splitDialog=new(),
            ()=>InventoryGui.instance.m_variantDialog=new(),()=>InventoryGui.instance.IsSkillsPanelOpen=true,
            ()=>InventoryGui.instance.IsTextPanelOpen=true,()=>InventoryGui.instance.IsTrophisPanelOpen=true,
            ()=>InventoryGui.instance.IsAchievementsPanelOpen=true,()=>_inventoryTrashConfirmDialog=new()})
        {
            Fresh(); Frame(); ZInput.Held=ZInput.Down=true; block(); Frame();
            Expect(!_povAppearanceCamera.Dragging,"UI/modal/item drag/outside screen area does not start orbit");
            UiHit=UnifiedPopup.Visible=Menu.Visible=ZInput.Gamepad=false;
            _inventoryTrashConfirmDialog=null;
        }
        Fresh(); InventoryGui.instance.Drag=new(); Frame(); InventoryGui.instance.Drag=null;
        ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false; Frame();
        Expect(!_povAppearanceCamera.Dragging,"LMB that dropped/transferred an item cannot start orbit");
        ZInput.Held=false; Frame(); ZInput.Held=ZInput.Down=true; Frame();
        Expect(_povAppearanceCamera.Dragging,"A new LMB after dropping an item starts orbit");
        Fresh(); Frame(); orbit=_povAppearanceCamera;
        EventSystem.Results.Add(new(){gameObject=InventoryGui.instance.m_dropButton.gameObject});
        Expect(!IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Native outside-drop surface does not mask empty world area");
        EventSystem.Results.Add(new(){gameObject=new(){transform=new(){parent=InventoryGui.instance.m_dropButton.transform}}});
        Expect(IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Interactive descendants of drop surface still block input");
        EventSystem.Results.RemoveAt(1);
        UiHit=true;
        Expect(IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Actual UI over drop surface still wins");
        UiHit=false; EventSystem.current=new();
        Expect(!IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition)&&orbit.Events==EventSystem.current,"New EventSystem replaces pointer cache");
        EventSystem.current=null;
        Expect(IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Unavailable event routing refuses input");
        Fresh(); Frame(); orbit=_povAppearanceCamera;
        Text hoverName=Hud.instance.m_hoverName;
        EventSystem.Results.Add(new(){gameObject=hoverName.gameObject});
        ZInput.Held=ZInput.Down=true; ZInput.Delta=new(10,3); Frame(); ZInput.Down=false; Frame();
        Expect(orbit.Dragging&&Near(orbit.Yaw,200),"Empty native hover label cannot block a central left drag");
        hoverName.text="Workbench";
        Expect(!IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Noninteractive hover label remains exempt when populated");
        Expect(hoverName.text=="Workbench"&&hoverName.raycastTarget&&hoverName.gameObject.activeInHierarchy,"Orbit does not alter the HUD text, raycasting or activation");
        UiHit=true; Frame();
        Expect(!orbit.Dragging&&Near(orbit.Yaw,200),"A button or tooltip alongside the hover label still cancels orbit");
        UiHit=false;
        EventSystem.Results.Add(new(){gameObject=new(){transform=new(){parent=hoverName.gameObject.transform}}});
        Expect(IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Hover label descendants are not blanket-exempted");
        EventSystem.Results.RemoveAt(1);
        Hud.instance=new();
        Expect(IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Old HUD object is no longer exempt after HUD replacement");
        EventSystem.Results[0]=new(){gameObject=Hud.instance.m_hoverName.gameObject};
        Expect(!IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Replacement HUD label is recognized without a stale cache");
        Hud.instance.m_hoverName=null;
        Expect(IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Missing hover label does not exempt arbitrary UI");
        Hud.instance=null;
        Expect(IsPathOfValheimanAppearancePointerOverUi(orbit,Input.mousePosition),"Missing HUD is safe and keeps unrelated UI blocking");

        Fresh(); var start=Frame().Item1;
        Input.mouseScrollDelta=new(0,1); p=Frame().Item1;
        Expect(Near(_povAppearanceCamera.Zoom,0.9f)&&!_povAppearanceCamera.Dragging,"Wheel up zooms without holding a mouse button");
        Expect((p-Player.m_localPlayer.GetCenterPoint()).magnitude<(start-Player.m_localPlayer.GetCenterPoint()).magnitude,
            "Zoom changes actual camera distance");
        Expect(WheelConsumptions==1&&WheelConsumedFrame==Time.frameCount-1,"Accepted wheel is consumed for this frame");
        Input.mouseScrollDelta=new(0,-1); Frame();
        Expect(Near(_povAppearanceCamera.Zoom,1),"Opposite wheel restores the previous distance");
        Input.mouseScrollDelta=new(0,0.5f); Frame();
        Expect(_povAppearanceCamera.Zoom>0.9f&&_povAppearanceCamera.Zoom<1,"Fractional wheel is retained");
        Input.mouseScrollDelta=new(0,100000); Frame(); Frame();
        Expect(Near(_povAppearanceCamera.Zoom,0.5f),"Large/repeated zoom in is bounded");
        Input.mouseScrollDelta=new(0,-100000); Frame(); Frame(); Frame();
        Expect(Near(_povAppearanceCamera.Zoom,2),"Large/repeated zoom out is bounded");
        CalculatePathOfValheimanAppearancePose(new(),1,120,2,new(0,0,1,1),0,0,0.5f,out p,out var nearRotation);
        Expect(p.magnitude>=1,"Closest pose leaves near-plane and body clearance");

        Fresh(); Frame(); Input.mouseScrollDelta=new(0,1); orbit=_povAppearanceCamera;
        UpdatePathOfValheimanAppearanceCameraInput(orbit,Area);
        float zoomNow=orbit.Zoom; UpdatePathOfValheimanAppearanceCameraInput(orbit,Area);
        Expect(Near(zoomNow,orbit.Zoom)&&WheelConsumptions==1,"Repeated pose evaluation zooms only once per frame");
        Fresh(); Frame(); Input.mouseScrollDelta=new(0,1); WheelConsumedFrame=Time.frameCount; Frame();
        Expect(Near(_povAppearanceCamera.Zoom,1)&&WheelConsumptions==0,"A UI-owned wheel tick cannot also zoom");
        foreach(Action block in new Action[] {()=>UiHit=true,()=>UnifiedPopup.Visible=true,()=>Menu.Visible=true,
            ()=>InventoryGui.instance.Drag=new(),()=>InventoryGui.instance.DragGo=new(),()=>ZInput.Gamepad=true,
            ()=>Input.mousePosition=new(10,10),()=>InventoryGui.instance.m_splitDialog=new(),
            ()=>InventoryGui.instance.m_variantDialog=new(),()=>_inventoryTrashConfirmDialog=new(),
            ()=>RuleScrollBlocked=true,()=>EventSystem.current=null,()=>ZInput.Held=true})
        {
            Fresh(); Frame(); Input.mouseScrollDelta=new(0,1); block(); Frame();
            Expect(Near(_povAppearanceCamera.Zoom,1)&&WheelConsumptions==0,
                "Blocked UI/modal/item drag/panel drag/outside-area wheel neither zooms nor consumes input");
            UiHit=UnifiedPopup.Visible=Menu.Visible=ZInput.Gamepad=false; _inventoryTrashConfirmDialog=null;
        }
        Fresh(); Input.mouseScrollDelta=new(0,1); Frame();
        Expect(Near(_povAppearanceCamera.Zoom,1)&&WheelConsumptions==0,"Opening-click frame cannot zoom before a clear frame");
        InventoryGui.instance.Drag=new(); Frame(); InventoryGui.instance.Drag=null; Frame();
        Expect(Near(_povAppearanceCamera.Zoom,1)&&WheelConsumptions==0,"Item transfer/drop frame cannot also zoom");
        Frame(); Expect(_povAppearanceCamera.Zoom<1,"Zoom becomes available on the next clear frame");
        Fresh(); Frame(); ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false;
        Input.mouseScrollDelta=new(0,1); ZInput.Delta=new(10,0); Frame();
        Expect(_povAppearanceCamera.Dragging&&Near(_povAppearanceCamera.Zoom,0.9f)&&Near(_povAppearanceCamera.Yaw,200),
            "Zoom and an already captured central orbit can work together");
        _povCharacterView.Tab=1; Expect(Frame().Item1.x==99&&_povAppearanceCamera==null,"Leaving Appearance restores native output after zoom");
        _povCharacterView.Tab=0; ZInput.Held=false; Input.mouseScrollDelta=new(); Frame();
        Expect(Near(_povAppearanceCamera.Zoom,1),"Reopening Appearance starts from the default full-body view");
        Input.mouseScrollDelta=new(0,1); Frame(); InventoryGui.Visible=false;
        Expect(Frame().Item1.x==99&&_povAppearanceCamera==null,"Closing inventory discards appearance zoom");
        CheckFollowAnchor();
        CheckZoomClearance();
        CheckGroundDrag();
        CheckMovement();
        CheckAppearanceHeadLook();
        System.Console.WriteLine($"Appearance camera: {Checks} checks passed (engine/UI boundaries doubled).");
    }

    private static void CheckAppearanceHeadLook()
    {
        Fresh();
        var player = Player.m_localPlayer;
        var animEvent = new CharacterAnimEvent();
        var animator = new Animator();
        var head = new Transform { position = new(10f, 1.7f, 20f) };
        var nativeTarget = head.position + new Vector3(-5f, 9f, -2f);
        player.transform.forward = new Vector3(.6f, 0f, .8f);

        // The native animation pass supplies a fresh target before each postfix.
        Vector3 Look(Character owner, bool original = true)
        {
            animator.LookTarget = nativeTarget;
            FaceForwardInAppearance(animEvent, owner, head, animator, original);
            return animator.LookTarget;
        }
        ExpectDirection((Look(player) - head.position).normalized, player.transform.forward,
            "Local Appearance starts with body-forward head aim before the first camera update");
        Frame();
        _povAppearanceCamera.Yaw = 110f;
        _povAppearanceCamera.Pitch = 32f;
        Frame();
        ExpectDirection((Look(player) - head.position).normalized, player.transform.forward,
            "Orbit yaw and pitch do not steer the head");
        ActionView = true;
        player.transform.forward = new Vector3(-.8f, 0f, .6f);
        ExpectDirection((Look(player) - head.position).normalized, player.transform.forward,
            "Action view tracks the current heading of the body");
        ExpectDirection(Look(new Player()), nativeTarget, "Remote player look remains native during Appearance");
        ExpectDirection(Look(new Character()), nativeTarget, "NPC look remains native during Appearance");
        ExpectDirection(Look(player, false), nativeTarget, "A skipped native look pass keeps its target");
        animEvent.m_headRotation = false;
        ExpectDirection(Look(player), nativeTarget, "Head-look disabled by the character is respected");
        animEvent.m_headRotation = true;
        FaceForwardInAppearance(animEvent, player, null, animator, true);
        ExpectDirection(animator.LookTarget, nativeTarget, "A missing head bone keeps the animation target");
        FaceForwardInAppearance(animEvent, player, head, null, true);
        _povCharacterView.Closing = true;
        ExpectDirection(Look(player), nativeTarget, "Closing the inventory restores the next native look pass");
        _povCharacterView.Closing = false;
        _povCharacterView.Tab = 1;
        ExpectDirection(Look(player), nativeTarget, "Switching from Appearance releases the head immediately");
        _povCharacterView.Tab = 0;
        InventoryGui.Visible = false;
        ExpectDirection(Look(player), nativeTarget, "A hidden inventory does not steer the head");
    }

    private static void CheckVisibleActionCamera()
    {
        Fresh(); Frame();
        var orbit = _povAppearanceCamera;
        ZInput.Held=ZInput.Down=true; Frame();
        ZInput.Down=false; ZInput.Delta=new(9,4); Frame();
        float yaw=orbit.Yaw, pitch=orbit.Pitch, zoom=orbit.Zoom;
        ActionView=true;
        Frame();
        Expect(ReferenceEquals(orbit,_povAppearanceCamera) && !orbit.Dragging && orbit.Yaw==yaw && orbit.Pitch==pitch && orbit.Zoom==zoom,
            "Switching to action mode preserves the currently displayed pose and disarms a held orbit drag");
        bool CanStart(bool pointer = true) => CanStartAppearanceActionPress(orbit.View, requireWorldPointer: pointer);
        Expect(CanStart(), "A clear and current Appearance pose accepts central world input");
        UiHit=true;
        Expect(!CanStart() && CanStart(false), "A floating panel owns pointer input while allowing a keyboard jump");
        UiHit=false; Input.mousePosition=new(30,500);
        Expect(!CanStart() && CanStart(false), "A keyboard jump can start on the inventory side of the camera area");
        Input.mousePosition=new(960,540);
        orbit.View.Gui.Drag=new(); Frame();
        Expect(!CanStart() && !CanStart(false), "Dragging an inventory stack blocks pointer and keyboard actions");
        orbit.View.Gui.Drag=null; Frame(); Frame();
        Expect(CanStart(), "After the drag guard expires a new central press is accepted");
        orbit.View.Gui.Drag=new();
        RecordAppearanceItemDrag(orbit.View.Gui, false);
        orbit.View.Gui.Drag=null;
        Expect(!CanStart() && !CanStart(false), "A drop cleared by the native UI before camera polling still owns that frame");
        Frame();
        Expect(!CanStart() && !CanStart(false), "The following input poll cannot turn that drop into an attack or jump");
        Frame();
        Expect(CanStart() && CanStart(false), "The drop guard releases a later fresh action");
        ZInput.Held=false; Frame();
        ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false; Frame();
        Expect(!orbit.Dragging && orbit.Yaw==yaw && orbit.Pitch==pitch,
            "Pressing and moving the primary attack button cannot also orbit the camera");
        ZInput.Held=false;
        Input.mouseScrollDelta=new(0f,1f); Frame(); Input.mouseScrollDelta=new();
        Expect(orbit.Zoom<zoom && orbit.Yaw==yaw, "The action view can zoom at its existing angle");
        ActionView=false;
        ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false; Frame();
        Expect(orbit.Yaw!=yaw && orbit.Dragging, "A new press after returning to editing restores ordinary orbit controls");
        Time.frameCount+=2;
        Expect(!CanStart() && !CanStart(false), "A stale world-camera pose cannot accept an action");
        Fresh();
    }

    private static void CheckFollowAnchor()
    {
        Fresh();
        var player = Player.m_localPlayer;
        var root = player.transform.position;
        player.transform.eulerAngles = new(0, 30, 0);
        player.transform.scale = new(1.2f, 1.1f, .9f);
        player.GetCollider().center = new(.18f, 1.05f, -.07f);
        var atRest = Frame().Item1;
        var cam = new Camera();
        CalculatePathOfValheimanAppearancePose(player.GetCenterPoint(), player.GetHeight(), cam.fieldOfView,
            cam.aspect, Area, _povAppearanceCamera.Yaw, _povAppearanceCamera.Pitch, _povAppearanceCamera.Zoom,
            out var expectedAtRest, out _);
        ExpectDirection(atRest, expectedAtRest, "Orbit includes the capsule center with current render rotation and scale");
        var step = new Vector3(.04f, .01f, .02f);
        for (int frame = 1; frame <= 6; frame++)
        {
            // The game may update the body in physics steps while its camera supplies a new anchor every render.
            player.transform.position = root + step * (2 * ((frame + 1) / 2));
            player.PhysicsCenterLag = step * (frame % 2);
            var offset = step * frame;
            var pose = Frame(followRoot: root + offset).Item1;
            ExpectDirection(pose, atRest + offset, "Free orbit follows each native camera sample exactly once");
        }
        var shipMotion = new Vector3(-1.2f, .25f, .5f);
        player.transform.position = root + shipMotion;
        player.Ship = new();
        ExpectDirection(Frame(followRoot: root).Item1, atRest + shipMotion,
            "On deck the camera uses the current root despite a lagging native follow sample");
        player.capsule = null;
        Expect(Frame().Item1.x == 99 && _povAppearanceCamera.PoseFrame < 0,
            "If the capsule disappears the camera retains the native pose");

        // The real subject can be off the framing ray while its render anchor catches up.
        Fresh();
        player = Player.m_localPlayer;
        root = player.transform.position;
        var follow = root + new Vector3(.55f, 0, -.45f);
        Frame();
        var orbit = _povAppearanceCamera;
        orbit.Zoom = 2f;
        var desired = Frame(followRoot: follow).Item1;
        Physics.Wall = true;
        Physics.Distance = 2.4f;
        var wallPose = Frame(followRoot: follow).Item1;
        var body = player.GetCenterPoint();
        ExpectDirection(wallPose, body + (desired-body).normalized * (Physics.Distance-.05f),
            "Wall retraction follows the ray from the actual body to the off-axis camera");
        Physics.Wall = false;
        orbit.Pitch = 0;
        orbit.Zoom = .5f;
        var close = Frame(followRoot: follow).Item1;
        Expect(orbit.PoseFrame == Time.frameCount-1 && Near((close-root).magnitude, 2.2f),
            "Close zoom keeps its visibility margin around the moving player's real feet");

        Physics.Ground = true;
        Physics.GroundSlope = .2f;
        orbit.Pitch = -20f;
        orbit.Zoom = 1.5f;
        var low = Frame(followRoot: root + new Vector3(.4f, -.3f, .1f)).Item1;
        Expect(orbit.PoseFrame == Time.frameCount-1 && Physics.AboveGround(low) >= .549f &&
            (low-root).magnitude >= 2.199f, "A lagging anchor preserves floor clearance and the visible preview");
    }

    private static void CheckZoomClearance()
    {
        Fresh();
        Frame();
        var orbit = _povAppearanceCamera;
        var player = Player.m_localPlayer;
        orbit.Pitch = 0f;
        var (start, _) = Frame();
        Input.mouseScrollDelta = new(0f,1f);
        Vector3 previous = start;
        for (int tick=0; tick<14; ++tick)
        {
            var (position,_) = Frame();
            Expect(orbit.PoseFrame == Time.frameCount-1 && (position-player.transform.position).magnitude > 2f,
                "Every frontal zoom step stays outside the game's root-based hide radius");
            Expect((position-player.GetCenterPoint()).magnitude <= (previous-player.GetCenterPoint()).magnitude + .0001f,
                "A zoom-in step cannot push the visible preview farther out");
            previous = position;
        }
        var close = Frame().Item1;
        ExpectDirection(close,previous,"Further zoom stays at the closest visible front view");
        Expect((close-player.GetCenterPoint()).magnitude < (start-player.GetCenterPoint()).magnitude,
            "Zoom still permits visibly closer front views");
        Input.mouseScrollDelta = new(0f,-1f);
        var firstZoomOut = Frame().Item1;
        Expect((firstZoomOut-player.GetCenterPoint()).magnitude > (close-player.GetCenterPoint()).magnitude + .001f,
            "After repeated wheel-up at the safety limit, the first wheel-down visibly zooms out");
        Input.mouseScrollDelta = new(0f,100f);
        Frame();
        Input.mouseScrollDelta = new();
        orbit.Pitch = 35f;
        var high = Frame().Item1;
        Expect((high-player.transform.position).magnitude > 2f &&
            (high-player.GetCenterPoint()).magnitude < (close-player.GetCenterPoint()).magnitude - .05f,
            "Looking down at the same zoom permits a closer orbit while preserving root clearance");

        var previousArea = Area;
        foreach (float gapCenter in new[]{.25f,.72f})
        foreach (float pitch in new[]{-20f,0f,35f})
        foreach (float yaw in new[]{0f,110f,270f})
        {
            Area = new Rect(gapCenter-.16f,.08f,.32f,.8f);
            player.transform.position = new(-15f,7f,31f);
            player.GetCollider().center = new(.3f,.8f,-.12f);
            orbit.Pitch = pitch;
            orbit.Yaw = yaw;
            var (position,rotation) = Frame();
            Expect(orbit.PoseFrame == Time.frameCount-1 && (position-player.transform.position).magnitude > 2f,
                "Off-center framing, pitch and player position preserve the actual root clearance");
            var local = rotation.Inverse()*(player.GetCenterPoint()-position);
            var cam = new Camera();
            float tan = MathF.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f);
            Expect(Near(.5f+local.x/(2f*local.z*tan*cam.aspect),gapCenter) &&
                Near(.5f+local.y/(2f*local.z*tan),Area.center.y),
                "Limiting zoom retains the subject's chosen screen position");
        }
        Area = previousArea;
    }

    private static void CheckGroundDrag()
    {
        foreach(float wheel in new[]{-10f,0f,10f})
        {
            Fresh();
            Physics.Ground=true;
            Frame();
            Input.mouseScrollDelta=new(0,wheel); Frame(); Input.mouseScrollDelta=new();
            var orbit=_povAppearanceCamera;
            float zoom=orbit.Zoom;
            var player=Player.m_localPlayer;
            ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false;
            ZInput.Delta=new(0,0.5f);
            var previous=Frame().Item1;
            for(int step=0;step<35;step++)
            {
                var position=Frame().Item1;
                Expect(orbit.PoseFrame==Time.frameCount-1 && (position-previous).magnitude<0.15f,
                    "Gradual downward drag stays in Appearance without a sudden position change");
                Expect(Physics.AboveGround(position)>=0.549f && (position-player.transform.position).magnitude>=2.199f,
                    "Lowering the camera protects both near-plane and player visibility clearance");
                previous=position;
            }
            float limitPitch=orbit.Pitch;
            Expect(limitPitch>-20f && limitPitch<4f && Physics.AboveGround(previous)<0.63f && Near(orbit.Zoom,zoom),
                "Camera lowers to the actual ground boundary and keeps the chosen zoom");
            if(zoom>1.5f)
            {
                CalculatePathOfValheimanAppearancePose(player.GetCenterPoint(),player.GetHeight(),65f,16f/9,Area,
                    orbit.Yaw,limitPitch,zoom,out var freePose,out _);
                Expect((previous-freePose).magnitude<0.06f,
                    "At a wide zoom, ground limits pitch before wall-style retraction changes framing");
            }
            ZInput.Delta=new(5,15);
            var turned=Frame().Item1;
            Expect(orbit.PoseFrame==Time.frameCount-1 && Near(orbit.Yaw,190) &&
                (previous-turned).magnitude>0.12f && MathF.Abs(turned.y-previous.y)<0.03f,
                "A diagonal drag along flat ground still rotates horizontally at the lower limit");
            ZInput.Delta=new(0,-0.5f);
            var raised=Frame().Item1;
            Expect(orbit.Pitch>limitPitch+0.5f && raised.y>turned.y+0.01f && Near(orbit.Zoom,zoom),
                "First reverse drag lifts the camera immediately after sustained downward input");
        }

        Fresh(); Physics.Ground=true; Physics.GroundSlope=0.15f; Frame();
        ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false;
        ZInput.Delta=new(0,50); var low=Frame().Item1;
        ZInput.Delta=new(45,0); var uphill=Frame().Item1;
        Expect(_povAppearanceCamera.PoseFrame==Time.frameCount-1 && Near(_povAppearanceCamera.Yaw,270) &&
            uphill.y>low.y+0.1f && Physics.AboveGround(uphill)>=0.549f,
            "Turning uphill rechecks the available pitch at the new heading");
        Physics.Wall=true; Physics.Distance=0.35f;
        Expect(Frame().Item1.x==99 && _povAppearanceCamera.PoseFrame<0,
            "A new nearby wall can still release a previously ground-limited orbit");
    }

    private static void CheckMovement()
    {
        Vector3 forward = new(0f,0f,1f), right = new(1f,0f,0f);
        Fresh();
        ExpectDirection(Move(forward),forward,"Before the first displayed pose W keeps its gameplay direction");
        Frame();
        ExpectDirection(Move(forward),new(0f,0f,-1f),"In front view W moves away from the camera");
        Time.frameCount--;
        ExpectDirection(Move(forward),new(0f,0f,-1f),"A movement call in the camera render frame uses the same heading");
        Time.frameCount++;
        ExpectDirection(Move(right),new(-1f,0f,0f),"In front view D moves screen-right");
        ExpectDirection(Move(new()),new(),"A zeroed movement command stays zero");
        ZInput.Held=ZInput.Down=true; Frame(); ZInput.Down=false;
        ZInput.Delta=new(-45f,-40f); Frame();
        ZInput.Held=false; Input.mouseScrollDelta=new(0f,2f); Frame();
        Expect(!_povAppearanceCamera.Dragging && Near(_povAppearanceCamera.Yaw,90f) &&
            Near(_povAppearanceCamera.Pitch,35f) && _povAppearanceCamera.Zoom<1f,"Side view persists after releasing drag and zooming");
        ExpectDirection(Move(forward),right,"After drag release W uses the last rendered horizontal heading");
        ExpectDirection(Move(new(0f,0f,-1f)),new(-1f,0f,0f),"In side view S moves toward the camera");
        ExpectDirection(Move(new(-1f,0f,0f)),forward,"In side view A moves screen-left");
        ExpectDirection(Move(new(.3f,0f,.4f)),new(.4f,0f,-.3f),"Diagonal direction and analog magnitude survive rotation");
        ExpectDirection(Move(new()),new(),"Drag, zoom and idle input cannot start moving the player");
        ExpectDirection(Player.m_localPlayer.transform.eulerAngles,new(),"Dragging or mapping input does not write the player's rotation");

        _povCharacterView.Tab=1;
        ExpectDirection(Move(forward),forward,"Switching tab restores gameplay before the next camera frame");
        Fresh(); Frame(); InventoryGui.Visible=false;
        ExpectDirection(Move(forward),forward,"Closing inventory restores movement immediately");
        Fresh(); Frame(); Physics.Inside=true; Frame();
        ExpectDirection(Move(forward),forward,"A frame with native camera collision fallback also uses native movement");
        Physics.Inside=false; Frame();
        ExpectDirection(Move(forward),new(0f,0f,-1f),"Movement switches back when a preview pose can be shown again");
        Frame(false);
        ExpectDirection(Move(forward),forward,"Other camera patches which skip the pose keep native movement");

        // Unity applies camera rotations after GetCameraPosition. Verify that movement
        // uses the displayed heading even if another camera hook adjusts the rotation.
        Fresh(); Frame();
        GameCamera.instance.transform.forward=Quaternion.Euler(30f,45f,0f)*forward;
        Vector3 gameLook=Quaternion.Euler(-25f,110f,0f)*forward;
        Vector3 expected=Quaternion.Euler(0f,45f,0f)*new Vector3(-.6f,0f,.8f);
        ExpectDirection(Move(new(-.6f,0f,.8f),gameLook),expected,"Movement follows rendered yaw with a pitched, independently turned gameplay look");
        Time.frameCount+=2;
        ExpectDirection(Move(forward),forward,"A stale preview no longer owns movement");

        foreach(Action block in new Action[] {()=>UnifiedPopup.Visible=true,()=>Chat.instance=new(){Focus=true},
            ()=>InventoryGui.instance.m_splitDialog=new(),()=>ZInput.Gamepad=true,()=>Player.m_localPlayer.m_autoRun=true,
            ()=>Player.m_localPlayer.Doodad=new(),()=>Application.isFocused=false })
        {
            Fresh(); Frame(); block();
            ExpectDirection(Move(forward),forward,"UI focus, modal, gamepad, autorun and vehicle input keep their existing direction");
            UnifiedPopup.Visible=ZInput.Gamepad=false; Chat.instance=null; Application.isFocused=true;
        }
        Fresh(); Frame();
        ExpectDirection(Move(forward,autoRun:true),forward,"An autorun command follows the game's heading");
        ExpectDirection(Move(forward,original:false),forward,"Do not remap a SetControls call skipped by another prefix");
        ExpectDirection(Move(forward,player:new()),forward,"Remote players retain their own input frame");
    }

    private static Vector3 Move(Vector3 input, Vector3? look=null, bool autoRun=false, bool original=true, Player player=null)
    {
        // Resolve movement exactly as vanilla Player.SetControls does after the prefix.
        Vector3 forward = look ?? Vector3.forward;
        OrientAppearanceMovement(player ?? Player.m_localPlayer,ref input,autoRun,forward,original);
        forward.y=0f;
        forward.Normalize();
        return input.z*forward + input.x*Vector3.Cross(Vector3.up,forward);
    }
}
""";
}
