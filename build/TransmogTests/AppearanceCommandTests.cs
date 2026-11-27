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
            var command = Terminal.commands["is_appearance"];
            Check(command.Options().SequenceEqual(new[] { "learn", "unlearn" }), "Tab offers the two bulk actions");
            string Run(string args)
            {
                terminal.Messages.Clear();
                command.Run(new Terminal.ConsoleEventArgs { Context = terminal, ArgsAll = args });
                return terminal.Messages.Single();
            }
            bool IsKnown(string id) => IsNativeTransmogAcquired(player, id);
            Check(Run("") == "is_appearance <learn|unlearn>" && Run("forget") == "is_appearance <learn|unlearn>" &&
                  player.m_customData.Count == 0, "A missing or invalid verb reports usage and does not write");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Denied;
            Check(Run("learn").Contains("Only the host") && player.m_customData.Count == 0, "A denied command cannot grant any look");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Pending;
            Check(Run("learn").Contains("Verifying") && player.m_customData.Count == 0, "Pending permission prompts a retry and grants nothing");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Allowed;
            player.IsOwned = false;
            Check(Run("learn").Contains("ready") && player.m_customData.Count == 0, "A player that is not ready cannot change grants");
            player.IsOwned = true;
            Check(Run("  LeArN  ") == "Added 2 appearance grants." && ids.All(IsKnown),
                "Learn grants the complete supported catalog without a target");
            Check(Run("learn").Contains("Added 0") && ids.All(IsKnown), "A repeated grant reports no changes");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Denied;
            Check(Run("unlearn").Contains("Only the host") && ids.All(IsKnown), "Revoked admin access blocks removal of an existing grant");
            AppearanceCommandAccess.Verdict = AppearanceCommandPermission.Allowed;
            Check(Run("unlearn\tWolfCape").Contains("Removed 2") && !ids.Any(IsKnown) &&
                  Run("unlearn").Contains("Removed 0"), "Unlearn clears every grant and ignores trailing text");
            UnregisterAppearanceCommand();
            Check(!Terminal.commands.ContainsKey("is_appearance"), "Shutdown removes the registered command");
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
        public readonly Func<List<string>> Options;
        public ConsoleCommand(string name, string description, Action<ConsoleEventArgs> run, Func<List<string>> optionsFetcher)
        {
            commands[name] = this;
            Run = run;
            Options = optionsFetcher;
        }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo? Field(Type type, string name) => type.GetField(name);
        public static MethodInfo Method(Type type, string name, Type[] arguments) =>
            type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;
        public static T MethodDelegate<T>(MethodInfo method) where T : Delegate => method.CreateDelegate<T>();
    }
}
