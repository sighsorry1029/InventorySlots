using System;
using System.ComponentModel;

namespace InventoryLocalization;

// Configuration Manager uses each enum member's description as its dropdown label.
[AttributeUsage(AttributeTargets.Field)]
internal sealed class ConfigChoiceAttribute : DescriptionAttribute
{
    private readonly string _key;

    public ConfigChoiceAttribute(string key, string englishLabel) : base(englishLabel)
    {
        _key = key;
    }

    public override string Description => ConfigText.Get(_key, base.Description);
}
