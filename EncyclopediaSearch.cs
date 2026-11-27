using System;

namespace InventorySlots;

internal static class EncyclopediaSearch
{
    internal static string[] Words(string query) => query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
}
