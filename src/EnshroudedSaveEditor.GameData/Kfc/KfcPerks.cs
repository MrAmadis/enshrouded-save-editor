using System.Globalization;
using EnshroudedSaveEditor.Core.Model;

namespace EnshroudedSaveEditor.GameData.Kfc;

/// <summary>Reads the perks items unlock with enhancements (docs/research/kfc-format.md, "Perks").</summary>
internal sealed class KfcPerks(KfcResources r, KfcText text)
{
    /// <summary>
    /// The plain damage perks have a placeholder name in the game data ("Heavy"): the UI names them by the damage type
    /// they add (its <c>perkAttributes</c> labels).
    /// </summary>
    static readonly (string Damage, string Label)[] DamageLabels =
    [
        ("physicalCutDamage", "damagePhysicalCut"), ("physicalPierceDamage", "damagePhysicalPierce"),
        ("physicalBluntDamage", "damagePhysicalBlunt"), ("poisonDamage", "damagePoison"),
        ("magicalFireDamage", "damageMagicalFire"), ("magicalIceDamage", "damageMagicalIce"),
        ("magicalFogDamage", "damageMagicalFog"), ("magicalLightningDamage", "damageMagicalLightning"),
    ];

    readonly KfcValue _labels = r.First("keen::FbUiBundle")["locatags"]["rpgTerms"]["perkAttributes"];
    readonly Dictionary<Guid, ItemPerk> _perks = [];

    /// <summary>The perks of a <c>keen::ItemInfo</c>, in order; empty places are left out.</summary>
    public IReadOnlyList<ItemPerk> Of(KfcValue item)
    {
        var list = new List<ItemPerk>();
        foreach (var reference in item["perkReferences"].Elements)
        {
            var guid = reference.Guid;
            if (guid == Guid.Empty) continue;
            if (!_perks.TryGetValue(guid, out var perk))
                _perks[guid] = perk = r.Find(guid, "keen::Perk") is { } p ? Read(p) : new ItemPerk("Unknown perk", "", "");
            list.Add(perk);
        }
        return list;
    }

    ItemPerk Read(KfcValue perk)
    {
        var name = text[perk["name"]];
        var description = text[perk["description"]];
        if (perk["damageModifier"]["isSet"].Int != 0)
        {
            var damage = perk["damageModifier"]["distribution"];
            foreach (var (field, label) in DamageLabels)
                if (damage[field].Float is var share and > 0)
                    return new ItemPerk(text[_labels[label]], Signed(share * 100) + "%", "Of the weapon's base damage");
        }
        if (name.Length == 0) name = perk["debugName"].String;
        if (perk["perkArmorSetup"]["isSet"].Int != 0)
            return new ItemPerk(name, "", $"Raises this item's {name.ToLowerInvariant()}");
        return new ItemPerk(name, perk["uiValues"].Elements is [var value, ..] ? Value(value) : "", description);
    }

    static string Value(KfcValue v)
    {
        double n = v["value"].Int;
        var number = v["isSigned"].Int != 0 ? Signed(n) : Number(n);
        return v["valueFormat"].EnumName switch
        {
            "Percentage" => number + "%",
            "Duration" => number + " s",
            "DurationMilliseconds" => number + " ms",
            "Numberless" => "",
            _ => number,
        };
    }

    static string Signed(double n) => (n > 0 ? "+" : "") + Number(n);

    static string Number(double n) => Math.Round(n, 1).ToString("0.#", CultureInfo.InvariantCulture).Replace('-', '−');
}
