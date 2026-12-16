using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AtlasGuide;

/// <summary>How to make money from one league mechanic.</summary>
public class Strategy
{
    public string id, name = "", search = "", tree = "", rating = "", needs = "", cost = "", source = "";
    public string master;              // the Master that suits it, and which options to take
    public List<string> masterPicks = [];
    public Dictionary<string, string[]> auto = []; // setup step to the rules that tick it
    public List<string> setup = [], loop = [], tablets = [], atlas = [], sell = [], avoid = [];
    [JsonIgnore] public bool Mine;

    public string StepId(int i) => $"mech:{id}:{setup[i]}"; // by its words, so editing the list doesn't tick the wrong step
}

public class StrategyFile { public string checkedOn; [JsonProperty("checked")] private string Checked { set => checkedOn = value; } public List<Strategy> list = []; }

/// <summary>The built-in strategies, with the player's own on top. Only the player's are ever written to disk.</summary>
public class StrategyBook(List<Strategy> builtIn, string path)
{
    private List<Strategy> _mine = [];
    public List<Strategy> All { get; private set; } = builtIn;

    public void Load()
    {
        _mine = File.Exists(path) ? JsonConvert.DeserializeObject<List<Strategy>>(File.ReadAllText(path)) ?? [] : [];
        Merge();
    }

    /// <summary>A copy to edit, so nothing changes until it's saved.</summary>
    public static Strategy Copy(Strategy s) => JsonConvert.DeserializeObject<Strategy>(JsonConvert.SerializeObject(s));

    public void Save(Strategy s)
    {
        if (string.IsNullOrWhiteSpace(s.id)) s.id = "my" + Guid.NewGuid().ToString("N")[..8];
        int at = _mine.FindIndex(x => x.id == s.id);
        if (at < 0) _mine.Add(s); else _mine[at] = s;
        Write();
    }

    /// <summary>Removes the player's version. A changed built-in one goes back to how it came.</summary>
    public void Remove(string id)
    {
        _mine.RemoveAll(x => x.id == id);
        Write();
    }

    private void Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonConvert.SerializeObject(_mine, Formatting.Indented));
        Merge();
    }

    private void Merge()
    {
        foreach (var s in _mine) s.Mine = true;
        All = builtIn.Select(b => _mine.FirstOrDefault(m => m.id == b.id) ?? b).Concat(_mine.Where(m => builtIn.All(b => b.id != m.id))).ToList();
    }
}
