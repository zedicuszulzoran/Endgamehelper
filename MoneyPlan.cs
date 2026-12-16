using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AtlasGuide;

public class MoneyStep { public string id, t, h, auto; public string[] prices; }
public class MoneyTask { public string t; public string[] prices; }
public class MoneyPhase { public int from, to; public string name; public List<MoneyTask> @do; }

public class MoneyPlan
{
    public string leagueStartUtc;
    public int lastDay;
    public List<MoneyStep> steps;
    public List<MoneyPhase> phases;

    public int Day(DateTime utcNow) =>
        (int)Math.Floor((utcNow - DateTime.Parse(leagueStartUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal)).TotalDays) + 1;

    // Null once the league is older than the plan covers
    public MoneyPhase Phase(int day) => phases.FirstOrDefault(p => day >= p.from && day <= p.to);

    // A step is done when ticked, or when its tree has enough points ("core:75")
    public static bool IsDone(MoneyStep step, ICollection<string> ticked, Func<string, int> points)
    {
        if (ticked.Contains(step.id)) return true;
        if (step.auto == null) return false;
        var parts = step.auto.Split(':');
        return points(parts[0]) >= int.Parse(parts[1], CultureInfo.InvariantCulture);
    }
}
