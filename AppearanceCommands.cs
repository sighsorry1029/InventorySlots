using System;
using System.Collections.Generic;
using HarmonyLib;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string AppearanceCommandName = "is_appearance";
    private const string AppearanceCommandUsage = AppearanceCommandName + " <learn|unlearn>";
    private static Terminal.ConsoleCommand? _appearanceCommand;

    private static void RegisterAppearanceCommand()
    {
        _appearanceCommand = new Terminal.ConsoleCommand(AppearanceCommandName,
            AppearanceCommandUsage + " — Grant all supported appearances or clear your character's admin grants.",
            RunAppearanceCommand, optionsFetcher: () => new List<string> { "learn", "unlearn" });
    }

    private static void UnregisterAppearanceCommand() => UnregisterOwnedCommand(AppearanceCommandName, ref _appearanceCommand);

    private static void UnregisterOwnedCommand(string name, ref Terminal.ConsoleCommand? command)
    {
        if (command == null) return;
        if (AccessTools.Field(typeof(Terminal), "commands")?.GetValue(null) is Dictionary<string, Terminal.ConsoleCommand> commands &&
            commands.TryGetValue(name, out var current) && ReferenceEquals(current, command))
        {
            commands.Remove(name);
        }
        command = null;
    }

    internal static void RunAppearanceCommand(Terminal.ConsoleEventArgs args)
    {
        string arguments = args.ArgsAll.Trim();
        int split = arguments.IndexOfAny(new[] { ' ', '\t' });
        string verb = split < 0 ? arguments : arguments.Substring(0, split);
        bool learn = string.Equals(verb, "learn", StringComparison.OrdinalIgnoreCase);
        if (!learn && !string.Equals(verb, "unlearn", StringComparison.OrdinalIgnoreCase))
        {
            args.Context.AddString(AppearanceCommandUsage);
            return;
        }

        Player? player = Player.m_localPlayer;
        if (player == null || ObjectDB.instance == null || !CanChangeNativeAppearance(player))
        {
            args.Context.AddString(LocalizeUi("$inventoryslots_appearance_command_unavailable",
                "Appearance must be enabled and your character ready in the world."));
            return;
        }

        switch (AppearanceCommandAccess.Check(player))
        {
            case AppearanceCommandPermission.Allowed:
                break;
            case AppearanceCommandPermission.Pending:
                args.Context.AddString(LocalizeUi("$inventoryslots_appearance_command_pending",
                    "Verifying server admin access. Run the command again in a moment."));
                return;
            default:
                args.Context.AddString(LocalizeUi("$inventoryslots_appearance_command_denied",
                    "Only the host or a server admin can manage appearance unlocks."));
                return;
        }

        if (!TrySetNativeAppearanceAdminGrants(player, learn, out int changed))
        {
            args.Context.AddString(LocalizeUi("$inventoryslots_appearance_command_catalog_unavailable",
                "The appearance catalog is not ready."));
            return;
        }

        string result = learn
            ? LocalizeUi("$inventoryslots_appearance_command_learn_all", "Added {count} appearance grants.")
            : LocalizeUi("$inventoryslots_appearance_command_unlearn_all", "Removed {count} appearance grants.");
        args.Context.AddString(result.Replace("{count}", changed.ToString()));
    }
}
