using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using ExileCore2;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using ExileCore2.Shared.Helpers;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;
using Hexa.NET.ImGui;
using Newtonsoft.Json;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class AtlasGuideSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new ToggleNode(true);
    public bool ShowPanel { get; set; } = true;
    public string Mechanic { get; set; } // the strategy being followed
    public bool ShowMore { get; set; } // off keeps the guide to the essentials
    public HashSet<string> HiddenTabs { get; set; } = new();
    public PanelColors Colors { get; set; } = new();
    public bool AutoTrack { get; set; } = true;
    public bool RelayLabels { get; set; }
    public bool HideOnHover { get; set; } = true;
    public bool HideWithStash { get; set; } = true;
    public bool HideWithWindows { get; set; } = true;
    public bool UseGameCount { get; set; } = true;
    public Dictionary<string, int> Seen { get; set; } = new();
    public int Unspent { get; set; } = -1;
    public bool AtlasUnlocked { get; set; }
    public int Tab { get; set; }
    public Dictionary<string, int> MasterPoints { get; set; } = new(); // points earned, read from each Master's window
    public Dictionary<string, int> MasterLeft { get; set; } = new(); // points not placed yet
    public Dictionary<string, int> Points { get; set; } = new();
    public HashSet<string> Done { get; set; } = new();
    public List<string> Log { get; set; } = new();
    public RouteSettings Route { get; set; } = new();
    public CraftSettings Craft { get; set; } = new();
    public BagCheckSettings BagCheck { get; set; } = new();
    public CraftButtonSettings CraftButton { get; set; } = new();
    public EssenceSettings Essences { get; set; } = new();
    public PanelTextSizes TextSizes { get; set; } = new();
}

public class PanelColors
{
    public Vector4 Heading { get; set; } = new(0.64f, 0.58f, 0.98f, 1f);
    public Vector4 Text { get; set; } = new(0.90f, 0.91f, 0.93f, 1f);
    public Vector4 Hint { get; set; } = new(0.55f, 0.57f, 0.62f, 1f);
    public Vector4 Next { get; set; } = new(0.98f, 0.82f, 0.10f, 1f);
    public Vector4 Background { get; set; } = new(0.09f, 0.10f, 0.12f, 0.96f);
}

/// <summary>Text sizes in pixels, one per part of the panel.</summary>
public class PanelTextSizes
{
    public float Buttons { get; set; } = TextSize.Default;
    public float Headings { get; set; } = TextSize.Default;
    public float Steps { get; set; } = TextSize.Default;
    public float Hints { get; set; } = TextSize.Default;
    public float RelayLabel { get; set; } = TextSize.Default;
}

public class Tree { public string id, name, hub, boss, note; public int max, good; }
public class RStep { public string id, t, h, pl; public string[] pts; public bool campaign; }
public class Phase { public string name; public List<RStep> steps; }
public class MStep { public string id, t, h; }
public class Master { public string name, where, best; public List<MStep> steps; public List<string> picks; }
public class Data
{
    public List<RouteNode> route; public List<OptionPick> picks;
    public List<Master> masters; public List<string> masterRules; public List<MasterGoal> masterPlan;
    public List<Tree> trees; public Dictionary<string, object[]> pinnacles; public List<Phase> phases;
    public List<object[]> order, paths, choices, sources; public List<string> tips;
}

public class AtlasGuide : BaseSettingsPlugin<AtlasGuideSettings>
{
    private static readonly Vector4 Accent = new(0.49f, 0.36f, 0.99f, 1f);
    private static PanelColors _colors = new(); // the current settings, refreshed before each draw
    private static Vector4 Heading => _colors.Heading;
    private static readonly Vector4 TitleBg = new(0.13f, 0.13f, 0.21f, 1f);
    private static readonly Vector4 TickBox = new(0.30f, 0.29f, 0.45f, 1f);
    private static Vector4 TextOn => _colors.Text;
    private static Vector4 TextDim => _colors.Hint;
    private static Vector4 Gold => _colors.Next;
    private static readonly Vector4 Green = new(0.30f, 0.85f, 0.45f, 1f);
    private static readonly string[] Tabs = { "Overview", "Roadmap", "Core tree", "Mechanics", "Masters", "Info", "Money" };
    private const int TabsPerRow = 6;
    private const float MaxPanelHeight = 0.9f; // share of the screen
    private const string EndgameTown = "G_Endgame_Town";

    private Data _d;
    private MoneyPlan _money;
    private StrategyBook _strategies;
    private StrategyEditor _editor;
    private string _message = "";
    private LivePrices _prices;
    private CraftAdvisor _crafting;
    private BagCheck _bagCheck;
    private CraftButton _craftButton;
    private EssenceLabels _essences;
    private DateTime _craftErrorAt;
    private const int MaxPanelDepth = 8;
    private const int MaxPanelElements = 1500;
    private DateTime _nextScan;
    private DateTime _nextPanel;
    private readonly HashSet<(uint Area, uint Entity)> _counted = new();
    private Vector3? _relay;
    private string _probeMsg = "";

    // Display name only. The class and folder keep the old name so saved settings still load (AtlasGuide_settings.json).
    public AtlasGuide() { Name = "EndgameHelper"; }

    public override bool Initialise()
    {
        // atlas.json is built into the dll (see the csproj), because ExileCore2 runs plugins from Plugins\Temp without loose data files
        try
        {
            LoadData();
            _prices = new LivePrices(GameController);
            _crafting = new CraftAdvisor(GameController, Graphics, LoadOwn<CraftData>("craft.json"), _prices, LeagueDay);
            _bagCheck = new BagCheck(GameController, Graphics, ConfigDirectory, item => _crafting.Advise(item));
            _essences = new EssenceLabels(GameController, Graphics, LoadOwn<EssenceData>("essences.json"), _prices.InExalts, m => LogMessage(m));
            _craftButton = new CraftButton(GameController, Graphics, ConfigDirectory, item => _crafting.Advise(item), _prices.InExalts);
        }
        catch (Exception e) { LogError($"EndgameHelper: could not load its data: {e.Message}"); return false; }
        // ExileMaps asks for this, so maps with your mechanic are worth more on the route
        GameController.PluginBridge.SaveMethod("EndgameHelper.GetMechanics", () => Settings.Enable.Value && Following?.search is { Length: > 0 } word ? new[] { word } : Array.Empty<string>());
        // ExchangeHelper asks for this, so its sell list follows the same rules as the hover advice
        GameController.PluginBridge.SaveMethod("EndgameHelper.GetStackAdvice", (string name, int count) => Settings.Enable.Value ? _crafting.StackAdvice(name, count) : "");
        return true;
    }

    private static readonly string[] DataFiles = { "atlas.json", "money.json", "craft.json", "essences.json" };
    private string OwnFile(string file) => Path.Combine(ConfigDirectory, "my_" + file);
    private Strategy Following => _strategies?.All.FirstOrDefault(s => s.id == Settings.Mechanic);

    private void LoadData()
    {
        _d = LoadOwn<Data>("atlas.json");
        _money = LoadOwn<MoneyPlan>("money.json");
        _strategies = new StrategyBook(Load<StrategyFile>("mechanics.json").list, OwnFile("mechanics.json"));
        try { _strategies.Load(); }
        catch (Exception e) { LogError($"EndgameHelper: my_mechanics.json has a mistake in it, so only the built-in strategies are showing: {e.Message}"); }
        _editor = new StrategyEditor(_strategies, m => _message = m);
    }

    // Your own copy wins. If it has a mistake in it, the built-in one is used and the mistake is reported.
    private T LoadOwn<T>(string file)
    {
        var path = OwnFile(file);
        if (File.Exists(path))
        {
            try { if (JsonConvert.DeserializeObject<T>(File.ReadAllText(path)) is { } own) return own; }
            catch (Exception e) { LogError($"EndgameHelper: my_{file} has a mistake in it, so the built-in one is used: {e.Message}"); }
        }
        return Load<T>(file);
    }

    private void CopyForEditing()
    {
        Directory.CreateDirectory(ConfigDirectory);
        foreach (var file in DataFiles.Where(f => !File.Exists(OwnFile(f))))
        {
            using var from = typeof(AtlasGuide).Assembly.GetManifestResourceStream(file);
            using var to = File.Create(OwnFile(file));
            from.CopyTo(to);
        }
    }

    private static T Load<T>(string file)
    {
        using var reader = new StreamReader(typeof(AtlasGuide).Assembly.GetManifestResourceStream(file)
            ?? throw new FileNotFoundException(file + " is not built into the plugin"));
        return JsonConvert.DeserializeObject<T>(reader.ReadToEnd());
    }

    public override void AreaChange(AreaInstance area) { _relay = null; }

    // Nodes allocated on the Atlas, read straight from the game (all trees together)
    private int Allocated()
    {
        try { return GameController.IngameState.ServerData?.AtlasPassiveSkillIds?.Count ?? 0; }
        catch { return 0; }
    }

    // Opening the Atlas or owning any Atlas point means the campaign is finished. Remembered from then on.
    private bool SeesAtlas()
    {
        if (Allocated() > 0 || Settings.Seen.Values.Any(v => v > 0)) return true;
        try
        {
            var ui = GameController.IngameState.IngameUi;
            return ui.AtlasTreePanel?.IsVisible == true || ui.WorldMap?.AtlasPanel?.IsVisible == true;
        }
        catch { return false; }
    }

    private List<RStep> Steps(Phase p) => p.steps.Where(s => !(s.campaign && Settings.AtlasUnlocked)).ToList();

    // Allocated nodes that no tree's counter explains yet
    private int Unaccounted() => Allocated() - _d.trees.Sum(t => Pts(t.id));

    private bool FromPanel(string id) => Settings.UseGameCount && Settings.Seen.ContainsKey(id);
    private bool FromGame(string id) => FromPanel(id) || (id == "core" && Settings.UseGameCount && Allocated() > 0);

    // Reads the "6/75" style counters and the unspent point count off the Atlas tree panel while it is open
    private void ScanPanel()
    {
        var panel = GameController.IngameState.IngameUi.AtlasTreePanel;
        if (panel == null || !(panel.IsVisibleLocal || panel.IsVisible)) return;
        var texts = new List<string>();
        int visited = 0;
        void Walk(Element e, int d)
        {
            if (e == null || d > MaxPanelDepth || visited >= MaxPanelElements) return;
            visited++;
            var text = e.Text;
            if (!string.IsNullOrWhiteSpace(text)) texts.Add(text.Trim());
            var kids = e.Children;
            if (kids != null) foreach (var k in kids) Walk(k, d + 1);
        }
        Walk(panel, 0);
        for (int i = 0; i < texts.Count; i++)
        {
            var m = Regex.Match(texts[i], @"^(\d+)\s*/\s*(\d+)$");
            if (m.Success && int.TryParse(m.Groups[1].Value, out var have) && int.TryParse(m.Groups[2].Value, out var max) && have <= max)
            {
                var id = TreeForMax(max, texts);
                if (id != null) Settings.Seen[id] = have;
            }
            if (texts[i].StartsWith("Skill Points", StringComparison.OrdinalIgnoreCase) && i + 1 < texts.Count && int.TryParse(texts[i + 1], out var u))
                Settings.Unspent = u;
        }
    }

    // Roadmap and money steps that are finished once all of these Fortress stops are
    private static readonly Dictionary<string, string[]> QuestSteps = new()
    {
        ["p2a"] = ["The Burning Monolith"],
        ["p2b"] = ["Western Enigma Chamber", "Eastern Enigma Chamber"],
        ["p2c"] = ["The Burning Monolith"],
        ["p2d"] = ["The Matriarch Halls", "The Patriarch Halls"],
        ["p2f"] = ["The Origin Tower"],
    };

    // ExileMaps knows which Fortress stops are finished. No points are added here: those are read from the game.
    private void TickQuestSteps()
    {
        var done = GameController.PluginBridge.GetMethod<Func<string[]>>("ExileMaps.GetQuestStopsDone")?.Invoke();
        if (done == null) return;
        foreach (var (step, stops) in QuestSteps)
            if (stops.All(x => done.Contains(x, StringComparer.OrdinalIgnoreCase))) Settings.Done.Add(step);
        var stats = GameController.Player?.Stats;
        if (stats != null && stats.TryGetValue(GameStat.FireDamageResistancePct, out int fire) && fire >= FireCap) Settings.Done.Add("cash1");
    }

    private const int FireCap = 75;

    private string _masterTextSaved = "";

    // Ticks off a Master's steps from the points shown in their window. Each step gives one point.
    private void ScanMasters()
    {
        var ui = GameController.IngameState.IngameUi;
        if (ui.WorldMap?.AtlasPanel?.IsVisible != true && ui.AtlasTreePanel?.IsVisible != true) return;
        var texts = MasterReader.Texts(ui, GameController.Window.GetWindowRectangleTimeCache.Height);
        if (MasterText.BeastsDone(texts) is { } beasts && beasts > Earned("Hilda")) TickMaster("Hilda", beasts);
        if (MasterText.Read(texts) is not { } found) { SaveUnreadMaster(texts); return; }
        TickMaster(found.Name, found.Earned);
        if (Settings.MasterLeft.TryGetValue(found.Name, out var left) && left == found.Left) return;
        Settings.MasterLeft[found.Name] = found.Left;
        // Kept so the options you've taken can be ticked off too, once it's known how a lit one looks
        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllLines(Path.Combine(ConfigDirectory, $"master_pictures_{found.Name}.txt"), MasterReader.Pictures(ui));
    }

    private void TickMaster(string name, int earned)
    {
        var master = _d.masters.FirstOrDefault(m => m.name == name);
        if (master == null) return;
        if (Settings.MasterPoints.GetValueOrDefault(name, -1) != earned) LogMessage($"EndgameHelper: {name} has {earned} points");
        Settings.MasterPoints[name] = earned;
        foreach (var step in master.steps.Take(earned)) Settings.Done.Add(step.id);
    }

    // When a window mentions a Master but can't be read, its text is kept so the reader can be fixed
    private void SaveUnreadMaster(List<string> texts)
    {
        var all = string.Join(Environment.NewLine, texts);
        if (all == _masterTextSaved || !_d.masters.Any(m => all.Contains(m.name, StringComparison.OrdinalIgnoreCase))) return;
        _masterTextSaved = all;
        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(Path.Combine(ConfigDirectory, "master_window.txt"), all);
    }

    private int Earned(string master) => _d.masters.First(m => m.name == master).steps.Count(s => Settings.Done.Contains(s.id));

    private void MasterAdvice()
    {
        var goal = MasterText.Next(_d.masterPlan, Earned);
        foreach (var m in _d.masters.Where(m => Settings.MasterLeft.GetValueOrDefault(m.name) > 0))
        {
            Section($"{m.name.ToUpperInvariant()}: {Settings.MasterLeft[m.name]} POINT{(Settings.MasterLeft[m.name] == 1 ? "" : "S")} TO PLACE");
            int placed = Math.Max(0, Settings.MasterPoints.GetValueOrDefault(m.name) - Settings.MasterLeft[m.name]);
            if (placed < m.picks.Count) Text(Gold, "Suggested: " + m.picks[placed], 430f);
        }
        Section("NEXT MASTER");
        if (goal == null) Text(Green, "All Masters finished.");
        else
        {
            var master = _d.masters.First(m => m.name == goal.master);
            Text(Gold, $"{goal.master}: {master.steps.First(s => !Settings.Done.Contains(s.id)).t}");
            Text(TextDim, goal.why, 430f);
        }
        var active = _d.masters.OrderByDescending(m => Earned(m.name)).First(); // ties keep the listed order
        if (Earned(active.name) == 0) return;
        Text(TextOn, $"Use now: {active.name}" + (active.name != "Doryani" && Earned("Doryani") > 0 ? ". Switch to Doryani for a new tier or a hard boss (extra revive)." : "."), 430f);
    }

    // Trees are told apart by their size (from atlas.json). When two share a size, exactly one must be named on screen.
    private string TreeForMax(int max, List<string> texts)
    {
        var fits = _d.trees.Where(t => t.max == max).ToList();
        if (fits.Count > 1) fits = fits.Where(t => t.name.Split(" / ").Append(t.id).Any(n => texts.Any(x => x.Contains(n, StringComparison.OrdinalIgnoreCase)))).ToList();
        return fits.Count == 1 ? fits[0].id : null;
    }

    private int Pts(string id)
    {
        if (FromPanel(id)) return Settings.Seen[id];
        if (FromGame(id)) return Math.Min(Allocated(), 75);
        return Settings.Points.TryGetValue(id, out var v) ? v : 0;
    }

    private void Add(string id, int n, string why)
    {
        var tree = _d.trees.First(t => t.id == id);
        // Trees read from the game only change once the points are spent there, so just log those
        if (!FromGame(id)) Settings.Points[id] = Math.Clamp(Pts(id) + n, 0, tree.max);
        if (why != null)
        {
            Settings.Log.Insert(0, $"{DateTime.Now:HH:mm}  {tree.name} {(n > 0 ? "+" : "")}{n}: {why}");
            if (Settings.Log.Count > 8) Settings.Log.RemoveAt(8);
        }
    }

    // Auto tracking: pinnacle / Arbiter kills, and a hint when a Precursor Relay is nearby
    public override void Tick()
    {
        if (_d == null) return;
        if (DateTime.Now >= _nextPanel)
        {
            _nextPanel = DateTime.Now.AddSeconds(1);
            try { ScanPanel(); } catch { /* panel not ready */ }
            try { ScanMasters(); } catch { /* the Atlas is still opening */ }
            try { TickQuestSteps(); } catch { /* ExileMaps is off or still loading */ }
            if (!Settings.AtlasUnlocked && SeesAtlas()) Settings.AtlasUnlocked = true;
        }
        if (DateTime.Now < _nextScan) return;
        _nextScan = DateTime.Now.AddMilliseconds(500);
        _relay = null;
        if (Pts("core") >= 75) Settings.Done.Add("p2h");
        try
        {
            // Keyed by map instance, so going to town and back doesn't count the same corpse twice
            uint area = GameController.Area.CurrentArea.Hash;
            foreach (var e in GameController.EntityListWrapper.ValidEntitiesByType[EntityType.Monster])
            {
                if (!Settings.AutoTrack || e.Rarity != MonsterRarity.Unique || e.IsAlive || _counted.Contains((area, e.Id))) continue;
                var name = (e.RenderName ?? "").ToLower();
                foreach (var p in _d.pinnacles)
                {
                    if (!name.Contains(p.Key)) continue;
                    _counted.Add((area, e.Id));
                    Add((string)p.Value[0], Convert.ToInt32(p.Value[1]), $"{e.RenderName} killed (auto)");
                }
            }
            foreach (var e in GameController.EntityListWrapper.ValidEntitiesByType[EntityType.MiscellaneousObjects])
                if (e.Path != null && e.Path.Contains("Relay", StringComparison.OrdinalIgnoreCase)) { _relay = e.Pos; break; }
        }
        catch { /* entity lists can be unavailable while loading */ }
    }

    public override void Render()
    {
        if (_d == null) return;
        if (Settings.RelayLabels && _relay.HasValue)
        {
            var s = GameController.IngameState.Camera.WorldToScreen(_relay.Value);
            using (TextSize.Use(Graphics, Settings.TextSizes.RelayLabel)) Graphics.DrawText("Precursor Relay: activate for +1 core point", s, Color.Gold);
        }
        DrawRoute();
        DrawCraftAdvice();
        if (Settings.ShowPanel && InEndgameHub() && !StashOpen() && !(Settings.HideWithWindows && PanelGuard.GameWindowOpen(GameController)) && !HiddenByHover()) DrawPanel();
    }

    // Only your hideout (once you have the Atlas) and the endgame town. Never in maps or the campaign.
    private bool InEndgameHub()
    {
        var area = GameController.Area?.CurrentArea;
        if (area == null || GameController.IsLoading) return false;
        return area.IsHideout ? Settings.AtlasUnlocked : string.Equals(area.Area?.Id, EndgameTown, StringComparison.OrdinalIgnoreCase);
    }

    private HashSet<int> AtlasNodes() => GameController.IngameState.ServerData.AtlasPassiveSkillIds.Select(x => (int)x).ToHashSet();

    private RouteNode NextRouteNode()
    {
        try { return _d.route == null ? null : AtlasRoute.Upcoming(_d.route, AtlasNodes(), 1).FirstOrDefault(); }
        catch { return null; }
    }

    private void DrawRoute()
    {
        if (GameController.IsLoading) return;
        try
        {
            AtlasRoute.Draw(Graphics, GameController.IngameState.IngameUi.AtlasTreePanel, _d.route, AtlasNodes(), Settings.Route);
            AtlasRoute.DrawPicks(Graphics, GameController.IngameState.IngameUi.AtlasTreePanel, _d.picks, Settings.Route);
        }
        catch { /* the tree is still opening */ }
    }

    private void DrawCraftAdvice()
    {
        try
        {
            _essences.Draw(Settings.Essences);
            _bagCheck.Draw(Settings.BagCheck);
            _craftButton.Draw(Settings.CraftButton, _bagCheck.Place);
            _crafting.Draw(Settings.Craft);
        }
        catch (Exception e)
        {
            // The item can vanish mid-read. Logged at most once a minute so a real fault still shows up.
            if (DateTime.Now < _craftErrorAt) return;
            _craftErrorAt = DateTime.Now.AddMinutes(1);
            LogError($"EndgameHelper craft advice: {e.Message}");
        }
    }

    private bool StashOpen()
    {
        if (!Settings.HideWithStash) return false;
        var ui = GameController.IngameState.IngameUi;
        return ui.StashElement?.IsVisible == true || ui.GuildStashElement?.IsVisible == true;
    }

    private Vector2 _panelPos, _panelSize;
    private float _headerBottom; // screen height where the title and buttons end

    // Gets out of the way while the cursor is over the text. The title and tabs stay usable, and holding Ctrl keeps all of it.
    private bool HiddenByHover()
    {
        if (!Settings.HideOnHover || Input.GetKeyState(Keys.ControlKey)) return false;
        return OverText(ImGui.GetIO().MousePos);
    }

    private bool OverText(Vector2 mouse) =>
        mouse.X >= _panelPos.X && mouse.X <= _panelPos.X + _panelSize.X && mouse.Y > _headerBottom && mouse.Y <= _panelPos.Y + _panelSize.Y;

    //~~~~~| STYLE |~~~~~
    private static uint U32(Vector4 c, float shade = 1f) => ImGui.ColorConvertFloat4ToU32(new Vector4(c.X * shade, c.Y * shade, c.Z * shade, c.W));

    private static PanelTextSizes _sizes = new(); // the current settings, refreshed before each draw

    private static void Text(Vector4 c, string s, float wrap = 420f)
    {
        float size = c == TextDim ? _sizes.Hints : _sizes.Steps;
        TextSize.Push(size);
        ImGui.PushStyleColor(ImGuiCol.Text, c);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + TextSize.Width(wrap, _sizes.Steps));
        ImGui.TextUnformatted(s);
        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
        TextSize.Pop();
    }

    private static bool Pill(string label, bool on, string id = null)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, on ? new Vector4(0.30f, 0.22f, 0.62f, 1f) : TitleBg);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Accent);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 7f);
        TextSize.Push(_sizes.Buttons);
        bool c = ImGui.Button(id == null ? label : $"{label}##{id}");
        TextSize.Pop();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(2);
        return c;
    }

    private static void Bar(float frac, float width, Vector4 color)
    {
        var p = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(p + new Vector2(0f, 6f), p + new Vector2(width, 11f), U32(TitleBg), 3f);
        draw.AddRectFilled(p + new Vector2(0f, 6f), p + new Vector2(width * Math.Clamp(frac, 0f, 1f), 11f), U32(color), 3f);
        ImGui.Dummy(new Vector2(width, 16f));
    }

    private static void Section(string s) { ImGui.Dummy(new Vector2(1f, 4f)); TextSize.Push(_sizes.Headings); ImGui.TextColored(Heading, s); TextSize.Pop(); }

    private void TreeRow(Tree t, bool detail)
    {
        int v = Pts(t.id);
        bool full = v >= t.max;
        Text(full ? Green : TextOn, $"{t.name}   {v}/{t.max}{(FromPanel(t.id) ? "  (from Atlas panel)" : FromGame(t.id) ? "  (from node count)" : "")}", 300f);
        if (!FromGame(t.id))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton($"-##{t.id}")) Add(t.id, -1, null);
            ImGui.SameLine();
            if (ImGui.SmallButton($"+##{t.id}")) Add(t.id, 1, "manual");
        }
        if (detail && !FromGame(t.id))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton($"+2 book##{t.id}")) Add(t.id, 2, "Book of Knowledge");
            ImGui.SameLine();
            if (ImGui.SmallButton($"+3 boss##{t.id}")) Add(t.id, 3, "pinnacle kill");
        }
        Bar(v / (float)t.max, TextSize.Width(360f, _sizes.Steps), full ? Green : Accent);
        if (detail)
        {
            Text(TextDim, $"Maps near: {t.hub}");
            Text(TextDim, $"Boss: {t.boss}");
            Text(TextDim, t.note);
            ImGui.Dummy(new Vector2(1f, 4f));
        }
    }

    private RStep NextStep() => _d.phases.SelectMany(Steps).FirstOrDefault(s => !Settings.Done.Contains(s.id));

    private void DrawPanel()
    {
        _sizes = Settings.TextSizes;
        _colors = Settings.Colors;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, _colors.Background);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, TickBox);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Accent);
        ImGui.PushStyleColor(ImGuiCol.Button, TitleBg);
        // Bigger text makes a taller panel, so keep it on the screen and let it scroll when it can't fit
        var screen = ImGui.GetIO().DisplaySize;
        if (_panelSize.Y > 0 && _panelPos.Y + _panelSize.Y > screen.Y) ImGui.SetNextWindowPos(new Vector2(_panelPos.X, Math.Max(0f, screen.Y - _panelSize.Y)));
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(screen.X, screen.Y * MaxPanelHeight));
        TextSize.Push(_sizes.Steps); // tick boxes and small buttons match the steps
        if (ImGui.Begin("##AtlasGuide", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize))
        {
            _panelPos = ImGui.GetWindowPos();
            _panelSize = ImGui.GetWindowSize();
            TextSize.Push(_sizes.Buttons);
            ImGui.TextColored(TextOn, "EndgameHelper  -  Endgame progression (1.0)");
            TextSize.Pop();
            if (Settings.HideOnHover) Text(TextDim, "Hides when you point at the text. Hold Ctrl to tick boxes.");
            int shown = 0;
            for (int i = 0; i < Tabs.Length; i++)
            {
                if (Settings.HiddenTabs.Contains(Tabs[i])) continue;
                if (shown > 0 && shown % TabsPerRow != 0) ImGui.SameLine();
                shown++;
                if (Pill(Tabs[i], Settings.Tab == i, "tab" + i)) Settings.Tab = i;
            }
            if (shown % TabsPerRow != 0) ImGui.SameLine();
            if (Pill(Settings.ShowMore ? "Less" : "More", Settings.ShowMore, "more")) Settings.ShowMore = !Settings.ShowMore;
            _headerBottom = ImGui.GetCursorScreenPos().Y;
            ImGui.Separator();
            switch (Settings.Tab)
            {
                case 0: Overview(); break;
                case 1: Roadmap(); break;
                case 2: CoreTree(); break;
                case 3: Mechanics(); break;
                case 4: Masters(); break;
                case 6: Money(); break;
                default: Info(); break;
            }
        }
        ImGui.End();
        TextSize.Pop();
        ImGui.PopStyleColor(4);
    }

    private void Overview()
    {
        Section("NEXT UP");
        var next = NextStep();
        if (next != null)
        {
            Text(Gold, next.t);
            Text(TextDim, next.h);
            if (!string.IsNullOrEmpty(next.pl)) Text(TextDim, "Helpful plugins: " + next.pl);
            if (ImGui.SmallButton("Mark done##next")) Mark(next, true);
        }
        else Text(Green, "Roadmap complete.");

        if (Following is { } farm)
        {
            Section("FARMING: " + farm.name.ToUpperInvariant());
            var todo = farm.setup.Where((_, i) => !Settings.Done.Contains(farm.StepId(i))).FirstOrDefault();
            Text(Gold, todo ?? farm.loop.FirstOrDefault() ?? "");
        }

        var earn = _money.steps.FirstOrDefault(s => !MoneyPlan.IsDone(s, Settings.Done, Pts));
        if (earn != null) { Section("NEXT FOR MONEY"); Text(Gold, earn.t); Text(TextDim, "Full plan and what to sell: Money tab."); }

        int core = Pts("core");
        var node = _d.order.FirstOrDefault(o => Convert.ToInt32(o[1]) > core);
        Section("NEXT CORE NODE");
        var step = NextRouteNode();
        if (step != null) { Text(Gold, step.name); Text(TextDim, step.why + ". Open your Atlas tree to see it circled."); }
        else if (node != null) { Text(TextOn, $"{node[0]}  (at {node[1]} points)"); Text(TextDim, (string)node[2]); }
        else Text(TextOn, core >= 75 ? "Core tree full. Pick one mechanic." : "Top of the priority list reached. Fill the rest in any order.");

        MasterAdvice();

        Section("POINTS");
        foreach (var t in _d.trees) TreeRow(t, false);
        if (Settings.Unspent >= 0) Text(Settings.Unspent > 0 ? Gold : TextDim, $"Unspent Atlas points: {Settings.Unspent} (last seen)");
        int missing = Unaccounted();
        if (missing > 0) Text(TextDim, $"{missing} allocated nodes aren't counted above. Open each tree once so I can read it. Ritual and Temple look alike to me, so set those with + and -.");

        if (Settings.Log.Count > 0)
        {
            Section("RECENT");
            foreach (var l in Settings.Log.Take(5)) Text(TextDim, l);
        }
    }

    private void Mark(RStep s, bool done)
    {
        if (done) Settings.Done.Add(s.id); else Settings.Done.Remove(s.id);
        if (s.pts != null && done) Add(s.pts[0], Convert.ToInt32(s.pts[1]), $"{s.t} (checklist)");
        if (s.pts != null && !done) Add(s.pts[0], -Convert.ToInt32(s.pts[1]), null);
    }

    private void Roadmap()
    {
        var next = NextStep();
        foreach (var ph in _d.phases)
        {
            var steps = Steps(ph);
            if (steps.Count == 0) continue;
            int done = steps.Count(s => Settings.Done.Contains(s.id));
            Section($"{ph.name}   {done}/{steps.Count}");
            foreach (var s in steps)
            {
                bool on = Settings.Done.Contains(s.id);
                if (ImGui.Checkbox($"##{s.id}", ref on)) Mark(s, on);
                ImGui.SameLine();
                Text(on ? TextDim : TextOn, s.t, 380f);
                if (!on && (Settings.ShowMore || s == next)) { Text(TextDim, "    " + s.h, 400f); if (!string.IsNullOrEmpty(s.pl)) Text(TextDim, "    Plugins: " + s.pl, 400f); }
            }
        }
        Text(TextDim, "Ticking a step with a point reward adds it to the matching tree.");
    }

    private void CoreTree()
    {
        int core = Pts("core");
        Section("NODE ORDER");
        foreach (var o in _d.order)
        {
            bool reached = core >= Convert.ToInt32(o[1]);
            Text(reached ? Green : TextOn, $"{(reached ? "[x]" : "[ ]")} {o[0]}  - {o[1]} pts total");
            if (!reached) Text(TextDim, "      " + (string)o[2], 400f);
        }
        Section("STARTING PATHS (pick what your build handles)");
        foreach (var p in _d.paths) Text(TextOn, $"{p[0]}: {p[1]} -> {p[2]}.  Good if {p[3]}", 430f);
        Section("CHOICE NODES (switch any time)");
        foreach (var c in _d.choices) { Text(TextOn, $"{c[0]}: safe pick {c[2]}"); Text(TextDim, "    " + (string)c[1], 400f); }
    }

    private void Mechanics()
    {
        int shown = 0;
        foreach (var each in _strategies.All)
        {
            if (shown > 0 && shown % StrategiesPerRow != 0) ImGui.SameLine();
            shown++;
            bool on = each.id == Settings.Mechanic;
            if (Pill(each.name, on, "mech" + each.id)) Settings.Mechanic = on ? null : each.id;
        }
        _headerBottom = ImGui.GetCursorScreenPos().Y; // these buttons stay usable too
        if (Following is { } s) StrategyGuide(s);
        else Text(Gold, "Pick one above. Best now: Expedition or Abyss.", 430f);
        Section(Following == null ? "POINTS" : "TREE");
        foreach (var t in _d.trees.Where(t => t.id != "core" && (Following == null || Following.tree == t.id))) TreeRow(t, Settings.ShowMore);
    }

    private const int StrategiesPerRow = 4, ShortSellList = 3;

    // Short: the next step, what to do in each map and the best things to sell. The rest is behind More.
    private void StrategyGuide(Strategy s)
    {
        bool more = Settings.ShowMore;
        Text(Green, $"{s.name}: {s.rating}", 430f);
        if (more) { Text(TextDim, $"Needs: {s.needs}", 430f); Text(TextDim, $"Cost: {s.cost}", 430f); }

        int next = s.setup.FindIndex(x => !Settings.Done.Contains($"mech:{s.id}:{x}"));
        if (more ? s.setup.Count > 0 : next >= 0) Section(more ? "DO ONCE" : $"DO NEXT  ({next + 1} of {s.setup.Count})");
        for (int i = 0; i < s.setup.Count; i++)
        {
            if (!more && i != next) continue;
            bool on = Settings.Done.Contains(s.StepId(i));
            if (ImGui.Checkbox($"##{s.StepId(i)}", ref on)) { if (on) Settings.Done.Add(s.StepId(i)); else Settings.Done.Remove(s.StepId(i)); }
            ImGui.SameLine();
            Text(i == next ? Gold : on ? TextDim : TextOn, s.setup[i], 400f);
        }

        if (s.loop.Count > 0) Section("EVERY MAP");
        for (int i = 0; i < s.loop.Count; i++) Text(TextOn, $"{i + 1}. {s.loop[i]}", 430f);
        if (s.sell.Count > 0)
        {
            Section("SELL");
            foreach (var name in s.sell.OrderByDescending(n => _prices.InExalts(n) ?? 0).Take(more ? s.sell.Count : ShortSellList))
            {
                var trend = _prices.Trend(name);
                bool falling = trend.StartsWith("SELL", StringComparison.Ordinal);
                Text(falling ? Gold : TextOn, $"{Priced(name)}{(trend.Length == 0 ? "" : falling ? "  sell now" : "  hold")}", 430f);
            }
        }
        if (!more) return;
        StrategyList("TABLETS", s.tablets);
        StrategyList("ATLAS TREE", s.atlas);
        StrategyList("AVOID", s.avoid);
        if (!string.IsNullOrEmpty(s.source)) Text(TextDim, "From: " + s.source, 430f);
    }

    private static void StrategyList(string title, List<string> lines)
    {
        if (lines == null || lines.Count == 0) return;
        Section(title);
        foreach (var line in lines) Text(TextOn, "- " + line, 430f);
    }

    private int _master;

    private void Masters()
    {
        MasterAdvice();
        for (int i = 0; i < _d.masters.Count; i++)
        {
            if (i > 0) ImGui.SameLine();
            var each = _d.masters[i];
            if (Pill($"{each.name} {each.steps.Count(x => Settings.Done.Contains(x.id))}/{each.steps.Count}", _master == i, "master" + i)) _master = i;
        }
        _headerBottom = ImGui.GetCursorScreenPos().Y; // these buttons stay usable too
        var m = _d.masters[_master];
        Text(TextDim, "Find them: " + m.where, 430f);
        Text(TextDim, "Best for: " + m.best, 430f);
        Section("STEPS (1 point each)");
        Text(TextDim, "These tick themselves when you open this Master's window on the Atlas.", 430f);
        bool nextShown = false;
        foreach (var step in m.steps)
        {
            bool on = Settings.Done.Contains(step.id);
            if (ImGui.Checkbox($"##{step.id}", ref on)) { if (on) Settings.Done.Add(step.id); else Settings.Done.Remove(step.id); }
            ImGui.SameLine();
            Text(on ? TextDim : nextShown ? TextOn : Gold, step.t, 400f);
            if (on) continue;
            if (Settings.ShowMore || !nextShown) Text(TextDim, "    " + step.h, 420f);
            nextShown = true;
        }
        Section("GOOD PICKS");
        foreach (var pick in m.picks) Text(TextOn, "- " + pick, 430f);
        if (!Settings.ShowMore) return;
        Section("HOW MASTERS WORK");
        foreach (var rule in _d.masterRules) Text(TextDim, "- " + rule, 430f);
    }

    private string Priced(string name)
    {
        if (_prices.InExalts(name) is not { } ex) return $"{name} (no price)";
        return _prices.InExalts("Divine Orb") is > 0 and var divine && ex >= divine ? $"{name} {ex / divine:0.#} div" : $"{name} {ex:0.#} ex";
    }

    private int LeagueDay() => _prices.LeagueDay() ?? _money.Day(DateTime.UtcNow);

    private void Money()
    {
        int day = LeagueDay();
        var phase = _money.Phase(day);
        Section($"LEAGUE DAY {day}{(phase == null ? "" : "  -  " + phase.name)}");
        if (phase != null) Text(Gold, phase.tip, 430f);

        Section("SELL OR HOLD TODAY, FROM PAST LEAGUES");
        bool any = MoneyList("SELL", "Sell now", Gold) | MoneyList("HOLD", "Hold", TextOn);
        if (!any) Text(TextDim, "Still downloading past prices. The first time takes a few minutes, and it needs NinjaPricer switched on.", 430f);
        Section("STEPS, IN ORDER");
        bool nextShown = false;
        foreach (var step in _money.steps)
        {
            bool done = MoneyPlan.IsDone(step, Settings.Done, Pts), on = done;
            if (ImGui.Checkbox($"##{step.id}", ref on)) { if (on) Settings.Done.Add(step.id); else Settings.Done.Remove(step.id); }
            ImGui.SameLine();
            Text(done ? TextDim : nextShown ? TextOn : Gold, step.t, 400f);
            if (done) continue;
            nextShown = true;
            Text(TextDim, "    " + step.h, 420f);
            if (step.prices != null) Text(TextDim, "    Now: " + string.Join(", ", step.prices.Select(Priced)), 420f);
        }
        Text(TextDim, "Live prices and past leagues both come from poe.ninja. Past leagues are a guide, not a promise.", 430f);
    }

    private bool MoneyList(string verdict, string title, Vector4 color)
    {
        var names = _money.watch.Where(n => _prices.Trend(n).StartsWith(verdict + "|", StringComparison.Ordinal)).ToList();
        if (names.Count == 0) return false;
        Text(color, title + ":", 430f);
        Text(TextDim, "    " + string.Join(", ", names.Select(Priced)), 420f);
        return true;
    }

    private void Info()
    {
        Section("WHERE POINTS COME FROM");
        foreach (var s in _d.sources) Text(TextOn, $"{s[0]}: {s[1]}  ({s[2]})", 430f);
        Section("TIPS");
        foreach (var t in _d.tips) Text(TextDim, "- " + t, 430f);
        Section("AUTO TRACKING");
        Text(TextDim, "Open your Atlas tree and the plugin reads each tree's counter (like 6/75) and your unspent points. Without that the core tree falls back to the node count. Arbiter of Ash/Divinity, Xesht, The Bodach and Tangmazu kills are counted automatically. Mechanic trees otherwise use the + buttons or the Roadmap ticks.", 430f);
    }

    //~~~~~| SETTINGS |~~~~~
    public override void DrawSettings()
    {
        ImGui.PushStyleColor(ImGuiCol.FrameBg, TitleBg);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Accent);
        bool a = Settings.ShowPanel, b = Settings.AutoTrack, c = Settings.RelayLabels, h = Settings.HideOnHover, g = Settings.UseGameCount;
        if (ImGui.Checkbox("Read core tree progress from the game", ref g)) Settings.UseGameCount = g;
        if (ImGui.Checkbox("Show guide panel", ref a)) Settings.ShowPanel = a;
        bool more = Settings.ShowMore;
        if (ImGui.Checkbox("Show the long version of the guide", ref more)) Settings.ShowMore = more;
        if (ImGui.Checkbox("Auto-count pinnacle and Arbiter kills", ref b)) Settings.AutoTrack = b;
        if (ImGui.Checkbox("Hide the panel while the cursor is over its text (hold Ctrl to keep it)", ref h)) Settings.HideOnHover = h;
        bool st = Settings.HideWithStash;
        if (ImGui.Checkbox("Hide the panel while your stash is open", ref st)) Settings.HideWithStash = st;
        bool win = Settings.HideWithWindows;
        if (ImGui.Checkbox("Hide the panel while a game window is open (inventory, Atlas, passive tree...)", ref win)) Settings.HideWithWindows = win;
        if (ImGui.Checkbox("Label Precursor Relays in maps", ref c)) Settings.RelayLabels = c;
        var sizes = _sizes = Settings.TextSizes;
        Section("TEXT SIZES");
        sizes.Buttons = TextSize.Slider("Panel title and tabs", sizes.Buttons);
        sizes.Headings = TextSize.Slider("Panel headings", sizes.Headings);
        sizes.Steps = TextSize.Slider("Panel steps", sizes.Steps);
        sizes.Hints = TextSize.Slider("Panel grey hints", sizes.Hints);
        sizes.RelayLabel = TextSize.Slider("Precursor Relay label", sizes.RelayLabel);
        Section("TABS TO SHOW");
        for (int i = 0; i < Tabs.Length; i++)
        {
            bool on = !Settings.HiddenTabs.Contains(Tabs[i]);
            if (i > 0 && i != TabsPerRow) ImGui.SameLine();
            if (ImGui.Checkbox(Tabs[i], ref on)) { if (on) Settings.HiddenTabs.Remove(Tabs[i]); else Settings.HiddenTabs.Add(Tabs[i]); }
        }
        Section("COLOURS");
        var colors = _colors = Settings.Colors;
        colors.Heading = ColorBox("Headings", colors.Heading);
        colors.Text = ColorBox("Text", colors.Text);
        colors.Hint = ColorBox("Hints", colors.Hint);
        colors.Next = ColorBox("Next step", colors.Next);
        colors.Background = ColorBox("Background", colors.Background);
        Section("YOUR OWN STRATEGIES");
        Text(TextDim, "Change any strategy, or add one. * marks yours. Removing your version of a built-in one brings the original back.", 600f);
        _editor.Draw();
        Section("YOUR OWN GUIDE FILES");
        Text(TextDim, "Makes copies of every step, tip, Atlas pick, price rule and money step for you to edit in Notepad. Once a copy exists it's used instead of mine, so you won't get my updates to that file until you delete it.", 600f);
        if (Pill("Make copies to edit", false, "owncopy")) Report(() => { CopyForEditing(); _message = "Copies are in config\\AtlasGuide. Edit them, then press Reload."; });
        ImGui.SameLine();
        if (Pill("Open the folder", false, "ownopen")) Report(() => { Directory.CreateDirectory(ConfigDirectory); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ConfigDirectory) { UseShellExecute = true }); });
        ImGui.SameLine();
        if (Pill("Reload", false, "ownload")) Report(() => { LoadData(); _crafting = new CraftAdvisor(GameController, Graphics, LoadOwn<CraftData>("craft.json"), _prices, LeagueDay); _essences = new EssenceLabels(GameController, Graphics, LoadOwn<EssenceData>("essences.json"), _prices.InExalts, m => LogMessage(m)); _message = "Reloaded."; });
        if (_message != "") Text(Gold, _message, 600f);
        Section("ATLAS TREE ROUTE");
        AtlasRoute.DrawSettings(Settings.Route);
        Section("HOVER ADVICE");
        CraftAdvisor.DrawSettings(Settings.Craft);
        Section("BAG CHECK BUTTON");
        BagCheck.DrawSettings(Settings.BagCheck);
        Section("ESSENCE MONSTERS");
        EssenceLabels.DrawSettings(Settings.Essences);
        Section("CRAFT BUTTON");
        CraftButton.DrawSettings(Settings.CraftButton);
        if (Pill("Reset all progress", false, "reset")) { Settings.Points.Clear(); Settings.Done.Clear(); Settings.Log.Clear(); Settings.Seen.Clear(); Settings.Unspent = -1; Settings.AtlasUnlocked = false; }
        ImGui.Separator();
        Text(TextDim, "Open your Atlas tree, then press this so I can wire up exact point reading. It writes AtlasProbe.txt in the plugin folder.", 400f);
        if (Pill("Run Atlas probe", false, "probe")) Probe();
        if (Pill("Run probe 2 (node ids and panel text)", false, "probe2")) Probe2();
        if (_probeMsg != "") Text(TextDim, _probeMsg, 400f);
        ImGui.PopStyleColor(2);
    }

    private static Vector4 ColorBox(string label, Vector4 value)
    {
        ImGui.ColorEdit4(label + "##color", ref value);
        return value;
    }

    private void Report(Action act)
    {
        try { act(); }
        catch (Exception e) { _message = "That didn't work: " + e.Message; }
    }

    // Dumps the allocated node ids, the visible text of the Atlas tree panel, and any Atlas-related game file tables
    private void Probe2()
    {
        var sb = new StringBuilder();
        try
        {
            var ids = GameController.IngameState.ServerData.AtlasPassiveSkillIds;
            sb.AppendLine("AtlasPassiveSkillIds (" + ids.Count + "): " + string.Join(",", ids));
            var panel = GameController.IngameState.IngameUi.AtlasTreePanel;
            sb.AppendLine($"AtlasTreePanel visible={panel.IsVisible} children={panel.ChildCount}");
            int n = 0;
            void Walk(Element e, int d)
            {
                if (e == null || d > 8 || n > 800) return;
                n++;
                var t = e.Text;
                if (!string.IsNullOrWhiteSpace(t)) sb.AppendLine($"{new string(' ', d)}[{d}] {t.Replace("\n", " ")}");
                var kids = e.Children;
                if (kids != null) foreach (var k in kids) Walk(k, d + 1);
            }
            Walk(panel, 0);
            var files = GameController.Files;
            foreach (var m in files.GetType().GetProperties().Cast<System.Reflection.MemberInfo>().Concat(files.GetType().GetFields()))
                if (m.Name.Contains("Atlas", StringComparison.OrdinalIgnoreCase)) sb.AppendLine("Files." + m.Name);
            File.WriteAllText(Path.Combine(DirectoryFullName, "AtlasProbe2.txt"), sb.ToString());
            _probeMsg = "Saved AtlasProbe2.txt. Open the Atlas tree first for the best result, then send it to me.";
        }
        catch (Exception e) { _probeMsg = "Probe 2 failed: " + e.Message; }
    }

    private void Probe()
    {
        var sb = new StringBuilder();
        void Dump(string label, object obj, int depth)
        {
            if (obj == null || depth > 2) return;
            sb.AppendLine($"== {label} ({obj.GetType().FullName})");
            foreach (var p in obj.GetType().GetProperties())
            {
                try
                {
                    bool atlas = p.Name.Contains("Atlas", StringComparison.OrdinalIgnoreCase) || p.PropertyType.Name.Contains("Atlas", StringComparison.OrdinalIgnoreCase);
                    if (depth == 0 || atlas) sb.AppendLine($"  {p.Name} : {p.PropertyType.Name}");
                    if (!atlas || p.GetIndexParameters().Length > 0) continue;
                    var v = p.GetValue(obj);
                    sb.AppendLine($"    value = {(v is ICollection col ? "count " + col.Count : v)}");
                    if (v != null && !v.GetType().IsPrimitive && v is not string) Dump(label + "." + p.Name, v, depth + 1);
                }
                catch (Exception e) { sb.AppendLine($"    ({p.Name} failed: {e.GetType().Name})"); }
            }
        }
        try
        {
            Dump("ServerData", GameController.IngameState.ServerData, 0);
            Dump("IngameUi", GameController.IngameState.IngameUi, 0);
            Dump("Data", GameController.IngameState.Data, 0);
            File.WriteAllText(Path.Combine(DirectoryFullName, "AtlasProbe.txt"), sb.ToString());
            _probeMsg = "Saved AtlasProbe.txt. Send it to me.";
        }
        catch (Exception e) { _probeMsg = "Probe failed: " + e.Message; }
    }
}
