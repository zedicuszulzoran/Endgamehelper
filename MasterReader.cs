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

    /// <summary>The Master's name and how many points are earned, or null when the text isn't a Master's window.</summary>
    public static (string Name, int Earned)? Read(IEnumerable<string> texts)
    {
        var all = Regex.Replace(string.Join(" ", texts), @"\s+", " ");
        var points = Points.Match(all);
        // The quest log on the same screen also names the Masters, so only the title just above the points counts
        var title = points.Success ? Title.Matches(all).LastOrDefault(t => t.Index < points.Index && points.Index - t.Index < TitleReach) : null;
        if (title == null) return null;
        var name = title.Groups[1].Value;
        return (char.ToUpperInvariant(name[0]) + name[1..].ToLowerInvariant(), int.Parse(points.Groups[2].Value));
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
        Walk(ui.WorldMap, 0, false);
        foreach (var panel in ui.FullscreenPanels.Concat(ui.LargePanels)) Walk(panel, 0, false);
        return texts;
    }
}
