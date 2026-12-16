using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AtlasGuide;

public class EssenceData
{
    public string vaalOrb;
    public double freed, rerolled, added, unchanged, upgraded;
    public Dictionary<string, string> upgrades;
    public string[] corrupted, special, kinds;
}

/// <param name="Worth">What it drops as it is, in Exalted Orbs.</param>
/// <param name="Gain">How much better or worse a Vaal Orb makes it on average, after paying for the orb. Null when prices are missing or it's already corrupted.</param>
public record EssenceResult(double Worth, double? Gain, bool Corrupted);

/// <summary>Works out whether a Vaal Orb on an essence monster pays. Knows nothing about the game, so it can be tested on its own.</summary>
public static partial class EssenceAdvice
{
    private const string Normal = "Normal", Corrupted = "Corrupted", Special = "Special";

    [GeneratedRegex(@"(?:(?:Lesser|Greater|Perfect) )?Essence of (?:the )?[A-Z][a-z]+")]
    private static partial Regex EssenceName();

    /// <summary>Every essence named in a monster's label, with repeats.</summary>
    public static List<string> Names(IEnumerable<string> texts) => texts.SelectMany(t => EssenceName().Matches(t ?? "").Select(m => m.Value)).ToList();

    public static string Tier(string essence, EssenceData data) =>
        data.corrupted.Contains(essence) ? Corrupted : data.special.Contains(essence) ? Special
        : essence.Split(' ')[0] is var first && first != "Essence" ? first : Normal;

    public static EssenceResult Judge(IReadOnlyList<string> essences, bool corrupted, EssenceData data, Func<string, double?> price)
    {
        double worth = essences.Sum(e => price(e) ?? 0);
        if (corrupted || essences.Count == 0 || essences.Any(e => price(e) == null) || price(data.vaalOrb) is not { } orb) return new(worth, null, corrupted);

        // Averages treat every essence of a tier as equally likely
        double? Average(string tier) => tier switch
        {
            Corrupted => Mean(data.corrupted),
            Special => null,
            Normal => Mean(data.kinds.Select(k => $"Essence of {k}")),
            _ => Mean(data.kinds.Select(k => $"{tier} Essence of {k}"))
        };
        double? Mean(IEnumerable<string> names)
        {
            var known = names.Select(price).Where(p => p != null).Select(p => p.Value).ToList();
            return known.Count == 0 ? null : known.Average();
        }

        // Essences outside the normal tiers are lost on a reroll, and come back as the best normal tier on the monster
        var tiers = essences.Select(e => Tier(e, data)).ToList();
        string main = new[] { "Perfect", "Greater", Normal, "Lesser" }.FirstOrDefault(tiers.Contains) ?? "Greater";
        if (Average(main) is not { } random) return new(worth, null, false);
        double rerolled = tiers.Sum(t => Average(t is Corrupted or Special ? main : t) ?? random);
        double upgraded = essences.Zip(tiers, (e, t) => data.upgrades.TryGetValue(t, out var next) ? Math.Max(Average(next) ?? 0, price(e).Value) : price(e).Value).Sum();

        double after = (data.freed + data.unchanged) * worth + data.rerolled * rerolled + data.added * (worth + random) + data.upgraded * upgraded;
        return new(worth, after - worth - orb, false);
    }
}
