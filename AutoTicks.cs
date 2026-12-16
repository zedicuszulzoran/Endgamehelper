using System;
using System.Collections.Generic;
using System.Linq;

namespace AtlasGuide;

/// <summary>What the plugin can see of your progress.</summary>
public record Progress(Func<string, int> Points, Func<string, int> MaxPoints, IReadOnlyCollection<string> Trees, Func<string, int> MasterPoints,
    ICollection<string> Nodes, IReadOnlyDictionary<string, string> Quests, ICollection<string> QuestsDone, ICollection<string> Kills, int BestWaystone, ICollection<string> Done);

/// <summary>
/// Decides from a short rule if a step is finished. Any one rule of a step is enough. No game access, so it can be tested.
///   points:core:75    a tree has this many points       full:any:2      this many mechanic trees are full
///   master:Hilda:4    a Master has this many points     masters:all     every Master has four
///   tier:15           you've held a Waystone this high  node:Name       an Atlas node is allocated
///   quest:Name        a quest is finished               started:Name    a quest has begun
///   now:Name:a,b      the quest's current goal mentions one of these words, so what came before it is done
///   kill:Name         the plugin saw this boss die      done:a,b        all of these steps are ticked
/// </summary>
public static class AutoTicks
{
    public const int MasterMax = 4;

    public static bool Finished(IEnumerable<string> rules, Progress p) => rules?.Any(r => Holds(r, p)) == true;

    private static bool Holds(string rule, Progress p)
    {
        var part = rule.Split(':');
        bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        switch (part[0])
        {
            case "points": return p.Points(part[1]) >= int.Parse(part[2]);
            case "full": return p.Trees.Count(t => t != "core" && p.Points(t) >= p.MaxPoints(t)) >= int.Parse(part[2]);
            case "master": return p.MasterPoints(part[1]) >= int.Parse(part[2]);
            case "masters": return new[] { "Hilda", "Doryani", "Jado" }.All(m => p.MasterPoints(m) >= MasterMax);
            case "tier": return p.BestWaystone >= int.Parse(part[1]);
            case "node": return p.Nodes.Contains(part[1]);
            case "quest": return p.QuestsDone.Any(q => Same(q, part[1]));
            case "started": return p.QuestsDone.Concat(p.Quests.Keys).Any(q => Same(q, part[1]));
            case "now":
                var goal = p.Quests.FirstOrDefault(q => Same(q.Key, part[1])).Value;
                return goal != null && part[2].Split(',').Any(w => goal.Contains(w, StringComparison.OrdinalIgnoreCase));
            case "kill": return p.Kills.Any(k => k.Contains(part[1], StringComparison.OrdinalIgnoreCase));
            case "done": return part[1].Split(',').All(p.Done.Contains);
            default: return false;
        }
    }
}
