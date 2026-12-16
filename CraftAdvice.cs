using System;
using System.Collections.Generic;
using System.Linq;

namespace AtlasGuide;

public class GoodMod { public string name, side; public string[] stats; public int min, top; }
public class Essence { public string name, stat, gives; }
public class CraftData
{
    public string transmute, augment, regal, exalt;
    public string[] blankSlots, essenceSlots;
    public int blankMinLevel;
    public List<Essence> essences;
    public Dictionary<string, List<GoodMod>> goods;
}

public record ModFact(bool IsPrefix, Dictionary<string, int> Stats);
public enum ItemKind { Normal, Magic, Rare, Unique }
public record ItemFacts(string Slot, ItemKind Kind, bool Identified, bool Locked, int Level, List<ModFact> Mods, HashSet<string> ImplicitStats);

public enum Verdict { Stop, Craft, Sell, Check }
public record Advice(Verdict Verdict, string Title, List<string> Lines);

/// <summary>Decides the cheapest sensible next step for an item. Knows nothing about the game, so it can be tested on its own.</summary>
public static class CraftAdvice
{
    // price: orb or item name to its cost in Exalted Orbs, or null when unknown
    public static Advice For(ItemFacts item, CraftData data, Func<string, double?> price)
    {
        if (item.Kind == ItemKind.Unique) return new(Verdict.Check, "UNIQUE: CHECK ITS PRICE", ["Don't craft on it. Your sell list marks the dear ones."]);
        if (!data.goods.TryGetValue(item.Slot, out var goods)) return null;
        if (!item.Identified) return new(Verdict.Check, "IDENTIFY IT FIRST", []);

        string Cost(params string[] names)
        {
            var each = names.Select(price).ToList();
            return each.Any(x => x == null) ? "price unknown" : $"{each.Sum(x => x.Value):0.#} ex";
        }

        var hits = item.Mods.Select(m => Best(m, goods)).Where(h => h.Good != null).ToList();
        int good = hits.Count, strong = hits.Count(h => h.Strong);
        var found = good == 0 ? "No mods worth keeping." : "Good: " + string.Join(", ", hits.Select(h => h.Good.name + (h.Strong ? " (high)" : "")));
        int perSide = item.Slot == "jewel" ? 2 : 3;
        int open = Math.Max(0, perSide * 2 - item.Mods.Count);

        if (item.Locked)
            return good >= 3 ? new(Verdict.Sell, "CAN'T BE CRAFTED: LIST IT", [found, "Check similar items for a price."]) : new(Verdict.Stop, "CAN'T BE CRAFTED: VENDOR IT", [found]);

        switch (item.Kind)
        {
            case ItemKind.Normal:
                if (!data.blankSlots.Contains(item.Slot) || item.Level < data.blankMinLevel) return new(Verdict.Stop, "VENDOR IT", ["Plain items like this rarely repay the orbs."]);
                return new(Verdict.Craft, "CHEAP GAMBLE", [$"Transmute, then Augment ({Cost(data.transmute, data.augment)}).", "Go on only if both mods are good. Most will miss."]);

            case ItemKind.Magic when item.Mods.Count < 2:
                if (good == 0) return new(Verdict.Stop, "VENDOR IT", [found]);
                bool needPrefix = !item.Mods[0].IsPrefix;
                var want = goods.Where(g => g.side == "B" || g.side == (needPrefix ? "P" : "S")).Take(4).Select(g => $"{g.name} {g.min}+");
                return new(Verdict.Craft, $"AUGMENT IT ({Cost(data.augment)})", [found, $"Adds a {(needPrefix ? "prefix" : "suffix")}. Keep it if you get:", "  " + string.Join(", ", want), "Anything else: vendor it."]);

            case ItemKind.Magic:
                if (good < 2)
                    return strong == 1 && item.Slot != "jewel"
                        ? new(Verdict.Stop, "PROBABLY VENDOR IT", [found, $"One high mod. A Regal ({Cost(data.regal)}) is a long shot."])
                        : new(Verdict.Stop, "VENDOR IT", [found]);
                var lines = new List<string> { found };
                var essence = PickEssence(item, data, price);
                if (essence != null) lines.Add($"Safer: {essence.name} ({Cost(essence.name)}) = {essence.gives}");
                lines.Add($"{(essence != null ? "Cheaper" : "Next")}: Regal Orb ({Cost(data.regal)}), random mod");
                lines.Add($"Then 1 Exalted Orb ({Cost(data.exalt)}). Stop if it misses.");
                return new(Verdict.Craft, "WORTH MAKING RARE", lines);

            default:
                if (good >= 4 || (good == 3 && open == 0)) return new(Verdict.Sell, "LIST IT", [found, "Check similar items for a price."]);
                if (good == 3) return new(Verdict.Sell, "SELLABLE NOW", [found, $"{open} open. One Exalted Orb ({Cost(data.exalt)}) could lift it. List it either way."]);
                if (good == 2 && strong >= 1 && open > 0) return new(Verdict.Craft, $"ONE EXALTED ORB ({Cost(data.exalt)})", [found, $"{open} open. List it if you hit a third good mod, vendor it if not."]);
                return new(Verdict.Stop, "VENDOR IT", [found]);
        }
    }

    private static (GoodMod Good, bool Strong) Best(ModFact mod, List<GoodMod> goods)
    {
        foreach (var g in goods)
        {
            int value = g.stats.Sum(s => mod.Stats.GetValueOrDefault(s));
            if (value >= g.min) return (g, value >= g.top);
        }
        return (null, false);
    }

    // The cheapest resistance essence for an element the item doesn't have. Never one it already has as a mod: that can't be added twice.
    private static Essence PickEssence(ItemFacts item, CraftData data, Func<string, double?> price)
    {
        if (!data.essenceSlots.Contains(item.Slot)) return null;
        return data.essences
            .Where(e => !item.Mods.Any(m => m.Stats.ContainsKey(e.stat)))
            .OrderBy(e => item.ImplicitStats.Contains(e.stat)).ThenBy(e => price(e.name) ?? double.MaxValue)
            .FirstOrDefault();
    }
}
