using System;
using System.Linq;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;

internal static class AllOriginalChecks
{
    private static bool Ready(ref bool __result) { __result = true; return false; }
    private static int _published;
    private static bool Publish() { _published++; return false; }

    internal static void Run(Type plugin, Player player, object view, ItemData cape, ItemData legs, ItemData blade)
    {
        var boundary = new Harmony("appearance-gallery.all-original-boundaries");
        var batch = AccessTools.Inner(plugin, "AllOriginalPreview");
        object Start() => AccessTools.Method(batch, "Start").Invoke(null, new[] { view })
            ?? throw new Exception("All Original did not stage an outfit");
        object? Draft(ItemData item) => AccessTools.Method(plugin, "FindNativeAppearancePreview").Invoke(null, new object[] { item });
        string? DraftKey(ItemData item)
        {
            object? draft = Draft(item);
            return draft == null ? null : (string)AccessTools.Field(draft.GetType(), "Key").GetValue(draft);
        }
        bool Apply(object active) => (bool)AccessTools.Method(batch, "Apply").Invoke(active, new object?[] { view, null });
        void Cancel(object active) => AccessTools.Method(batch, "Cancel").Invoke(active, new[] { view });
        const string prefix = "InventorySlots.Appearance.slots.v1.";
        var data = player.m_customData;
        void Expect(bool value, string reason) { if (!value) throw new Exception(reason); }
        try
        {
            // Exercise the real staging, snapshot and dictionary transaction. Ownership, synced
            // server readiness and publishing the committed outfit are game-engine boundaries here.
            boundary.Patch(AccessTools.Method(plugin, "CanChangeNativeAppearance"), prefix: new HarmonyMethod(typeof(AllOriginalChecks), nameof(Ready)));
            boundary.Patch(AccessTools.Method(plugin, "RefreshAfterNativeAppearanceCommit"), prefix: new HarmonyMethod(typeof(AllOriginalChecks), nameof(Publish)));
            _published = 0;
            data[prefix + "legs"] = "GalleryLegs\n$hidden";
            data[prefix + "onehand.sword"] = "Blade\nBladeLook";
            data[prefix + "cape"] = "DifferentCape\nOtherLook";
            data[prefix + "helmet"] = "StoredHelmet\nOtherLook";
            data[prefix + "onehand.axe"] = "StoredAxe\nOtherLook";
            var inventory = player.GetInventory().GetAllItems().Select(item => (item, item.m_stack)).ToArray();
            var previous = Draft(cape);
            Expect(previous != null, "The fixture should start with an unpaid cape preview");

            object stage = Start();
            Expect(DraftKey(cape) == "" && DraftKey(legs) == "" && DraftKey(blade) == "" && _published == 0,
                "All Original must stage all worn pieces including hidden and sheathed gear without publishing");
            Cancel(stage);
            Expect(ReferenceEquals(previous, Draft(cape)) && Draft(legs) == null && Draft(blade) == null && _published == 0,
                "Backing out of an interrupted All Original operation must restore its previous draft");

            stage = Start();
            AccessTools.Field(typeof(Humanoid), "m_legItem").SetValue(player, null);
            Expect(!Apply(stage) && data[prefix + "legs"] == "GalleryLegs\n$hidden" &&
                data.ContainsKey(prefix + "onehand.sword") && _published == 0, "Changing equipment must reject the whole reset");
            Cancel(stage);
            AccessTools.Field(typeof(Humanoid), "m_legItem").SetValue(player, legs);
            stage = Start();
            data[prefix + "onehand.sword"] = "Blade\nOtherBlade";
            Expect(!Apply(stage) && data.ContainsKey(prefix + "legs") && _published == 0,
                "Changing one registration must not clear another registration");
            Cancel(stage);

            stage = Start();
            Expect(Apply(stage) && _published == 1 && !Apply(stage) && _published == 1, "An entire reset publishes only once");
            Expect(!data.ContainsKey(prefix + "legs") && !data.ContainsKey(prefix + "onehand.sword") &&
                data[prefix + "cape"] == "DifferentCape\nOtherLook" && data.ContainsKey(prefix + "helmet") &&
                data.ContainsKey(prefix + "onehand.axe"), "Only registrations matching an equipped item may be removed");
            Expect(inventory.SequenceEqual(player.GetInventory().GetAllItems().Select(item => (item, item.m_stack))) &&
                Draft(cape) == null && Draft(legs) == null && Draft(blade) == null, "A committed reset must be free and end its previews");
            Expect(!(bool)AccessTools.Method(batch, "CanStart").Invoke(null, new[] { view }), "Disable resetting an already original outfit");
        }
        finally { boundary.UnpatchSelf(); }
        System.Console.WriteLine("PASS: whole-outfit original preview, draft restoration, atomic free reset, hidden/sheathed gear and off-target registration preservation.");
    }
}
