using System.Reflection;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots
{
    internal enum AppearanceCommandPermission { Denied, Pending, Allowed }
    internal static class AppearanceCommandAccess
    {
        internal static AppearanceCommandPermission Verdict;
        internal static AppearanceCommandPermission Check(Player player) => Verdict;
    }

    public sealed partial class InventorySlotsPlugin
    {
        private static string LocalizeUi(string key, string fallback) => fallback;

        internal static void TestAppearanceCommand()
        {
            static void Check(bool pass, string message)
            {
                if (!pass) throw new Exception(message);
            }
            var db = ObjectDB.instance;
            db.m_items.Clear();
            db.m_recipes.Clear();
            string[] ids = { "WolfCape", "Modded Hat" };
            foreach (var id in ids)
            {
                var item = new ItemData { Id = id };
                item.m_shared.m_name = "$" + id;
                item.m_shared.m_itemType = ItemData.ItemType.Helmet;
                db.m_items.Add(new UnityEngine.GameObject(id, new ItemDrop { m_itemData = item }));
            }
            InvalidateNativeTransmogCatalog();
            var player = Player.m_localPlayer = new Player { Id = 61 };
            Game.instance = null;
            var terminal = new Terminal();
            RegisterAppearanceCommand();
            var command = Terminal.commands["inventoryslots_appearance"];
            string Run(string args)
            {
                terminal.Messages.Clear();
                command.Run(new Terminal.ConsoleEventArgs { Context = terminal, ArgsAll = args });
                return terminal.Messages.Single();
            }
            bool IsKnown(string id) => IsNativeTransmogAcquired(player, id);
            Check(Run("").Contains("<learn|unlearn>") && Run("learn").Contains("<learn|unlearn>") &&
                  Run("forget all").Contains("<learn|unlearn>") && player.m_customData.Count == 0,
                "Missing target or invalid verb reports usage and does not write");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Denied;
            Check(Run("learn all").Contains("Only the host") && player.m_customData.Count == 0, "A denied command cannot grant any look");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Pending;
            Check(Run("learn all").Contains("Verifying") && player.m_customData.Count == 0, "Pending permission prompts a retry and grants nothing");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Allowed;
            player.IsOwned = false;
            Check(Run("learn all").Contains("ready") && player.m_customData.Count == 0, "A player that is not ready cannot change grants");
            player.IsOwned = true;
            Check(Run("learn Fake").Contains("Fake") && player.m_customData.Count == 0, "An invalid target reports its name and cannot grant anything");
            Check(Run("  LeArN\tModded Hat ").Contains("Modded Hat: 1") && IsKnown("Modded Hat") && !IsKnown("WolfCape"),
                "Allowed commands accept canonical prefab IDs containing spaces and report the actual change");
            Check(Run("learn Modded Hat").Contains("Modded Hat: 0") && Run("learn all").Contains("all: 1") && ids.All(IsKnown),
                "Idempotent and bulk command results include the number of changed grants");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Denied;
            Check(Run("unlearn all").Contains("Only the host") && ids.All(IsKnown), "Revoked admin access blocks removal of an existing grant");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Allowed;
            Check(Run("unlearn WolfCape").Contains("WolfCape: 1") && !IsKnown("WolfCape") && IsKnown("Modded Hat") &&
                  Run("unlearn all").Contains("all: 1") && !IsKnown("Modded Hat"), "Single and bulk removal operate on the current character");
            UnregisterAppearanceCommand();
            Check(!Terminal.commands.ContainsKey("inventoryslots_appearance"), "Shutdown removes the registered command");
            Console.WriteLine("Appearance console command passed (registration, syntax, permission verdicts, readiness and grant results).");
        }
    }
}

public sealed class Terminal
{
    public static readonly Dictionary<string, ConsoleCommand> commands = new();
    public readonly List<string> Messages = new();
    public void AddString(string text) => Messages.Add(text);
    public sealed class ConsoleEventArgs
    {
        public string ArgsAll = "";
        public Terminal Context = null!;
    }
    public sealed class ConsoleCommand
    {
        public readonly Action<ConsoleEventArgs> Run;
        public ConsoleCommand(string name, string description, Action<ConsoleEventArgs> run, Func<List<string>> optionsFetcher)
        {
            commands[name] = this;
            Run = run;
        }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo? Field(Type type, string name) => type.GetField(name);
    }
}
