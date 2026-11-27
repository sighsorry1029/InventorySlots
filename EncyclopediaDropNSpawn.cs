using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using CharacterRow = System.ValueTuple<CharacterDrop.Drop, bool, bool, int?>;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal readonly struct EncyclopediaDropRule
    {
        internal readonly string? Condition, TooltipKey;

        internal EncyclopediaDropRule(string? condition, bool? hasUnconditionalRule, bool mergesDrops)
        {
            Condition = FormatTooltipCondition(condition);
            if (!string.IsNullOrEmpty(condition))
                TooltipKey = hasUnconditionalRule == true && mergesDrops ? "drop_condition_common" : "drop_condition";
            else if (hasUnconditionalRule == true)
                TooltipKey = mergesDrops ? "drop_common" : "drop_custom_base";
            else if (condition != null)
                TooltipKey = hasUnconditionalRule == false ? "drop_original_fallback" : "drop_default";
            else
                TooltipKey = null;
        }

        private static string? FormatTooltipCondition(string? yaml)
        {
            if (yaml == null || (yaml.IndexOf('\n') < 0 && yaml.IndexOf('[') < 0)) return yaml;

            var document = new YamlStream();
            using var reader = new StringReader(yaml);
            try { document.Load(reader); }
            catch (YamlException) { return yaml; }
            if (document.Documents.Count != 1 || document.Documents[0].RootNode is not YamlMappingNode conditions) return yaml;

            // Keep quoted values intact, including names that contain commas.
            static bool IsInlineScalar(YamlNode node) => node is YamlScalarNode && node.Start.Line == node.End.Line;
            string Text(YamlNode node) => yaml.Substring((int)node.Start.Index, (int)(node.End.Index - node.Start.Index));

            var lines = new List<string>(conditions.Children.Count);
            foreach (var pair in conditions.Children)
            {
                if (!IsInlineScalar(pair.Key)) return yaml;
                string value;
                if (IsInlineScalar(pair.Value)) value = Text(pair.Value);
                else if (pair.Value is YamlSequenceNode sequence && sequence.Children.All(IsInlineScalar))
                    value = sequence.Children.Count == 0 ? "[]" : string.Join(", ", sequence.Children.Select(Text));
                else return yaml;
                lines.Add(Text(pair.Key) + ": " + value);
            }
            return string.Join("\n", lines);
        }
    }

    private sealed class ObjectDropTables : Dictionary<string, List<(EncyclopediaDropRule Rule, bool? PlayerBuilt, DropTable Table)>> { }
    private sealed class CharacterDropVariants : List<(EncyclopediaDropRule Rule, List<CharacterRow> Rows)> { }

    private static partial class BrowserDrops
    {
        internal static readonly Provider<Action<string, string, string?, bool?, bool?, DropTable>> Objects = new("ObjectDropCatalog", api =>
        {
            var legacy = BindLegacy<Action<string, string, string?, bool?, DropTable>>(api);
            return visit => legacy((prefab, component, condition, placed, table) => visit(prefab, component, condition, placed, null, table));
        });
        internal static readonly Provider<Action<string, string?, bool?, List<CharacterRow>>> Characters = new("CharacterDropCatalog", api =>
        {
            var legacy = BindLegacy<Action<string, string?, List<CharacterRow>>>(api);
            return visit => legacy((prefab, condition, rows) => visit(prefab, condition, null, rows));
        });

        private static Action<T> BindLegacy<T>(Type api) where T : Delegate =>
            (Action<T>)Delegate.CreateDelegate(typeof(Action<T>), api, "VisitDrops");

        internal static Dictionary<string, ObjectDropTables> ReadObjects(object? revision)
        {
            var result = new Dictionary<string, ObjectDropTables>(StringComparer.Ordinal);
            if (!Objects.Visit(revision, (prefab, component, condition, playerBuilt, hasUnconditionalRule, table) =>
            {
                if (!result.TryGetValue(prefab, out var blocks)) result.Add(prefab, blocks = new());
                if (!blocks.TryGetValue(component, out var variants)) blocks.Add(component, variants = new());
                bool mergesDrops = component is not ("pickable.drop" or "pickableItem" or "destructible");
                variants.Add((new EncyclopediaDropRule(condition, hasUnconditionalRule, mergesDrops), playerBuilt, table));
            })) result.Clear();
            return result;
        }

        internal static Dictionary<string, CharacterDropVariants> ReadCharacters(object? revision)
        {
            var result = new Dictionary<string, CharacterDropVariants>(StringComparer.Ordinal);
            if (!Characters.Visit(revision, (prefab, condition, hasUnconditionalRule, rows) =>
            {
                if (!result.TryGetValue(prefab, out var variants)) result.Add(prefab, variants = new());
                variants.Add((new EncyclopediaDropRule(condition, hasUnconditionalRule, true), rows));
            })) result.Clear();
            return result;
        }

        internal sealed class Provider<T> where T : Delegate
        {
            private readonly string _plugin;
            private readonly string _type;
            private readonly Func<Type, Action<T>> _bind;
            private Func<object?>? _revision;
            private Action<T>? _visit;
            private bool _checked;

            internal Provider(string type, Func<Type, Action<T>> bindLegacy)
                : this("sighsorry.DropNSpawn", "DropNSpawn." + type, api =>
                {
                    var detailed = api.GetMethod("VisitDropsWithRuleInfo", new[] { typeof(T) });
                    return detailed == null ? bindLegacy(api) : (Action<T>)Delegate.CreateDelegate(typeof(Action<T>), detailed);
                }) { }

            internal Provider(string plugin, string type, Func<Type, Action<T>> bind)
            {
                _plugin = plugin;
                _type = type;
                _bind = bind;
            }

            internal object? Revision()
            {
                try
                {
                    if (!_checked && Chainloader.PluginInfos.TryGetValue(_plugin, out var plugin) && plugin.Instance != null)
                    {
                        _checked = true;
                        var api = plugin.Instance.GetType().Assembly.GetType(_type);
                        if (api != null)
                        {
                            _visit = _bind(api);
                            _revision = (Func<object?>)Delegate.CreateDelegate(typeof(Func<object>), api, "GetRevision");
                        }
                    }
                    return _revision?.Invoke();
                }
                catch (Exception ex) { Disable(ex); return null; }
            }

            internal bool Visit(object? revision, T visit)
            {
                if (revision == null || _visit == null) return false;
                try { _visit(visit); return true; }
                catch (Exception ex) { Disable(ex); return false; }
            }

            private void Disable(Exception ex)
            {
                _revision = null;
                _visit = null;
                Log.LogWarning($"{_type} integration unavailable: {ex.GetBaseException().Message}");
            }
        }
    }
}
