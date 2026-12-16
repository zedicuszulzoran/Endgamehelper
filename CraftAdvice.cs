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
    public int blankMinLevel, topBaseLevel;
    public Dictionary<string, string> classSlots;
    public OtherRules other;
    public List<Essence> essences;
    public Dictionary<string, List<GoodMod>> goods;
}

public record ModFact(bool IsPrefix, Dictionary<string, int> Stats);
public enum ItemKind { Normal, Magic, Rare, Unique }
public record ItemFacts(string Slot, ItemKind Kind, bool Identified, bool Locked, int Level, List<ModFact> Mods, HashSet<string> ImplicitStats);

public enum Verdict { Stop, Craft, Sell, Check }
public record Advice(Verdict Verdict, string Title, List<string> Lines);

/// <summary>Decides the next step for gear: craft it, price check and sell it, or vendor it. Knows nothing about the game, so it can be tested on its own.</summary>
public static class CraftAdvice
{
    private const string Sell = "PRICE CHECK AND SELL", Vendor = "VENDOR IT";
    private const string NextLook = "Then hover it again for the next step.";
    private const int GoodToSell = 3, GoodToCraft = 2;

    // price: orb or item name to its cost in Exalted Orbs, or null when unknown
    public static Advice For(ItemFacts item, CraftData data, Func<string, double?> price)
    {
        if (!data.goods.TryGetValue(item.Slot, out var goods)) return null;
        if (!item.Identified) return new(Verdict.Check, "IDENTIFY IT FIRST", []);

        string Cost(params string[] names)
        {
            var each = names.Select(price).ToList();
            return each.Any(x => x == null) ? "price unknown" : $"{each.Sum(x => x.Value):0.#} ex";
        }

        var hits = item.Mods.Select(m => Best(m, goods)).Where(h => h.Good != null).ToList();
        int good = hits.Count, strong = hits.Count(h => h.Strong);
        var found = good == 0 ? "No mods worth keeping." : "Good: " + string.Join(", ", hits.GroupBy(h => h.Good.name)
            .Select(g => g.Key + (g.Count() > 1 ? " x" + g.Count() : "") + (g.All(h => h.Strong) ? " (high)" : "")));
        int perSide = item.Slot == "jewel" ? 2 : 3;
        int open = Math.Max(0, perSide * 2 - item.Mods.Count);

        if (item.Locked)
            return good >= GoodToSell ? new(Verdict.Sell, Sell, [found, "It can't be crafted any further."]) : new(Verdict.Stop, Vendor, [found, "It can't be crafted any further."]);

        switch (item.Kind)
        {
            case ItemKind.Normal:
                if (data.blankSlots.Contains(item.Slot) && item.Level >= data.blankMinLevel)
                    return new(Verdict.Craft, $"STEP 1: TRANSMUTE IT ({Cost(data.transmute)})", ["A cheap gamble. Most will miss.", NextLook]);
                if (item.Level >= data.topBaseLevel) return new(Verdict.Check, "PRICE CHECK IT", [$"Plain, but item level {item.Level}. Good bases this high can sell as they are.", "No similar ones selling: vendor it."]);
                return new(Verdict.Stop, Vendor, ["Plain items like this rarely repay the orbs."]);

            case ItemKind.Magic when item.Mods.Count < 2:
                if (good == 0) return new(Verdict.Stop, Vendor, [found]);
                bool needPrefix = !item.Mods[0].IsPrefix;
                var want = goods.Where(g => g.side == "B" || g.side == (needPrefix ? "P" : "S")).Take(4).Select(g => $"{g.name} {g.min}+");
                return new(Verdict.Craft, $"STEP 2: AUGMENT IT ({Cost(data.augment)})", [found, $"Adds a {(needPrefix ? "prefix" : "suffix")}. Good ones to hit:", "  " + string.Join(", ", want), "Miss: vendor it."]);

            case ItemKind.Magic:
                if (good < GoodToCraft) return new(Verdict.Stop, Vendor, [found, "One good mod isn't enough to build on."]);
                var lines = new List<string> { found };
                var essence = PickEssence(item, data, price);
                if (essence != null) lines.Add($"Safer: {essence.name} ({Cost(essence.name)}) = {essence.gives}");
                lines.Add($"{(essence != null ? "Cheaper" : "Use")}: Regal Orb ({Cost(data.regal)}), random mod");
                lines.Add(NextLook);
                return new(Verdict.Craft, "STEP 3: MAKE IT RARE", lines);

            default:
                if (good >= GoodToSell)
                    return new(Verdict.Sell, Sell, open > 0 && good == GoodToSell
                        ? [found, $"List it now, or gamble an Exalted Orb first ({Cost(data.exalt)}, {open} open)."]
                        : [found, "Search for similar items and match the cheapest."]);
                if (good >= GoodToCraft && strong >= 1 && open > 0)
                    return new(Verdict.Craft, $"STEP 4: EXALT IT ({Cost(data.exalt)})", [found, $"{open} open. A third good mod makes it sellable.", NextLook]);
                return new(Verdict.Stop, Vendor, [found, open > 0 ? "Not good enough to spend more orbs on." : "It's full, so it can't be fixed cheaply."]);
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
