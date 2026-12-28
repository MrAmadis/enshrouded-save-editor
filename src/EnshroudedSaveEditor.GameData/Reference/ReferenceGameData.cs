using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using EnshroudedSaveEditor.Core.Model;

namespace EnshroudedSaveEditor.GameData;

/// <summary>
/// Game data from the embedded reference files (see THIRD_PARTY.md): itemdb2.json, the items read from an install by the
/// Lab's <c>refresh-items</c> (<see cref="WriteItems"/>), and Kimikozi's progress.json, the skill tree and rewards.
/// </summary>
public sealed class ReferenceGameData : IGameData
{
    static readonly Lazy<ReferenceGameData> Instance = new(Build);

    public IItemCatalog Items { get; }
    public SkillGraph Tree { get; }
    public IReadOnlyDictionary<uint, SkillReward> Rewards { get; }
    public int LevelCap => 50;
    public IReadOnlyList<uint>? XpPerLevel => null;
    public string Source { get; }

    ReferenceGameData(IItemCatalog items, string itemsBuild, SkillGraph tree, IReadOnlyDictionary<uint, SkillReward> rewards)
    {
        Items = items; Tree = tree; Rewards = rewards;
        Source = $"Reference data (items of {itemsBuild}, skills of 2026-10-15)";
    }

    /// <summary>Returns the shared, immutable instance, parsed on first use.</summary>
    public static ReferenceGameData Load() => Instance.Value;

    static ReferenceGameData Build()
    {
        using var items = Open("Reference.itemdb2.json");
        using var progress = Open("Reference.progress.json");
        var (tree, rewards) = ParseProgress(progress.RootElement);
        return new ReferenceGameData(ParseItems(items.RootElement), items.RootElement.GetProperty("build").GetString()!, tree, rewards);
    }

    static JsonDocument Open(string resource)
    {
        using var s = typeof(ReferenceGameData).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded resource {resource} is missing.");
        return JsonDocument.Parse(s);
    }

    static string[] Strings(JsonElement e) => e.EnumerateArray().Select(x => x.GetString() ?? "").ToArray();

    /// <summary>
    /// Writes <paramref name="items"/> as itemdb2.json: Kimikozi's format, sorted by id with one item per line, plus the
    /// date of the game build they are from and a list of perks, which column 8 of an item points into (Kimikozi's is 0 or 1).
    /// Columns 10 and 13 (unused here) are left at 0.
    /// </summary>
    public static void WriteItems(IItemCatalog items, DateOnly build, Stream output)
    {
        var cats = Enum.GetNames<ItemCategory>();
        var slots = Enum.GetValues<EquipSlot>().Select(s => s == EquipSlot.None ? "" : s.ToString().ToLowerInvariant()).ToArray();
        var wcts = items.All.Select(i => i.WeaponType ?? "").Append("").Distinct().Order(StringComparer.Ordinal).ToArray();
        var perks = items.All.OrderBy(i => i.Id).SelectMany(i => i.Perks).Distinct().Select((p, n) => (p, n)).ToDictionary(x => x.p, x => x.n);
        var json = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        string Json(object value) => JsonSerializer.Serialize(value, json);

        using var w = new StreamWriter(output, leaveOpen: true) { NewLine = "\n" };
        w.WriteLine($"{{\"build\":{Json(build.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))},");
        w.WriteLine($"\"cats\":{Json(cats)},");
        w.WriteLine($"\"rars\":{Json(Enum.GetNames<Rarity>())},");
        w.WriteLine($"\"slots\":{Json(slots)},");
        w.WriteLine($"\"wcts\":{Json(wcts)},");
        w.WriteLine("\"perks\":[");
        w.Write(string.Join(",\n", perks.OrderBy(p => p.Value).Select(p => Json(new[] { p.Key.Name, p.Key.Value, p.Key.Description }))));
        w.WriteLine("],");
        w.WriteLine("\"items\":{");
        w.Write(string.Join(",\n", items.All.OrderBy(i => i.Id).Select(i => $"\"{i.Id:x8}\":" + Json(new object[]
        {
            i.Name, (int)i.Category, (int)i.BaseRarity - 1, i.MaxStack, i.MinLevel, i.MaxLevel, (int)i.Slot, i.InternalName,
            i.Perks.Select(p => perks[p]).ToArray(), i.NoRarity ? 1 : 0, 0, Array.IndexOf(wcts, i.WeaponType ?? ""), i.Description, 0,
        }))));
        w.WriteLine("}}");
    }

    internal static ItemCatalog ParseItems(JsonElement root)
    {
        var cats = Strings(root.GetProperty("cats"));
        var slots = Strings(root.GetProperty("slots"));
        var wcts = Strings(root.GetProperty("wcts"));
        var perks = root.GetProperty("perks").EnumerateArray().Select(Strings).Select(p => new ItemPerk(p[0], p[1], p[2])).ToArray();
        var list = new List<ItemInfo>();
        foreach (var p in root.GetProperty("items").EnumerateObject())
        {
            var r = p.Value;
            var wt = wcts[r[11].GetInt32()];
            list.Add(new ItemInfo(
                uint.Parse(p.Name, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                r[0].GetString() ?? "",
                Enum.Parse<ItemCategory>(cats[r[1].GetInt32()]),
                (Rarity)(r[2].GetInt32() + 1),
                r[3].GetInt32(), r[4].GetInt32(), r[5].GetInt32(),
                Slot(slots[r[6].GetInt32()]),
                wt.Length == 0 ? null : wt,
                r[7].GetString() ?? "",
                r[12].GetString() ?? "",
                r[8].EnumerateArray().Select(n => perks[n.GetInt32()]).ToArray(),
                r[9].GetInt32() != 0));
        }
        return new ItemCatalog(list);
    }

    static EquipSlot Slot(string s) => s.Length == 0 ? EquipSlot.None : Enum.Parse<EquipSlot>(s, ignoreCase: true);

    static SkillClass Class(string? c) => c switch
    {
        "M" => SkillClass.Mage, "R" => SkillClass.Ranger, "W" => SkillClass.Warrior, _ => SkillClass.None,
    };

    static (SkillGraph, IReadOnlyDictionary<uint, SkillReward>) ParseProgress(JsonElement root)
    {
        var nodes = root.GetProperty("nodes").EnumerateArray().Select(n =>
        {
            var max = n.GetProperty("max").GetInt32();
            return new SkillNode(
                n.GetProperty("id").GetUInt32(),
                n.GetProperty("n").GetString() ?? "",
                n.GetProperty("d").GetString() ?? "",
                n.GetProperty("t").GetString() switch
                {
                    "R" => SkillNodeType.Spark, "T" => SkillNodeType.Attribute, "A" => SkillNodeType.Ability,
                    "P" => SkillNodeType.Passive,
                    var t => throw new InvalidOperationException($"Unknown skill node type '{t}'."),
                },
                Class(n.GetProperty("c").GetString()),
                n.GetProperty("cost").GetInt32(),
                max == 0 ? 1 : max,
                n.GetProperty("x").GetDouble(), n.GetProperty("y").GetDouble(),
                n.GetProperty("lv").EnumerateArray().Select(v => v.ToString()).ToArray());
        }).ToList();
        var links = root.GetProperty("links").EnumerateArray()
            .Select(l => (nodes[l[0].GetInt32()].Id, nodes[l[1].GetInt32()].Id)).ToList();
        var labels = root.GetProperty("labels").EnumerateArray().Select(l => new ArchetypeLabel(
            l.GetProperty("n").GetString() ?? "", Class(l.GetProperty("cls").GetString()),
            l.GetProperty("x").GetDouble(), l.GetProperty("y").GetDouble())).ToList();
        var rewards = root.GetProperty("rewards").EnumerateArray().Select(r => new SkillReward(
            r.GetProperty("id").GetUInt32(), r.GetProperty("a").GetInt32(),
            r.GetProperty("g").GetString() ?? "", r.GetProperty("n").GetString() ?? ""))
            .ToDictionary(r => r.Id);
        return (new SkillGraph(nodes, links, labels), rewards);
    }
}
