using System;
using System.Collections.Generic;
using HarmonyLib;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string AppearanceCommandName = "inventoryslots_appearance";
    private const string AppearanceCommandUsage = AppearanceCommandName + " <learn|unlearn> <prefab|all>";
    private static Terminal.ConsoleCommand? _appearanceCommand;

    private static void RegisterAppearanceCommand()
    {
        _appearanceCommand = new Terminal.ConsoleCommand(AppearanceCommandName,
            AppearanceCommandUsage + " — Manage admin-granted appearances for your character.",
            RunAppearanceCommand, optionsFetcher: () => new List<string> { "learn", "unlearn" });
    }

    private static void UnregisterAppearanceCommand()
    {
        if (_appearanceCommand == null) return;
        if (AccessTools.Field(typeof(Terminal), "commands")?.GetValue(null) is Dictionary<string, Terminal.ConsoleCommand> commands &&
            commands.TryGetValue(AppearanceCommandName, out var current) && ReferenceEquals(current, _appearanceCommand))
        {
            commands.Remove(AppearanceCommandName);
        }
        _appearanceCommand = null;
    }

    internal static void RunAppearanceCommand(Terminal.ConsoleEventArgs args)
    {
        string arguments = args.ArgsAll.Trim();
        int split = arguments.IndexOfAny(new[] { ' ', '\t' });
        string verb = split < 0 ? arguments : arguments.Substring(0, split);
        string target = split < 0 ? "" : arguments.Substring(split + 1).Trim();
        bool learn = string.Equals(verb, "learn", StringComparison.OrdinalIgnoreCase);
        if (target.Length == 0 || (!learn && !string.Equals(verb, "unlearn", StringComparison.OrdinalIgnoreCase)))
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

        if (!TrySetNativeAppearanceAdminGrants(player, target, learn, out int changed))
        {
            args.Context.AddString(LocalizeUi("$inventoryslots_appearance_command_unknown",
                "Unknown or unsupported appearance prefab: {target}").Replace("{target}", target));
            return;
        }

        string result = learn
            ? LocalizeUi("$inventoryslots_appearance_command_learn", "Admin appearance grants added for {target}: {count}.")
            : LocalizeUi("$inventoryslots_appearance_command_unlearn", "Admin appearance grants removed for {target}: {count}.");
        args.Context.AddString(result.Replace("{count}", changed.ToString()).Replace("{target}", target));
    }
}
