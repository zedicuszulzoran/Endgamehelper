using System;
using System.Collections.Generic;
using System.Linq;

namespace AtlasGuide;

/// <summary>One tier of a modifier an item could get.</summary>
/// <param name="Best">The highest roll of each stat, by name.</param>
public record PoolMod(string Family, bool IsPrefix, int Level, Dictionary<string, int> Best);

/// <summary>
/// Works out roughly how likely the next random modifier is to be a good one. The game hides the real weights (its files only
/// say if a modifier can appear), so every kind of modifier counts the same and higher tiers count as rarer. Knows nothing about the game, so it can be tested.
/// </summary>
public static class Odds
{
    /// <param name="pool">Everything that can still appear on this item.</param>
    /// <param name="side">True for a prefix, false for a suffix, null for either.</param>
    /// <returns>0 to 1, or null when nothing can appear.</returns>
    public static double? OfGood(IEnumerable<PoolMod> pool, IReadOnlyList<GoodMod> goods, float rollScale, bool? side)
    {
        double good = 0;
        int families = 0;
        foreach (var family in pool.Where(m => side == null || m.IsPrefix == side).GroupBy(m => (m.Family, m.IsPrefix)))
        {
            families++;
            var tiers = family.OrderBy(m => m.Level).ToList();
            double all = 0, hits = 0;
            for (int i = 0; i < tiers.Count; i++)
            {
                double weight = tiers.Count - i; // the lowest tier is the most common
                all += weight;
                if (goods.Any(g => g.stats.Sum(s => tiers[i].Best.GetValueOrDefault(s)) >= g.min * rollScale)) hits += weight;
            }
            good += hits / all;
        }
        return families == 0 ? null : good / families;
    }
}
