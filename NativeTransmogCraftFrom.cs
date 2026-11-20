using System;
using System.Linq;
using System.Reflection;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string NativeCraftFromGuid = "sighsorry.CraftFrom";
    private const string NativeCraftFromWarning = "CraftFrom appearance material integration disabled";
    private static readonly CompatApiRuntimeState<NativeCraftFromMaterials> NativeCraftFromRuntime = new();

    private static NativeCraftFromMaterials? GetNativeCraftFromMaterials()
    {
        TryGetCompatApi(NativeCraftFromGuid, "CraftFrom appearance materials", NativeCraftFromRuntime,
            NativeCraftFromMaterials.TryCreate, NativeCraftFromWarning, out var api);
        return api;
    }

    private static T BindCraftFromMethod<T>(Type api, string name) where T : Delegate
    {
        var signature = typeof(T).GetMethod("Invoke")!;
        var arguments = signature.GetParameters().Select(p => p.ParameterType).ToArray();
        var method = api.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly,
            null, arguments, null);
        if (method == null || method.ReturnType != signature.ReturnType)
            throw new MissingMethodException(api.FullName, name);
        return (T)Delegate.CreateDelegate(typeof(T), method);
    }

    private sealed class NativeCraftFromMaterials
    {
        private delegate int CountUnits(Player player, string[] names, int[] amounts, int maximum,
            Func<ItemData, bool> inventoryFilter);
        private delegate IDisposable RequestUnits(Player player, string[] names, int[] amounts, int maximum,
            Func<ItemData, bool> inventoryFilter, Func<bool> validate, Action<int, Action> apply,
            Action<int> rollback, Action<int, string> completed);

        private readonly Func<int> _contract;
        private readonly CountUnits _count;
        private readonly RequestUnits _request;

        private NativeCraftFromMaterials(Type api, Func<int> contract)
        {
            _contract = contract;
            _count = BindCraftFromMethod<CountUnits>(api, "GetAvailableMaterialUnits");
            _request = BindCraftFromMethod<RequestUnits>(api, "RequestMaterialUse");
        }

        internal static bool TryCreate(Assembly assembly, out NativeCraftFromMaterials? result, out string detail)
        {
            var api = assembly.GetType("CraftFrom.API", true)!;
            var contract = BindCraftFromMethod<Func<int>>(api, "get_MaterialContractVersion");
            if (contract() != 1)
            {
                result = null;
                detail = "unsupported material transaction contract";
                return false;
            }
            result = new NativeCraftFromMaterials(api, contract);
            detail = string.Empty;
            return true;
        }

        internal int Count(Player player, ItemData? target, string prefab, int required, out bool atLeast)
        {
            // Contract 1 caps even a single-ingredient preview at 256 units.
            // A second query checks the full price when it exceeds that display bound.
            const int maximum = 256;
            atLeast = false;
            try
            {
                var names = new[] { prefab };
                bool Include(ItemData item) => CanSpendNativeTransmogItem(player, target, item);
                int count = _count(player, names, new[] { 1 }, maximum, Include);
                if (count < maximum) return count;
                atLeast = true;
                return required > maximum && _count(player, names, new[] { required }, 1, Include) == 1
                    ? required : maximum;
            }
            catch (Exception error)
            {
                atLeast = false;
                Disable(error);
                return GetNativeTransmogOwned(player, target, prefab);
            }
        }

        internal IDisposable Request(Player player, ItemData target, NativeTransmogCost cost, Func<bool> validate,
            Action<int, Action> apply, Action<int> rollback, Action<int, string> completed)
        {
            try
            {
                if (_contract() != 1) throw new InvalidOperationException("CraftFrom material contract changed.");
                return _request(player, cost.Items.Select(item => item.Prefab).ToArray(),
                    cost.Items.Select(item => item.Amount).ToArray(), 1,
                    item => CanSpendNativeTransmogItem(player, target, item), validate, apply, rollback, completed);
            }
            catch (Exception error)
            {
                Disable(error);
                throw;
            }
        }

        private static void Disable(Exception error)
        {
            NativeCraftFromRuntime.Api = null;
            if (!NativeCraftFromRuntime.ReflectionFailed)
                MarkCompatReflectionFailed(NativeCraftFromRuntime, error.GetBaseException().Message, NativeCraftFromWarning);
        }
    }
}
