using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using HarmonyLib;

internal static class CharacterHistoryChecks
{
    private static Dictionary<string, string>? _words;

    internal static string Translate(string token) =>
        _words != null && token.StartsWith("$", StringComparison.Ordinal) && _words.TryGetValue(token.Substring(1), out string word)
            ? word : token;

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("Character history: " + name);
    }

    private static Dictionary<string, string> ReadWords(Assembly mod, string language)
    {
        string resource = mod.GetManifestResourceNames().Single(s => s.EndsWith("translations." + language + ".yml", StringComparison.Ordinal));
        using var reader = new StreamReader(mod.GetManifestResourceStream(resource)!);
        var parse = AccessTools.DeclaredMethod(mod.GetType("LocalizationManager.Localizer", true), "ParseTranslations");
        return (Dictionary<string, string>)parse.Invoke(null, new object[] { reader.ReadToEnd(), resource });
    }

    internal static void WithLanguage(Assembly mod, string language, Action run)
    {
        var previous = _words;
        try { _words = ReadWords(mod, language); run(); }
        finally { _words = previous; }
    }

    internal static void Run(Type pageType, object page)
    {
        var profile = (PlayerProfile)FormatterServices.GetUninitializedObject(typeof(PlayerProfile));
        var buckets = Enumerable.Range(0, (int)DifficultyRequirement.Count).Select(_ => new PlayerProfile.PlayerStats()).ToArray();
        AccessTools.Field(typeof(PlayerProfile), "m_playerStats").SetValue(profile, buckets);
        var raw = buckets[(int)DifficultyRequirement.RawStats];
        buckets[(int)DifficultyRequirement.Any][PlayerStatType.EnemyKills] = 90000;
        buckets[(int)DifficultyRequirement.Any].m_knownWorlds["wrong difficulty"] = 87600f;
        raw[PlayerStatType.EnemyKills] = 123;
        raw[PlayerStatType.CraftFood] = 2;
        raw[PlayerStatType.CraftFoodBonus] = 1;
        raw[PlayerStatType.DeathByTree] = 1;
        raw[PlayerStatType.DeathByTreeTier2] = 1;
        raw[PlayerStatType.DistanceTraveled] = 12500f;
        raw[PlayerStatType.CraftsOrUpgrades] = 14;
        raw[PlayerStatType.Builds] = 3;
        raw.m_enemyStats[(int)KillModifiers.MixedAndTotal]["$enemy_boar"] = 11;
        raw.m_enemyStats[(int)KillModifiers.Melee]["$enemy_boar"] = 7;
        raw.m_itemPickupStats["$item_berry"] = 29;
        raw.m_itemCraftStats["$item_berry"] = 2;
        raw.m_pickableStats["$item_berry"] = 5;
        for (int i = 1; i <= 5; ++i) raw.m_itemPickupStats["Other item " + i] = i;
        for (int i = 1; i <= 35; ++i) raw.m_knownWorlds["World" + i.ToString("D2")] = i * 60;
        raw.m_knownWorlds["old"] = 0;
        raw.m_knownWorlds["invalid"] = float.NaN;
        raw.m_knownWorlds["<link=\"pretend\">world</link>"] = 1;

        Assembly mod = pageType.Assembly;
        Type dataType = mod.GetType("InventorySlots.CharacterHistoryData", true)!;
        var rank = AccessTools.DeclaredMethod(dataType, "Ranked");
        var append = AccessTools.DeclaredMethod(pageType, "AppendHistory");
        string Localize(string token, string fallback)
        {
            if (token == "$item_berry") return "Cloudberry";
            if (token == "$enemy_boar") return "Boar";
            string translated = Translate(token);
            return translated == token ? fallback : translated;
        }
        string Formatted(string key, params object[] args) => string.Format(_words!["inventoryslots_history_" + key], args);
        try
        {
            foreach (string language in new[] { "English", "Korean" })
            {
                _words = ReadWords(mod, language);
                object data = Activator.CreateInstance(dataType, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new object[] { profile, (Func<string, string, string>)Localize }, null);
                IReadOnlyList<(string Key, string Name, float Value)> Ranked(string list) =>
                    (IReadOnlyList<(string, string, float)>)rank.Invoke(data, new[] { Enum.Parse(rank.GetParameters()[0].ParameterType, list) });
                int displayedPage = -1;
                string Render(string sections = "", string? list = null, string query = "", int index = 0)
                {
                    var output = new StringBuilder();
                    var expanded = new HashSet<string>(sections.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                    displayedPage = (int)append.Invoke(page, new object?[] { output, data, expanded, list, query, index });
                    return output.ToString();
                }

                Check((float)AccessTools.DeclaredMethod(dataType, "Stat").Invoke(data, new object[] { PlayerStatType.EnemyKills }) == 123f,
                    "totals come from RawStats once");
                Check((double)AccessTools.PropertyGetter(dataType, "WorldSeconds").Invoke(data, null) == 37801d &&
                      Ranked("Worlds").Count == 36, "world duration in seconds, excluding invalid or zero times");
                Check(Ranked("Enemies").Single().Value == 11f, "melee subtotal is not added to total kills");
                Check(Ranked("Deaths").Single().Key == "DeathByTree" && Ranked("CraftCategories").Single().Key == "CraftFood",
                    "tree tiers and bonus crafts do not duplicate their parent categories");
                Check(Ranked("Pickups")[0].Value == 29 && Ranked("Harvests").Single().Value == 5 &&
                      Ranked("Crafted").Single().Value == 2, "pickup quantity, harvest actions and crafts remain separate");
                string closed = Render();
                foreach (string section in new[] { "journey", "combat", "craft", "life" })
                    Check(closed.Contains("history-section-" + section), "missing collapsed section " + section);
                Check(!closed.Contains("World35"), "ranked details are initially collapsed");
                Check(closed.Contains(Formatted("hours_minutes", 10, 30)) && closed.Contains(Formatted("kilometres", 12.5)),
                    "world seconds and travel metres convert into localized hours/minutes and kilometres");
                Check(closed.Contains(Formatted("legacy_craft_summary", 14, 3)),
                    "old characters keep their recorded combined crafting and upgrading count");
                string details = Render("combat,craft,life");
                Check(details.Contains("Cloudberry   " + Formatted("craft_count", 2)) &&
                      details.Contains("Cloudberry   " + Formatted("pickup_count", 29)) &&
                      details.Contains("Cloudberry   " + Formatted("harvest_count", 5)) &&
                      details.Contains("Boar   " + Formatted("kills_count", 11)),
                    "localized labels keep crafted and harvested action counts distinct from quantities");
                foreach (string search in new[] { "CLOUD", "ITEM_BERRY" })
                {
                    string match = Render("life", "pickups", search);
                    Check(match.Contains("Cloudberry   " + Formatted("pickup_count", 29)) && !match.Contains("Other item"),
                        "full list can search both the display name and its recorded key");
                }
                string top = Render("journey");
                Check(top.Contains("World35") && top.Contains("World31") && !top.Contains("World30") &&
                      top.IndexOf("World35", StringComparison.Ordinal) < top.IndexOf("World31", StringComparison.Ordinal) &&
                      top.Contains("history-list-worlds"), "top five worlds in descending duration and a full list link");
                string first = Render("journey", "worlds");
                string last = Render("journey", "worlds", "", 1);
                Check(first.Contains("World06") && !first.Contains("World05") && first.Contains("history-next") &&
                      last.Contains("World01") && last.Contains("history-prev") && !last.Contains("World06"),
                    "full list preserves ranks across thirty-row pages");
                Check(!last.Contains("<link=\"pretend\">"), "world name cannot create a fake link");
                string filtered = Render("journey", "worlds", "wOrLd12", 1);
                Check(displayedPage == 0 && filtered.Contains("World12") && !filtered.Contains("World11") && !filtered.Contains("history-next"),
                    "case-insensitive search filters before pagination");
                string noMatches = Translate("$inventoryslots_history_no_matches");
                Check(!noMatches.StartsWith("$", StringComparison.Ordinal) && Render("journey", "worlds", "not-a-world").Contains(noMatches),
                    "empty search result is localized in " + language);
            }
        }
        finally
        {
            _words = null;
        }
        System.Console.WriteLine("PASS: RawStats history, independent totals, top five, paging, search and escaped names in English and Korean.");
    }
}
