using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.MemoryObjects;

namespace AtlasGuide;

/// <summary>Which Master to work on, and what to say about it.</summary>
public class MasterGoal { public string master, why; public int points; }

/// <summary>Understands the text of a Master's window. No game access, so it can be tested on its own.</summary>
public static class MasterText
{
    private static readonly Regex Title = new(@"\b(Hilda|Doryani|Jado)\W{0,2}s\s+(Hunting|Science|Spycraft)\b", RegexOptions.IgnoreCase);
    // "Points: 0 (2)" is 0 left to place and 2 earned
    private static readonly Regex Points = new(@"Points\s*:?\s*(\d+)\s*\(\s*(\d+)\s*\)", RegexOptions.IgnoreCase);

    /// <summary>The Master's name, how many points are earned and how many are left to place, or null when the text isn't a Master's window.</summary>
    public static (string Name, int Earned, int Left)? Read(IEnumerable<string> texts)
    {
        var plain = Regex.Replace(string.Join(" ", texts), @"<[^>]*>|[{}]", ""); // the game's colour codes
        var all = Regex.Replace(plain, @"\s+", " ");
        var points = Points.Match(all);
        // The quest log on the same screen also names the Masters, so only the title just above the points counts
        var title = points.Success ? Title.Matches(all).LastOrDefault(t => t.Index < points.Index && points.Index - t.Index < TitleReach) : null;
        if (title == null) return null;
        var name = title.Groups[1].Value;
        return (char.ToUpperInvariant(name[0]) + name[1..].ToLowerInvariant(), int.Parse(points.Groups[2].Value), int.Parse(points.Groups[1].Value));
    }

    private const int TitleReach = 300; // letters between the title and the points
    private static readonly Regex Beast = new(@"\b(first|second|third|fourth|last|final)\s+Great\s+Beast", RegexOptions.IgnoreCase);

    /// <summary>How many Great Beasts are done, going by the one the quest log asks for. Null when it isn't asking for one.</summary>
    public static int? BeastsDone(IEnumerable<string> texts) => Beast.Match(string.Join(" ", texts)) is { Success: true } m
        ? m.Groups[1].Value.ToLowerInvariant() switch { "first" => 0, "second" => 1, "third" => 2, _ => 3 } : null;

    public static MasterGoal Next(IEnumerable<MasterGoal> plan, Func<string, int> earned) => plan?.FirstOrDefault(g => earned(g.master) < g.points);
}

/// <summary>Finds a Master's window among the Atlas screens and collects its text.</summary>
public static class MasterReader
{
    private const float WindowShare = 0.4f;  // of the screen's height. Skips the maps, which are small
    private const int MaxDepth = 7, MaxElements = 2500, CrowdedFrom = 150; // an element with this many children holds the maps

    /// <summary>The pictures in the window, so it can be worked out which options are lit.</summary>
    public static List<string> Pictures(IngameUIElements ui)
    {
        var found = new List<string>();
        int visited = 0;
        void Walk(Element e, int depth)
        {
            if (e == null || depth > MaxDepth + 2 || visited >= MaxElements || !e.IsVisible) return;
            visited++;
            var r = e.GetClientRect();
            if (!string.IsNullOrEmpty(e.TextureNameRaw)) found.Add($"{new string(' ', depth)}{e.TextureNameRaw} | {r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}");
            if (e.ChildCount is 0 or > CrowdedFrom) return;
            foreach (var kid in e.Children) Walk(kid, depth + 1);
        }
        Walk(ui.AtlasTreePanel, 0);
        return found;
    }

    public static List<string> Texts(IngameUIElements ui, float screenHeight)
    {
        var texts = new List<string>();
        int visited = 0;
        void Walk(Element e, int depth, bool inside)
        {
            if (e == null || depth > MaxDepth || visited >= MaxElements || !e.IsVisible) return;
            visited++;
            bool big = e.GetClientRect().Height >= screenHeight * WindowShare;
            if (!big && !inside) return;
            if (e.Text is { } text && !string.IsNullOrWhiteSpace(text)) texts.Add(text.Trim());
            if (e.ChildCount is 0 or > CrowdedFrom) return;
            foreach (var kid in e.Children) Walk(kid, depth + 1, big || inside);
        }
        Walk(ui.AtlasTreePanel, 0, false); // a Master's window opens over the Atlas tree
        Walk(ui.WorldMap, 0, false);
        foreach (var panel in ui.FullscreenPanels.Concat(ui.LargePanels)) Walk(panel, 0, false);
        return texts;
    }
}
