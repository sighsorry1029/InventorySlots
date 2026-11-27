using System;
using System.Collections.Generic;
using System.Text;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class CharacterStatsPage
    {
        private const int HistoryPreviewSize = 5;
        private const int HistoryPageSize = 30;

        private static string HistoryListSection(string listId) => listId switch
        {
            "worlds" => "journey",
            "enemies" or "deaths" => "combat",
            "crafted" or "crafttypes" => "craft",
            "pickups" or "harvests" => "life",
            _ => ""
        };

        private static string HistoryLabel(string key) => Localize("$inventoryslots_history_" + key);
        private static string HistoryFormat(string key, params object[] values) => string.Format(HistoryLabel(key), values);

        private static string HistoryTime(double seconds)
        {
            double minutes = Math.Floor(seconds / 60d);
            if (minutes >= 60d) return HistoryFormat("hours_minutes", Math.Floor(minutes / 60d), minutes % 60d);
            if (minutes == 0d && seconds > 0d) return HistoryLabel("less_than_minute");
            return HistoryFormat("minutes", minutes);
        }

        private static string HistoryDistance(float metres) =>
            metres >= 1000f ? HistoryFormat("kilometres", metres / 1000d) : HistoryFormat("metres", metres);

        // Recorded names may come from worlds or modded prefabs. Keep each entry on one line
        // and prevent a name from opening or closing a TMP tag, including <noparse>.
        private static string HistoryDisplayName(string name)
        {
            StringBuilder? safe = null;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                string? replacement = c switch
                {
                    '<' => "‹",
                    '>' => "›",
                    '\\' => "\\\u200B", // TMP also interprets literal backslash escape sequences.
                    '\u2028' or '\u2029' => " ",
                    _ when char.IsControl(c) => " ",
                    _ => null
                };
                if (replacement == null) safe?.Append(c);
                else
                {
                    if (safe == null) safe = new StringBuilder(name.Length).Append(name, 0, i);
                    safe.Append(replacement);
                }
            }
            return safe?.ToString() ?? name;
        }

        private int AppendHistory(StringBuilder output, CharacterHistoryData data, HashSet<string> expandedSections,
            string? fullList, string query, int page)
        {
            output.Append("\n\n<link=\"history-heading\"><color=#FFCE75><b>")
                .Append(HistoryLabel("heading")).Append("</b></color></link>   <size=85%><color=#D0C8B8>")
                .Append(HistoryLabel("all_worlds")).AppendLine("</color></size>");

            bool SectionOpen(string id, string summary)
            {
                bool open = expandedSections.Contains(id);
                output.Append("<link=\"history-section-").Append(id).Append("\"><color=#FFCE75>")
                    .Append(open ? "− " : "+ ").Append(HistoryLabel(id))
                    .Append("</color>   ").Append(summary).AppendLine("</link>");
                return open;
            }

            void Detail(string text) => output.Append("    ").AppendLine(text);
            int displayedPage = 0;
            void List(string id, HistoryList list, string unit)
            {
                bool full = fullList == id;
                int actualPage = AppendHistoryList(output, data, id, list, unit, full, query, page);
                if (full) displayedPage = actualPage;
            }

            if (SectionOpen("journey", HistoryFormat("journey_summary", HistoryTime(data.WorldSeconds),
                    HistoryDistance(data.Stat(PlayerStatType.DistanceTraveled)))))
            {
                Detail(HistoryFormat("travel_details", HistoryDistance(data.Stat(PlayerStatType.DistanceWalk)),
                    HistoryDistance(data.Stat(PlayerStatType.DistanceRun)), HistoryDistance(data.Stat(PlayerStatType.DistanceSail))));
                Detail(HistoryFormat("portals_used", data.Stat(PlayerStatType.PortalsUsed)));
                List("worlds", HistoryList.Worlds, "");
            }

            if (SectionOpen("combat", HistoryFormat("combat_summary", data.Stat(PlayerStatType.EnemyKills),
                    data.Stat(PlayerStatType.BossKills), data.Stat(PlayerStatType.Deaths))))
            {
                Detail(HistoryFormat("survival_days", data.Stat(PlayerStatType.ConsecutiveDaysSurvivedMax)));
                List("enemies", HistoryList.Enemies, "kills_count");
                List("deaths", HistoryList.Deaths, "deaths_count");
            }

            float crafts = data.Stat(PlayerStatType.Crafts);
            float upgrades = data.Stat(PlayerStatType.Upgrades);
            float builds = data.Stat(PlayerStatType.Builds);
            float combined = data.Stat(PlayerStatType.CraftsOrUpgrades);
            string craftSummary = crafts == 0f && upgrades == 0f && combined > 0f
                ? HistoryFormat("legacy_craft_summary", combined, builds)
                : HistoryFormat("craft_summary", crafts, upgrades, builds);
            if (SectionOpen("craft", craftSummary))
            {
                List("crafted", HistoryList.Crafted, "craft_count");
                List("crafttypes", HistoryList.CraftCategories, "craft_count");
            }

            if (SectionOpen("life", HistoryFormat("life_summary", data.Stat(PlayerStatType.Tree),
                    data.Stat(PlayerStatType.Mines), data.Stat(PlayerStatType.FishCaught))))
            {
                Detail(HistoryFormat("animals_tamed", data.Stat(PlayerStatType.CreatureTamed)));
                List("pickups", HistoryList.Pickups, "pickup_count");
                List("harvests", HistoryList.Harvests, "harvest_count");
            }
            return displayedPage;
        }

        private static int AppendHistoryList(StringBuilder output, CharacterHistoryData data, string id,
            HistoryList list, string unit, bool full, string query, int page)
        {
            var entries = data.Ranked(list);
            output.Append("    ");
            bool hasToggle = full || entries.Count > HistoryPreviewSize;
            if (hasToggle) output.Append("<link=\"history-list-").Append(id).Append("\">");
            output.Append("<b>").Append(HistoryLabel(id)).Append("</b>");
            if (hasToggle)
            {
                string toggle = full ? HistoryLabel("show_top") : HistoryFormat("show_all", entries.Count);
                output.Append("   <color=#FFCE75>").Append(toggle).Append("</color></link>");
            }
            output.AppendLine();

            string term = full ? query.Trim() : "";
            bool Matches(string key, string name) => term.Length == 0 ||
                name.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                key.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;

            int count = entries.Count;
            if (term.Length != 0)
            {
                count = 0;
                foreach (var entry in entries)
                    if (Matches(entry.Key, entry.Name)) count++;
            }
            if (count == 0)
            {
                output.Append("        ").AppendLine(HistoryLabel(term.Length == 0 ? "no_entries" : "no_matches"));
                return 0;
            }

            int pages = (count - 1) / HistoryPageSize + 1;
            page = full ? Math.Min(Math.Max(0, page), pages - 1) : 0;
            int skip = page * HistoryPageSize;
            int remaining = full ? HistoryPageSize : HistoryPreviewSize;
            foreach (var entry in entries)
            {
                if (!Matches(entry.Key, entry.Name)) continue;
                if (skip > 0) { skip--; continue; }
                string value = list == HistoryList.Worlds ? HistoryTime(entry.Value) : HistoryFormat(unit, entry.Value);
                output.Append("        ").Append(HistoryDisplayName(entry.Name)).Append("   ").AppendLine(value);
                if (--remaining == 0) break;
            }
            if (full && pages > 1)
            {
                output.Append("    ");
                if (page > 0) output.Append("<link=\"history-prev\"><color=#FFCE75>‹ ").Append(HistoryLabel("previous")).Append("</color></link>   ");
                output.Append(HistoryFormat("page", page + 1, pages));
                if (page + 1 < pages) output.Append("   <link=\"history-next\"><color=#FFCE75>").Append(HistoryLabel("next")).Append(" ›</color></link>");
                output.AppendLine();
            }
            return page;
        }
    }
}
