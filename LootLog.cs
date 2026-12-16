using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AtlasGuide;

public record LootItem(string Name, int Count, double Exalts);
public record MapEarnings(string Name, int Runs, double PerHour);
public record LootSummary(int Maps, double Hours, double Exalts, List<LootItem> Best, List<MapEarnings> Areas)
{
    public double PerHour => Hours > 0 ? Exalts / Hours : 0;
}

/// <summary>What you've picked up, from the record the Map Profit plugin keeps. Empty without that plugin.</summary>
public class LootLog(string configFolder, Action<string> log)
{
    private const int FewestRuns = 2;
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(5);
    private DateTime _next;
    private Task _reading = Task.CompletedTask;
    private volatile LootSummary _summary;

    public LootSummary Summary
    {
        get
        {
            if (DateTime.Now >= _next && _reading.IsCompleted) { _next = DateTime.Now + RefreshEvery; _reading = Task.Run(Read); }
            return _summary;
        }
    }

    private void Read()
    {
        try
        {
            var folder = Path.Combine(configFolder, "..", "MapProfit", "Sessions");
            if (!Directory.Exists(folder)) return;
            var newest = new DirectoryInfo(folder).GetFiles("*.json").OrderByDescending(f => f.Length).FirstOrDefault();
            if (newest == null) return;
            using var stream = new FileStream(newest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); // Map Profit may be saving
            using var reader = new StreamReader(stream);
            _summary = Sum(reader.ReadToEnd());
        }
        catch (Exception e) { log($"EndgameHelper: couldn't read Map Profit's record: {e.Message}"); }
    }

    public static LootSummary Sum(string json)
    {
        var runs = (JObject.Parse(json)["Runs"] as JArray ?? []).OfType<JObject>().ToList();
        double Seconds(JObject r) => (double?)r["ActiveSeconds"] ?? 0;
        IEnumerable<JObject> Loot(JObject r) => (r["Loot"] as JObject)?.PropertyValues().OfType<JObject>() ?? [];
        double Worth(JObject l) => (double?)l["Exalted"] ?? 0;
        var items = runs.SelectMany(Loot).GroupBy(l => (string)l["Name"] ?? "").Select(g => new LootItem(g.Key, g.Sum(l => (int?)l["Quantity"] ?? 0), g.Sum(Worth))).OrderByDescending(i => i.Exalts).ToList();
        var areas = runs.Where(r => Seconds(r) > 0).GroupBy(r => ((string)r["Name"] ?? "").Split(" (")[0])
            .Where(g => g.Count() >= FewestRuns).Select(g => new MapEarnings(g.Key, g.Count(), g.Sum(r => Loot(r).Sum(Worth)) / (g.Sum(Seconds) / 3600))).OrderByDescending(a => a.PerHour).ToList();
        return new LootSummary(runs.Count, runs.Sum(Seconds) / 3600, items.Sum(i => i.Exalts), items, areas);
    }
}
