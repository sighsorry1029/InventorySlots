using System.Linq;
using BepInEx.Configuration;

namespace InventoryLocalization;

internal static class LocalizedConfigDescription
{
    internal static ConfigDescription Create(string section, string key, ConfigDescription source, bool synced)
    {
        string englishScope = synced ? "[Synced with Server]" : "[Not Synced with Server]";
        var labels = new ConfigurationManagerAttributes(section, key, source.Description, synced, englishScope);
        // Keep layout, custom drawers, acceptable values and ServerSync's own tags independent of language.
        var tags = new object[] { labels }.Concat(source.Tags).ToArray();
        return new ConfigDescription(source.Description + " " + englishScope, source.AcceptableValues, tags);
    }

    // Configuration Manager discovers this type by its simple name.
    private sealed class ConfigurationManagerAttributes
    {
        private readonly string _section, _key, _description, _scope;
        private readonly string _sectionToken, _nameToken, _descriptionToken, _scopeToken;

        internal ConfigurationManagerAttributes(string section, string key, string description, bool synced, string scope)
        {
            _section = section;
            _key = key;
            _description = description;
            _scope = scope;
            string id = TokenId(key);
            _sectionToken = "section_" + TokenId(section);
            _nameToken = "name_" + id;
            _descriptionToken = "desc_" + id;
            _scopeToken = synced ? "synced" : "client";
        }

        public string Category => ConfigText.Get(_sectionToken, _section);
        public string DispName => ConfigText.Get(_nameToken, _key);
        public string Description => ConfigText.Get(_descriptionToken, _description) + " " + ConfigText.Get(_scopeToken, _scope);

        private static string TokenId(string name) => new string(name.ToLowerInvariant()
            .Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9').ToArray());
    }
}
