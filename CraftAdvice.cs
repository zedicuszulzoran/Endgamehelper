using System;
using System.Collections.Generic;
using System.Linq;

namespace AtlasGuide;

public class GoodMod { public string name, side; public string[] stats; public int min, top; }
public class Essence { public string name, stat, gives; }
/// <summary>What sells at this point in the league. Early on, buyers take weaker rolls because little else is listed.</summary>
public class LeagueAge
{
    public int untilDay;        // the last day these rules apply
    public float rollScale;     // multiplies every "worth keeping" roll
    public int goodToSell;      // good mods a rare needs
    public int strongToSell;    // how many of those must be high rolls
    public double uniqueSellFrom;
    public string tip;
}

public class CraftData
{
    public List<LeagueAge> ages;
    public Dictionary<string, string> mustHave; // a mod the slot needs before two good mods are enough

    public LeagueAge Age(int day) => ages.FirstOrDefault(a => day <= a.untilDay) ?? ages[^1];

    public string transmute, augment, regal, exalt;
    public string[] blankSlots, essenceSlots;
    public Dictionary<string, string> chanceBases; // plain items people buy to use an Orb of Chance on, and the unique they hope for
    public int blankMinLevel, topBaseLevel;
    public Dictionary<string, string> classSlots;
    public OtherRules other;
    public List<Essence> essences;
    public Dictionary<string, List<GoodMod>> goods;
}

public record ModFact(bool IsPrefix, Dictionary<string, int> Stats);
public enum ItemKind { Normal, Magic, Rare, Unique }
public record ItemFacts(string Slot, ItemKind Kind, bool Identified, bool Locked, int Level, List<ModFact> Mods, HashSet<string> ImplicitStats, string Base = null);

public enum Verdict { Stop, Craft, Sell, Check }
/// <param name="Uses">What carries out this step, best first. Null when there's nothing to use.</param>
/// <param name="IsGear">False for Waystones and Tablets.</param>
public record Advice(Verdict Verdict, string Title, List<string> Lines, string[] Uses = null, bool IsGear = true)
{
    /// <summary>Roughly how likely this step is to add a good modifier, from 0 to 1. Null when it isn't a gamble.</summary>
    public double? Chance { get; init; }
    /// <summary>True for single items that belong in a merchant tab. Stacks go on the currency exchange.</summary>
    public bool Listable { get; init; }
}

/// <summary>What the Equipment Check plugin thinks of an item.</summary>
/// <param name="Tier">0 to 3: how likely it is that other players want it.</param>
/// <param name="Better">It looks better than what you're wearing.</param>
public record GearVerdict(int Tier, bool Better)
{
    public static readonly GearVerdict None = new(0, false);
}

/// <summary>Decides the next step for gear: craft it, price check and sell it, or vendor it. Knows nothing about the game, so it can be tested on its own.</summary>
public static class CraftAdvice
{
    private const string Sell = "PRICE CHECK AND SELL", Vendor = "VENDOR IT";
    private const string NextLook = "Then hover it again for the next step.";
    private const int GoodToCraft = 2, AlwaysEnough = 3;

    // price: orb or item name to its cost in Exalted Orbs, or null when unknown
    public static Advice For(ItemFacts item, CraftData data, Func<string, double?> price, int day)
    {
        if (item is { Kind: ItemKind.Normal, Locked: false, Base: not null } && data.chanceBases?.TryGetValue(item.Base, out var target) == true)
            return new(Verdict.Sell, "SELL IT TO PLAYERS", [$"People buy plain {item.Base}s to chance for {target}.", "Don't vendor it and don't use orbs on it.", "Search for the same plain base and match the cheapest."]);

        var age = data.Age(day);
        if (!data.goods.TryGetValue(item.Slot, out var goods)) return null;
        if (!item.Identified) return new(Verdict.Check, "IDENTIFY IT FIRST", [], ["Scroll of Wisdom"]);

        string Cost(params string[] names)
        {
            var each = names.Select(price).ToList();
            return each.Any(x => x == null) ? "price unknown" : $"{each.Sum(x => x.Value):0.#} ex";
        }

        var hits = item.Mods.Select(m => Best(m, goods, age.rollScale)).Where(h => h.Good != null).ToList();
        int good = hits.Count, strong = hits.Count(h => h.Strong);
        var found = good == 0 ? "No mods worth keeping." : "Good: " + string.Join(", ", hits.GroupBy(h => h.Good.name)
            .Select(g => g.Key + (g.Count() > 1 ? " x" + g.Count() : "") + (g.All(h => h.Strong) ? " (high)" : "")));
        // Two mods only sell with the one buyers look for first, such as movement speed on boots
        bool hasMustHave = !data.mustHave.TryGetValue(item.Slot, out var must) || hits.Any(h => h.Good.name == must);
        bool sells = good >= age.goodToSell && strong >= age.strongToSell && (good >= AlwaysEnough || hasMustHave);
        string when = $"League day {day}: {age.tip}";
        int perSide = item.Slot == "jewel" ? 2 : 3;
        int open = Math.Max(0, perSide * 2 - item.Mods.Count);

        if (item.Locked)
            return sells ? new(Verdict.Sell, Sell, [found, when, "It can't be crafted any further."]) : new(Verdict.Stop, Vendor, [found, "It can't be crafted any further."]);

        switch (item.Kind)
        {
            case ItemKind.Normal:
                if (data.blankSlots.Contains(item.Slot) && item.Level >= data.blankMinLevel)
                    return new(Verdict.Craft, $"STEP 1: TRANSMUTE IT ({Cost(data.transmute)})", ["A cheap gamble. Most will miss.", NextLook], [data.transmute]);
                if (item.Level >= data.topBaseLevel) return new(Verdict.Check, "PRICE CHECK IT", [$"Plain, but item level {item.Level}. Good bases this high can sell as they are.", "No similar ones selling: vendor it."]);
                return new(Verdict.Stop, Vendor, ["Plain items like this rarely repay the orbs."]);

            case ItemKind.Magic when item.Mods.Count < 2:
                if (good == 0) return new(Verdict.Stop, Vendor, [found]);
                bool needPrefix = !item.Mods[0].IsPrefix;
                var want = goods.Where(g => g.side == "B" || g.side == (needPrefix ? "P" : "S")).Take(4).Select(g => $"{g.name} {g.min}+");
                return new(Verdict.Craft, $"STEP 2: AUGMENT IT ({Cost(data.augment)})", [found, $"Adds a {(needPrefix ? "prefix" : "suffix")}. Good ones to hit:", "  " + string.Join(", ", want), "Miss: vendor it."], [data.augment]);

            case ItemKind.Magic:
                if (good < GoodToCraft) return new(Verdict.Stop, Vendor, [found, "One good mod isn't enough to build on."]);
                var lines = new List<string> { found };
                var essence = PickEssence(item, data, price);
                if (essence != null) lines.Add($"Safer: {essence.name} ({Cost(essence.name)}) = {essence.gives}");
                lines.Add($"{(essence != null ? "Cheaper" : "Use")}: Regal Orb ({Cost(data.regal)}), random mod");
                lines.Add(NextLook);
                return new(Verdict.Craft, "STEP 3: MAKE IT RARE", lines, essence != null ? [essence.name, data.regal] : [data.regal]);

            default:
                if (sells)
                    return new(Verdict.Sell, Sell, open > 0 && good <= AlwaysEnough
                        ? [found, when, $"List it now, or gamble an Exalted Orb first ({Cost(data.exalt)}, {open} open)."]
                        : [found, when, "Search for similar items and match the cheapest."]);
                if (good >= GoodToCraft && strong >= 1 && open > 0)
                    return new(Verdict.Craft, $"STEP 4: EXALT IT ({Cost(data.exalt)})", [found, $"{open} open. A third good mod makes it sellable.", NextLook], [data.exalt]);
                return new(Verdict.Stop, Vendor, [found, open > 0 ? "Not good enough to spend more orbs on." : "It's full, so it can't be fixed cheaply."]);
        }
    }

    // First match wins, so "USE IT OR SELL IT" comes before both "SELL" and "USE IT"
    private static readonly (string InTitle, string Word)[] Words =
    [
        ("USE IT OR SELL", "SELL"), ("IDENTIFY", "IDENTIFY"), ("VENDOR", "VENDOR"), ("SELL", "SELL"), ("PRICE CHECK", "CHECK"),
        ("COMBINE", "COMBINE"), ("RUN IT", "RUN"), ("HOLD", "HOLD"), ("KEEP", "KEEP"), ("USE IT", "USE")
    ];

    /// <summary>The advice in one word, short enough to fit on an item.</summary>
    public static string Word(Advice advice) =>
        advice.Verdict == Verdict.Craft ? "CRAFT" : Words.FirstOrDefault(w => advice.Title.Contains(w.InTitle)).Word ?? "CHECK";

    private static (GoodMod Good, bool Strong) Best(ModFact mod, List<GoodMod> goods, float rollScale)
    {
        foreach (var g in goods)
        {
            int value = g.stats.Sum(s => mod.Stats.GetValueOrDefault(s));
            if (value >= g.min * rollScale) return (g, value >= g.top);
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
