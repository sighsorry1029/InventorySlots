using System.Reflection;
using ItemData = ItemDrop.ItemData;

namespace CraftFrom
{
    public static class API
    {
        internal static bool Installed, FailLargePreview, RejectReceipt;
        public static int MaterialContractVersion { get; set; } = 1;
        internal static int ChestStock;
        internal static int Calls;
        internal static string[] Names = Array.Empty<string>();
        internal static int[] Amounts = Array.Empty<int>();
        internal static int Maximum;
        internal static Func<ItemData, bool>? BackpackFilter;
        internal static Action? Finish, ReportCancellation;
        internal static int Receipts, Rollbacks;
        internal sealed class Ticket(Action finish) : IDisposable
        {
            public void Dispose()
            {
                if (ReferenceEquals(Finish, finish)) Finish = null;
            }
        }

        public static int GetAvailableMaterialUnits(Player player, string[] names, int[] amounts, int maximum,
            Func<ItemData, bool> filter)
        {
            if (FailLargePreview && amounts[0] > 1) throw new InvalidOperationException("preview interrupted");
            int count = player.GetInventory().Items.Where(i => i.Id == names[0] && filter(i)).Sum(i => i.m_stack);
            return Math.Min(Math.Min(256, maximum), (ChestStock + count) / amounts[0]);
        }

        public static IDisposable RequestMaterialUse(Player player, string[] names, int[] amounts, int maximum,
            Func<ItemData, bool> filter, Func<bool> validate, Action<int, Action> apply, Action<int> rollback,
            Action<int, string> completed)
        {
            Calls++;
            Names = names; Amounts = amounts; Maximum = maximum; BackpackFilter = filter;
            ReportCancellation = () => completed(0, "cancelled");
            Finish = () =>
            {
                if (!validate()) { completed(0, "stale"); return; }
                bool paid = false;
                try
                {
                    apply(0, () =>
                    {
                        if (RejectReceipt) throw new InvalidOperationException("Receipt rejected.");
                        paid = true;
                        Receipts++;
                    });
                }
                catch (InvalidOperationException) when (RejectReceipt) { }
                if (!paid) { Rollbacks++; rollback(0); }
                completed(paid ? 1 : 0, paid ? "success" : "failed");
            };
            return new Ticket(Finish);
        }
    }
}

namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
    {
        // Only plugin discovery is stubbed; the production adapter binds the typed public API above.
        private sealed class CompatApiRuntimeState<T> where T : class
        {
            public T? Api;
            public bool ReflectionFailed;
        }
        private delegate bool CompatApiFactory<T>(Assembly assembly, out T? api, out string detail) where T : class;
        private static bool TryGetCompatApi<T>(string guid, string capability, CompatApiRuntimeState<T> state,
            CompatApiFactory<T> factory, string warning, out T? api) where T : class
        {
            api = state.Api;
            if (api != null) return true;
            if (state.ReflectionFailed || !CraftFrom.API.Installed) return false;
            if (!factory(typeof(CraftFrom.API).Assembly, out api, out _)) { state.ReflectionFailed = true; return false; }
            state.Api = api;
            return true;
        }
        private static bool MarkCompatReflectionFailed<T>(CompatApiRuntimeState<T> state, string detail, string warning)
            where T : class { state.ReflectionFailed = true; return false; }

        internal static void CheckNativeCraftFromMaterials()
        {
            void Check(bool success, string message) { if (!success) throw new Exception(message); }
            void ResetBinding() { NativeCraftFromRuntime.Api = null; NativeCraftFromRuntime.ReflectionFailed = false; }
            try
            {
                Check(GetNativeCraftFromMaterials() == null, "Absent CraftFrom must leave ordinary payment available.");
                CraftFrom.API.Installed = true;
                CraftFrom.API.MaterialContractVersion = 2;
                Check(GetNativeCraftFromMaterials() == null, "Unknown material contract must not bind.");
                ResetBinding();
                CraftFrom.API.MaterialContractVersion = 1;
                var api = GetNativeCraftFromMaterials()!;
                var player = new Player();
                var target = new ItemData { Id = "Ore", m_stack = 4 };
                var carried = new ItemData { Id = "Ore", m_stack = 2 };
                var equipped = new ItemData { Id = "Ore", m_stack = 8, m_equipped = true };
                player.GetInventory().Items.AddRange(new[] { target, equipped, carried });
                CraftFrom.API.ChestStock = 6;
                Check(api.Count(player, target, "Ore", 10, out var bound) == 8 && !bound,
                    "Count exact payable stacks and exclude the target and equipped item.");
                CraftFrom.API.ChestStock = 400;
                Check(api.Count(player, target, "Ore", 400, out bound) == 400 && bound &&
                    api.Count(player, target, "Ore", 403, out bound) == 256 && bound,
                    "A saturated count must identify affordability on both sides of the actual stock.");
                var cost = NativeTransmogCost.Materials(new Dictionary<string, int> { ["Iron"] = 8, ["Flint"] = 2 });
                int applied = 0, completed = -1;
                var ticket = api.Request(player, target, cost, () => true, (_, receipt) => { applied++; receipt(); },
                    _ => throw new Exception("Committed change was rolled back."), (units, _) => completed = units);
                Check(CraftFrom.API.Calls == 1 && CraftFrom.API.Maximum == 1 && CraftFrom.API.Names.SequenceEqual(new[] { "Flint", "Iron" })
                    && CraftFrom.API.Amounts.SequenceEqual(new[] { 2, 8 }) && !CraftFrom.API.BackpackFilter!(target)
                    && !CraftFrom.API.BackpackFilter(equipped) && CraftFrom.API.BackpackFilter(carried) && applied == 0,
                    "Submit exactly one transaction with all costs and the backpack filter, without applying early.");
                CraftFrom.API.Finish!();
                Check(applied == 1 && completed == 1, "Appearance receipts and completion must reach the provider and caller.");
                ticket.Dispose();
                Check(CraftFrom.API.Finish == null, "Pass the provider cancellation ticket back to the caller.");

                CraftFrom.API.FailLargePreview = true;
                Check(api.Count(player, target, "Ore", 500, out bound) == 2 && !bound && GetNativeCraftFromMaterials() == null,
                    "A broken preview disables just the provider and leaves an exact carried quantity.");
            }
            finally
            {
                CraftFrom.API.Installed = CraftFrom.API.FailLargePreview = false;
                CraftFrom.API.MaterialContractVersion = 1;
                CraftFrom.API.ChestStock = CraftFrom.API.Calls = 0;
                CraftFrom.API.Finish = null;
                ResetBinding();
            }
        }
    }
}
