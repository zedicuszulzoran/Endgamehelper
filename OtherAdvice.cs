using System;
using System.Collections.Generic;

namespace AtlasGuide;

/// <summary>Limits for everything that isn't craftable gear. Prices are in Exalted Orbs.</summary>
public class OtherRules
{
    public double stackSellFrom;
    public int keepWaystonesFrom;
    public string alchemy, regal, transmute, augment;
    public string[] vendorClasses;
}

public enum OtherKind { Unique, Waystone, Tablet, Priced, Junk }

/// <param name="Price">What the whole stack is worth in Exalted Orbs, or null when unknown.</param>
/// <param name="Trend">"SELL|why" or "HOLD|why" from past leagues, or empty.</param>
public record OtherFacts(OtherKind Kind, ItemKind Rarity, bool Locked, int Tier, int ModCount, double? Price, string Trend);

/// <summary>Advice for uniques, waystones, tablets, currency, gems, flasks and the rest. Knows nothing about the game, so it can be tested on its own.</summary>
public static class OtherAdvice
{
    public static Advice For(OtherFacts item, OtherRules rules, Func<string, double?> price, double uniqueSellFrom)
    {
        string Cost(string name) => price(name) is { } ex ? $"{ex:0.#} ex" : "price unknown";
        var worth = item.Price is > 0 and var p ? p < 0.1 ? "under 0.1 ex" : $"{p:0.#} ex" : null;

        switch (item.Kind)
        {
            case OtherKind.Unique:
                if (worth == null) return new(Verdict.Check, "PRICE CHECK IT", ["Unique with no known price."]);
                return item.Price >= uniqueSellFrom
                    ? new(Verdict.Sell, $"PRICE CHECK AND SELL ({worth})", ["Good rolls can be worth more, bad rolls less."])
                    : new(Verdict.Stop, $"VENDOR IT ({worth})", ["Too cheap to be worth a sale slot."]);

            case OtherKind.Waystone:
                if (item.Tier < rules.keepWaystonesFrom) return new(Verdict.Check, "COMBINE IT", [$"Tier {item.Tier} is below what you run. Three make one of the next tier."]);
                if (item.Locked || item.Rarity == ItemKind.Rare) return new(Verdict.Sell, "READY: RUN IT", [$"Tier {item.Tier}. Check its mods are safe for you first."]);
                return item.Rarity == ItemKind.Normal
                    ? new(Verdict.Craft, $"ALCH IT ({Cost(rules.alchemy)})", [$"Tier {item.Tier}. Then run it."], [rules.alchemy], false)
                    : new(Verdict.Craft, $"REGAL IT ({Cost(rules.regal)})", [$"Tier {item.Tier}. Then run it."], [rules.regal], false);

            case OtherKind.Tablet:
                if (!item.Locked && item.Rarity == ItemKind.Normal) return new(Verdict.Craft, $"TRANSMUTE IT ({Cost(rules.transmute)})", [worth == null ? "Then hover it again." : $"Sells for about {worth} plain. Then hover it again."], [rules.transmute], false);
                if (!item.Locked && item.Rarity == ItemKind.Magic && item.ModCount < 2) return new(Verdict.Craft, $"AUGMENT IT ({Cost(rules.augment)})", ["Then use it or sell it."], [rules.augment], false);
                return item.Price >= rules.stackSellFrom
                    ? new(Verdict.Sell, $"USE IT OR SELL IT ({worth})", ["That's the usual price. Good mods can be worth more."])
                    : new(Verdict.Check, "USE IT" + (worth == null ? "" : $" ({worth})"), ["Too cheap to bother selling."]);

            case OtherKind.Priced:
                if (worth == null) return null;
                var trend = (item.Trend ?? "").Split('|');
                if (trend.Length == 2 && item.Price >= rules.stackSellFrom)
                    return trend[0] == "SELL"
                        ? new(Verdict.Sell, $"SELL NOW ({worth})", [trend[1] + ".", "Keep only what you'll use this week."])
                        : new(Verdict.Check, $"HOLD IT ({worth})", [trend[1] + "."]);
                return item.Price >= rules.stackSellFrom
                    ? new(Verdict.Sell, $"USE IT OR SELL IT ({worth})", ["Past leagues show no clear rise or fall from here."])
                    : new(Verdict.Check, $"KEEP IT TO USE ({worth})", []);

            default:
                return new(Verdict.Stop, "VENDOR IT", ["These rarely sell. Keep it only if it beats yours."]);
        }
    }
}
