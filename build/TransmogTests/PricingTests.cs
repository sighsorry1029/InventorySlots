using InventorySlots;

internal static class PricingTests
{
    public static void Run()
    {
        void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
        }
        void Reject(Action parse, string label)
        {
            try { parse(); }
            catch { return; }
            throw new Exception(label);
        }

        int[] tiers = NativeTransmogPricing.ParseTierPrices("10, 20,0,90");
        var overrides = NativeTransmogPricing.ParseOverrides("HelmetBronze: true, false, auto, coins=7\nCapeDeerHide: false, true, cape, free, coins=0\n");
        int Price(string key, int tier) => NativeTransmogPricing.GetPrice(key, tier, overrides, tiers, 15);
        Check(Price("HelmetBronze", 0) == 7 && Price("HelmetBronze", int.MinValue) == 7, "Override wins over all tiers");
        Check(Price("CapeDeerHide", 0) == 0, "Free appearance override");
        Check(Price("Other", 0) == 10 && Price("Other", 2) == 0, "Zero-based ResourceMap tiers and free tier");
        Check(Price("Other", int.MinValue) == 15 && Price("Other", tiers.Length) == 15, "Unknown or unpriced tier uses fallback");
        Check(overrides["HelmetBronze"].Family == null && overrides["HelmetBronze"].Materials == null &&
              overrides["CapeDeerHide"].Family == "cape" && overrides["CapeDeerHide"].Materials?.Count == 0, "Inferred and free prices are distinct");
        Check(overrides["HelmetBronze"].LookEnabled && !overrides["HelmetBronze"].RequireDiscovery &&
              !overrides["CapeDeerHide"].LookEnabled && overrides["CapeDeerHide"].RequireDiscovery, "The first flag controls providing a look and the second controls discovery");
        var dual = NativeTransmogPricing.ParseOverrides("DualAxeDemonic_TW: true, true, dualaxe, Iron:3, SurtlingCore:2, Bloodbag:2")["DualAxeDemonic_TW"];
        Check(dual.LookEnabled && dual.RequireDiscovery && dual.Family == "dualaxe" && dual.Materials is { Count: 3 } && dual.Materials["Iron"] == 3, "Bracketless appearance rule");
        foreach (string excluded in new[] { "FW_Dagger", "SP_Axe", "ShieldKnight", "ShieldIronSquare", "CapeTest", "PickaxeStone",
                    "SledgeCheat", "SwordCheat", "IceShoes", "IceSkates" })
            Check(!NativeTransmogPricing.DefaultLookEnabled(excluded), "Default exclusion: " + excluded);
        foreach (string equipment in new[] { "ShieldWood", "HelmetOdin", "CapeOdin", "fw_Dagger", "sp_Axe", "SwordCheat2", "Mod_SP_Axe" })
            Check(NativeTransmogPricing.DefaultLookEnabled(equipment), "Available by default: " + equipment);
        foreach (string id in new[] { "SwordIronFire", "TankardOdin", "HelmetOdin", "CapeOdin" })
            Check(NativeTransmogPricing.DefaultLookEnabled(id) && !NativeTransmogPricing.DefaultRequiresDiscovery(id, true),
                "Enabled without discovery by default: " + id);
        foreach (string id in new[] { "SwordIron", "HelmetOdin2", "capeodin" })
            Check(NativeTransmogPricing.DefaultRequiresDiscovery(id, true) && !NativeTransmogPricing.DefaultRequiresDiscovery(id, false),
                "Other prefab IDs follow global discovery: " + id);
        string exotic = "Item #'quoted' \"Name\"";
        var costs = new Dictionary<string, int> { ["Wood,Core"] = 5, ["Coins"] = 2, ["Quartz:2%"] = 1 };
        string generated = NativeTransmogPricing.FormatRow(exotic, false, false, "auto", costs, 9) + "  # recipe; coins=9";
        Check(generated.Contains("Quartz%3A2%25:1, Wood%2CCore:5, Coins:2, coins=9"),
            "Reference materials are sorted by prefab ID with the Coins ingredient last and the coin price kept separate");
        var copy = NativeTransmogPricing.ParseOverrides(generated)[exotic];
        Check(!copy.LookEnabled && !copy.RequireDiscovery && copy.Coins == 9 && copy.Family == null &&
              copy.Materials != null && costs.All(e => copy.Materials[e.Key] == e.Value),
            "Generated rows round trip both flags and exact IDs and distinguish coin price from a Coins ingredient");
        foreach (string text in new[] { "", "  ", "# Optional\n# HelmetBronze: true, false, auto, coins=25\n", "{}" })
            Check(NativeTransmogPricing.ParseOverrides(text).Count == 0, "Empty/default YAML has no overrides");
        foreach (string text in new[] { "name: -1", "name: too much", "name: 2147483648", "name: [1,2]", "- name",
                "name: true, true, helmet\nname: true, false, helmet", "name: true, true, auto\n---\nother: true, true, auto",
                "name: auto, Iron:1", "name: true, true", "name: true, true,", "name: true, auto, Iron:1",
                "name: 1, true, auto", "name: true, FALSE, auto", "name: yes, true, auto", "name: true, maybe, auto",
                "name: true, false, unknownFamily", "name: true, true, auto, free, Iron:1",
                "name: true, true, auto, Iron:1, free", "name: true, true, auto, Wood:0", "name: true, true, helmet, coins=2, coins=3",
                "name: true, true, auto, Wood:3, Wood:5", "name: true, true, dualaxe, Wood:2147483648", "name: [true, true, dualaxe, {Wood: 1}]" })
            Reject(() => NativeTransmogPricing.ParseOverrides(text), "Rejected malformed override: " + text);
        foreach (string text in new[] { "", "1,", "-1,1", "100,2147483648", "1.5" })
            Reject(() => NativeTransmogPricing.ParseTierPrices(text), "Rejected malformed tier setting: " + text);
        Console.WriteLine("Native transmog pricing checks passed.");
        InventorySlotsPlugin.TestNativeAppearanceReference();
    }
}
