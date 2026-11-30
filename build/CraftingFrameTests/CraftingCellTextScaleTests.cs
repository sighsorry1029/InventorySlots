using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class CraftingCellTextScaleTests
{
    internal static void Run()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CraftingCellTextScale.cs"))) dir = dir.Parent;
        if (dir == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var source = File.ReadAllText(Path.Combine(dir.FullName, "CraftingCellTextScale.cs"));
        var compilation = CSharpCompilation.Create("CraftingTextScaleTests",
            new[] { CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText(Host) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        var type = Assembly.Load(output.ToArray()).GetType("InventorySlots.InventorySlotsPlugin")!;
        try { type.GetMethod("CheckScale")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
namespace InventorySlots {
    public sealed partial class InventorySlotsPlugin {
        static class CraftingGrid { public static Transform? RecipeGrid; }
        static class CraftingRecipes { public static List<CraftingRecipeGridCell> GridCells = new(); }
        class CraftingRecipeGridCell {
            public GameObject Go = new();
            public TMP_Text Name = new(), Amount = new(), Quality = new();
        }
        public static void CheckScale() {
            var tracker = new CraftingCellTextScale();
            CraftingGrid.RecipeGrid = tracker.transform;
            var cell = new CraftingRecipeGridCell();
            CraftingRecipes.GridCells.Add(cell);
            cell.Quality.isTextObjectScaleStatic = true; // Original TMP setting belongs to the user.
            cell.Amount.isActiveAndEnabled = false;
            void Lifecycle(string name) => tracker.GetType().GetMethod(name, BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(tracker,null);
            void Check(bool expected, string step) {
                if (cell.Name.isTextObjectScaleStatic != expected || !cell.Quality.isTextObjectScaleStatic)
                    throw new Exception(step);
            }
            Lifecycle("OnEnable");
            Canvas.Render(); Check(false,"first render needs native TMP");
            Canvas.Render(); Check(true,"settled grid");
            int reads = Material.Reads;
            for (int i=0;i<30;i++) Canvas.Render();
            if (reads != Material.Reads || cell.Amount.isTextObjectScaleStatic) throw new Exception("idle or hidden text visited");
            tracker.transform.lossyScale = (1.3f, 1.3f);
            Canvas.Render(); Check(false,"native while scaling");
            tracker.transform.lossyScale = (1.6f, 1.6f);
            Canvas.Render(); Check(false,"native during animation");
            Canvas.Render(); Check(true,"settled after animation");
            cell.Amount.isActiveAndEnabled = true;
            cell.Name.fontSharedMaterial.Env = new ObjectRef();
            cell.Name.DirtyMaterial();
            Canvas.Render(); Check(false,"environment material stays dynamic");
            if (!cell.Amount.isTextObjectScaleStatic) throw new Exception("rebound active amount missed");
            cell.Name.fontSharedMaterial.Env = null;
            cell.Name.DirtyMaterial();
            Canvas.Render(); Check(true,"restored font material resumes tracking without rebinding");
            cell.Name.isUsingLegacyAnimationComponent = true;
            tracker.CellsChanged = true;
            Canvas.Render(); Check(false,"animated label stays dynamic");
            cell.Name.isUsingLegacyAnimationComponent = false;
            if (cell.Name.Subscriptions != 1) throw new Exception("scale or material changes resubscribed");
            var retired = new CraftingRecipeGridCell();
            CraftingRecipes.GridCells.Add(retired);
            tracker.CellsChanged = true;
            Canvas.Render();
            retired.Name.isActiveAndEnabled = false;
            CraftingRecipes.GridCells.Remove(retired);
            tracker.CellsChanged = true;
            Canvas.Render();
            if (retired.Name.isTextObjectScaleStatic || retired.Name.Subscribers != 0 || !retired.Name.RemovedFromQueue)
                throw new Exception("inactive label retained after pool shrink");
            Lifecycle("OnDisable");
            if (cell.Amount.isTextObjectScaleStatic || cell.Name.Subscribers != 0) throw new Exception("disabled tracker retains active label");
            Lifecycle("OnEnable");
            Canvas.Render(); Check(false,"reopened tab");
            Canvas.Render(); Check(true,"reopened tab settled");
            Lifecycle("OnDisable");
        }
    }
}
namespace UnityEngine {
    public class ObjectRef { public static implicit operator bool(ObjectRef? o) => o != null; }
    public class Transform { public (float x,float y) lossyScale = (1,1); }
    public class GameObject : ObjectRef { public bool activeInHierarchy = true; }
    public class MonoBehaviour : ObjectRef { public GameObject gameObject = new(); public Transform transform = new(); }
    public static class Canvas { public static event Action? preWillRenderCanvases; public static void Render()=>preWillRenderCanvases?.Invoke(); }
    public class Material : ObjectRef {
        public static int Reads; public ObjectRef? Env;
        public bool HasProperty(int _) { Reads++; return true; }
        public ObjectRef? GetTexture(int _) => Env;
    }
}
namespace TMPro {
    public class TMP_Text : MonoBehaviour {
        public bool isActiveAndEnabled = true, isTextObjectScaleStatic, isUsingLegacyAnimationComponent, RemovedFromQueue;
        public int Subscriptions, Subscribers;
        public Material fontSharedMaterial = new();
        event UnityEngine.Events.UnityAction? Dirty;
        public void RegisterDirtyMaterialCallback(UnityEngine.Events.UnityAction? action) { Dirty += action; Subscriptions++; Subscribers++; }
        public void UnregisterDirtyMaterialCallback(UnityEngine.Events.UnityAction? action) { Dirty -= action; Subscribers--; }
        public void DirtyMaterial() => Dirty?.Invoke();
    }
    public static class TMP_UpdateManager { public static void UnRegisterTextElementForRebuild(TMP_Text text) => text.RemovedFromQueue = true; }
    public static class ShaderUtilities { public const int ID_EnvMap = 1; }
}
namespace UnityEngine.Events { public delegate void UnityAction(); }
""";
}
