using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // The game writes stack counts as ushort. A large wallet is enabled only
    // after checking PoV's active serialization hooks AND their called helpers.
    // This checks a narrow behavior surface, not a DLL version/hash allowlist.
    internal static bool InstallPathOfValheimanWallet(PathOfValheimanStorageBridge bridge, Harmony harmony)
    {
        MethodInfo? weight = null, death = null;
        try
        {
            VerifyPathOfValheimanWalletSerialization(bridge.Assembly);
            weight = bridge.Require("PassiveTree.Gear.Wallet+Weight", "Postfix", typeof(void), typeof(Inventory));
            death = bridge.Require("PassiveTree.Gear.Wallet+KeptOnDeath", "Prefix", typeof(void), typeof(Player), typeof(List<ItemData>).MakeByRefType());
            MethodInfo finalizer = bridge.Require("PassiveTree.Gear.Wallet+KeptOnDeath", "Finalizer", typeof(void), typeof(Player), typeof(List<ItemData>));
            CheckWalletMethod(weight, "C81F0419EE9B76E0D827337C06FE3588101432C0E896E9661BD84527D42E31B3");
            CheckWalletMethod(death, "0BB3E7906B7A83058320FEAE12610E394B558BF756F35FB19E96532C75230E1F");
            CheckWalletMethod(finalizer, "F6F2AEF15AF8DC3DF7214116E6B05528A4B21C05D3618BD18D7F7BDE41BBF291");
            harmony.Patch(weight, prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(RunNativeWalletWeight)));
            harmony.Patch(death, prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(RunNativeWalletDeath)));
            return true;
        }
        catch (Exception error)
        {
            if (weight != null) harmony.Unpatch(weight, AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), nameof(RunNativeWalletWeight)));
            if (death != null) harmony.Unpatch(death, AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), nameof(RunNativeWalletDeath)));
            Log.LogWarning("PoV coin wallet cell is unavailable; ordinary coin handling is retained: " + error.GetBaseException().Message);
            return false;
        }
    }

    private static void CheckWalletMethod(MethodInfo method, string shape)
    {
        if (method == null || PathOfValheimanOverlayShape(method, PatchProcessor.GetOriginalInstructions(method)) != shape)
            throw new NotSupportedException("PoV large-stack contract changed: " + method?.DeclaringType?.Name + "." + method?.Name);
    }

    private static void VerifyPathOfValheimanWalletSerialization(Assembly assembly)
    {
        Type wallet = assembly.GetType("PassiveTree.Gear.Wallet", true)!;
        var item = typeof(ItemData);
        var inventory = typeof(Inventory);
        var integer = typeof(int);
        var itemVersion = typeof(Game).Assembly.GetType("Version+Item", true)!;
        MethodInfo save = AccessTools.DeclaredMethod(item, "Save", new[] { typeof(ZPackage) });
        MethodInfo loadItem = AccessTools.DeclaredMethod(item, "Load", new[] { typeof(ZPackage), item, itemVersion });

        MethodInfo Method(Type type, string name, Type returns, params Type[] parameters)
        {
            MethodInfo? method = AccessTools.DeclaredMethod(type, name, parameters);
            if (method == null || !method.IsStatic || method.ReturnType != returns)
                throw new NotSupportedException("PoV large-stack signature changed: " + type.Name + "." + name);
            return method;
        }

        void Hook(MethodInfo target, MethodInfo method, string shape, params string[] injections)
        {
            if (!method.GetParameters().Select(p => p.Name).SequenceEqual(injections))
                throw new NotSupportedException("PoV large-stack injection changed: " + method.DeclaringType?.Name + "." + method.Name);
            CheckWalletMethod(method, shape);
            Patches? info = Harmony.GetPatchInfo(target);
            var patches = method.Name == "Prefix" ? info?.Prefixes : method.Name == "Postfix" ? info?.Postfixes : info?.Finalizers;
            if (patches == null || patches.Count(p => p.owner == PathOfValheimanGuid && p.PatchMethod == method) != 1)
                throw new NotSupportedException("PoV large-stack hook is not active: " + method.DeclaringType?.Name + "." + method.Name);
        }

        Type savePatch = wallet.GetNestedType("BigStackSave", BindingFlags.NonPublic)!;
        Hook(save, Method(savePatch, "Prefix", typeof(void), item),
            "BF0092B9996855273FBCB4E701403EDBA21FF98322721F04738D0D6982163BB3", "__instance");
        Hook(save, Method(savePatch, "Finalizer", typeof(void), item),
            "3F35F98A5415FE0A54A44EF5ED5124CC3DEA1AA96E30D073EE5CF6F337A9CD4B", "__instance");
        CheckWalletMethod(Method(wallet, "get_CoinShared", typeof(ItemData.SharedData)),
            "A13C7EA13A90DB0D3F5A2AD116551D0C5984F6A25A37557F1D18B1F0C546B2BB");
        CheckWalletMethod(Method(wallet, "IsCoins", typeof(bool), item),
            "E8B0398E41094E9E5CA0D76CA8D3E26DCDFD5E26B87685ECED8FE732B99B54CA");

        Type loadPatch = wallet.GetNestedType("BigStackLoad", BindingFlags.NonPublic)!;
        bool liftsByPrefab = AccessTools.DeclaredMethod(loadPatch, "Postfix", new[] { item, integer }) != null;
        if (liftsByPrefab)
        {
            Hook(loadItem, Method(loadPatch, "Postfix", typeof(void), item, integer),
                "4B77728D94CB7FCF95DD70F1F807CC4905D88CBEB1F2BE3719BDC09F3260D363", "itemData", "__result");
            FieldInfo? coinHash = AccessTools.DeclaredField(wallet, "CoinHash");
            if (coinHash?.FieldType != integer || !coinHash.IsStatic || !coinHash.IsInitOnly ||
                (int)coinHash.GetValue(null)! != "Coins".GetStableHashCode())
                throw new NotSupportedException("PoV large-stack Coins prefab identity changed");
            CheckWalletMethod(Method(wallet, "LoadStart", typeof(void)),
                "77B3237A06AAE057346997159E4FCF2BF902C9EED34FE12163315B3CC23E55D1");
            CheckWalletMethod(Method(wallet, "LiftFor", typeof(void), integer, item),
                "AEFA709C53EFB5E3F28D3D1F3A524311C446F93C216AD188FEDD5FBA4ED35B5E");
            CheckWalletMethod(Method(wallet, "LoadDone", typeof(void), inventory),
                "9C1E1307EC3CDAC75995AE7E8E4BCEDB3CBC8D41EA4D66E1AA302B6E19E96CBD");
        }
        else
        {
            Hook(loadItem, Method(loadPatch, "Postfix", typeof(void), item),
                "FBBFBEE4B75405F08DEA721ABE3724A16BB22EC0149E53169C9119E57B5DA6D4", "itemData");
            CheckWalletMethod(Method(wallet, "LiftForLoad", typeof(void), integer.MakeByRefType()),
                "072D23FAD9DAB2A1A1D581B84E95CDF680ED32DBFE2880699411FB722C02F2A5");
            CheckWalletMethod(Method(wallet, "LoadDone", typeof(void), inventory, integer),
                "BC411D4F3879CE69842487F802F2974F90652087DE16F8A3DBF389ABF44CCD32");
        }

        foreach (string typeName in new[] { "CoinLoad", "CoinLoadFlag" })
        {
            var targetArgs = typeName == "CoinLoad" ? new[] { typeof(ZPackage) } : new[] { typeof(ZPackage), typeof(bool) };
            var target = AccessTools.DeclaredMethod(inventory, "Load", targetArgs);
            Type patch = wallet.GetNestedType(typeName, BindingFlags.NonPublic)!;
            if (liftsByPrefab)
            {
                Hook(target, Method(patch, "Prefix", typeof(void)),
                    "078F0A65DFB66747646E84CF0BAC3974806EB707B42569F1B5336C020596C6E0");
                Hook(target, Method(patch, "Finalizer", typeof(void), inventory),
                    "94DA34D301C6037642BB3CA79D41702CABB09A18B35222299FF0FE51DA6655B5", "__instance");
            }
            else
            {
                Hook(target, Method(patch, "Prefix", typeof(void), integer.MakeByRefType()),
                    "7806E53F9278D5B14B9E4B316877E94E5CDB449027E2C414E68FFEF609D61E1C", "__state");
                Hook(target, Method(patch, "Finalizer", typeof(void), inventory, integer),
                    "D43CE77166ADBEA65F0F45A51125EC3F894ED0676B83BB7CF068E27CCCF61B8E", "__instance", "__state");
            }
        }
    }
}
