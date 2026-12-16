using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed class BetterArcheryQuiverApi
    {
        private readonly FieldInfo _quiverEnabledField;
        private readonly FieldInfo _quiverRowIndexField;
        private ConfigEntry<bool>? _quiverEnabledConfig;
        internal bool Enabled => (_quiverEnabledConfig ??= _quiverEnabledField.GetValue(null) as ConfigEntry<bool>)?.Value == true;
        internal int Row
        {
            get => (int)_quiverRowIndexField.GetValue(null)!;
            set => _quiverRowIndexField.SetValue(null, value);
        }

        internal Type PluginType => _quiverRowIndexField.DeclaringType!;
        internal FieldInfo RowField => _quiverRowIndexField;

        private BetterArcheryQuiverApi(FieldInfo quiverEnabledField, FieldInfo quiverRowIndexField)
        {
            _quiverEnabledField = quiverEnabledField;
            _quiverRowIndexField = quiverRowIndexField;
        }

        public static bool TryCreate(Assembly assembly, out BetterArcheryQuiverApi? api, out string detail)
        {
            api = null;
            Type? type = assembly.GetTypes().FirstOrDefault(candidate => candidate.IsClass && candidate.Name == "BetterArchery");
            if (type == null)
            {
                detail = "BetterArchery type was not found";
                return false;
            }

            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Static);
            FieldInfo? quiverEnabledField = fields.FirstOrDefault(field => string.Equals(field.Name, "ConfigQuiverEnabled", StringComparison.OrdinalIgnoreCase));
            FieldInfo? quiverRowIndexField = fields.FirstOrDefault(field => string.Equals(field.Name, "QuiverRowIndex", StringComparison.OrdinalIgnoreCase));
            if (quiverEnabledField?.FieldType != typeof(ConfigEntry<bool>) || quiverRowIndexField?.FieldType != typeof(int) ||
                quiverRowIndexField.IsInitOnly || quiverRowIndexField.IsLiteral)
            {
                detail = "quiver config fields were not found";
                return false;
            }

            api = new BetterArcheryQuiverApi(quiverEnabledField, quiverRowIndexField);
            detail = "";
            return true;
        }

        public bool IsQuiverCell(Vector2i pos, bool includeRestockableSlots)
        {
            if (!Enabled) return false;
            // Legacy layouts can change at SetLocalPlayer or on a pocket purchase.
            int row = Row;
            return row > 0 && (pos.y == row - 1 || pos.y == row && (includeRestockableSlots || pos.x > 2));
        }
    }
}
