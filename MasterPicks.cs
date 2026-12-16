using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory;
using ExileCore2.Shared.Enums;
using Hexa.NET.ImGui;
using Graphics = ExileCore2.Graphics;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class MasterPickSettings
{
    public bool Show { get; set; } = true;
    public bool ShowBanner { get; set; } = true;
    public float WordSize { get; set; } = TextSize.Default;
    public float Thickness { get; set; } = 5f;
    public Vector4 Color { get; set; } = new(0.20f, 1f, 0.45f, 1f);
}

/// <summary>Draws a square around the Master options that suit what you're farming, numbered in the order to take them, and names the Master to use.</summary>
public class MasterPicks(GameController game, Graphics graphics, string folder)
{
    private const int MaxDepth = 12, MaxElements = 4000;
    private const float Smallest = 0.012f, Biggest = 0.09f; // an option's size, as a share of the screen's height
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(700);
    private static readonly Color Back = Color.FromArgb(225, 10, 10, 14);

    private List<(RectangleF Spot, int Order)> _spots = [];
    private string _open = "";
    private DateTime _refreshAt;
    private readonly HashSet<string> _saved = [];

    /// <param name="master">The Master that suits the chosen strategy.</param>
    /// <param name="picks">The options to take, best first.</param>
    public void Draw(MasterPickSettings settings, string master, IReadOnlyList<string> picks, string farming)
    {
        var ui = game.IngameState.IngameUi;
        bool visible = ui.AtlasTreePanel is { IsVisible: true } || ui.WorldMap is { IsVisible: true };
        if (!settings.Show || master == null || picks.Count == 0 || !visible) { _spots = []; _open = ""; return; }
        if (DateTime.Now >= _refreshAt) { _refreshAt = DateTime.Now + RefreshEvery; Find(picks); }
        if (_open == "") return;

        var color = AtlasRoute.Rgb(settings.Color);
        using var _ = TextSize.Use(graphics, settings.WordSize);
        foreach (var (spot, order) in _spots)
        {
            int edge = (int)settings.Thickness;
            graphics.DrawFrame(new RectangleF(spot.X - edge, spot.Y - edge, spot.Width + edge * 2, spot.Height + edge * 2), color, edge);
            graphics.DrawTextWithBackground(order.ToString(), new Vector2(spot.Left, spot.Top), color, FontAlign.Left, Back);
        }
        if (!settings.ShowBanner) return;
        bool right = string.Equals(_open, master, StringComparison.OrdinalIgnoreCase);
        var text = right ? $"{master} suits {farming}. Take: {string.Join(", then ", picks)}" : $"For {farming}, use {master} and not {_open}";
        graphics.DrawTextWithBackground(text, new Vector2(game.Window.GetWindowRectangleTimeCache.Width / 2, 12), right ? color : Color.Gold, FontAlign.Center, Back);
    }

    private void Find(IReadOnlyList<string> picks)
    {
        var ui = game.IngameState.IngameUi;
        float height = game.Window.GetWindowRectangleTimeCache.Height;
        _open = MasterText.Read(MasterReader.Texts(ui, height))?.Name ?? "";
        _spots = [];
        if (_open == "") return;
        int Order(string name) => name == null ? -1 : picks.ToList().FindIndex(p => name.Contains(p, StringComparison.OrdinalIgnoreCase));

        // Some Atlas screens are made of tree points, which know their own names
        foreach (var point in ui.AtlasTreePanel?.Passives ?? [])
            if (point is { IsVisible: true } && Order(point.PassiveSkill?.Name) is >= 0 and var at) _spots.Add((point.GetClientRect(), at + 1));
        if (_spots.Count > 0) return;

        // Otherwise go by each small picture's own text or tooltip
        var seen = new List<string>();
        int visited = 0;
        void Walk(Element e, int depth)
        {
            if (e == null || depth > MaxDepth || visited >= MaxElements || !e.IsVisible) return;
            visited++;
            var r = e.GetClientRect();
            if (r.Height >= height * Smallest && r.Height <= height * Biggest && r.Width >= r.Height * 0.6f && r.Width <= r.Height * 1.7f)
            {
                var words = e.Tooltip is { Address: not 0 } tip ? Words(tip) : e.Text ?? "";
                if (words.Length > 0) seen.Add($"{r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0} {e.TextureNameRaw} | {words}");
                if (Order(words) is >= 0 and var at && _spots.All(s => s.Order != at + 1)) _spots.Add((r, at + 1));
            }
            foreach (var kid in e.Children ?? []) Walk(kid, depth + 1);
        }
        Walk(ui.AtlasTreePanel, 0);
        foreach (var panel in ui.FullscreenPanels.Concat(ui.LargePanels)) Walk(panel, 0);
        if (_spots.Count == 0) Save(seen);
    }

    private static string Words(Element tip)
    {
        var words = new List<string>();
        void Walk(Element e, int depth)
        {
            if (e == null || depth > 5 || words.Count > 12) return;
            if (!string.IsNullOrWhiteSpace(e.Text)) words.Add(e.Text.Trim());
            foreach (var kid in e.Children ?? []) Walk(kid, depth + 1);
        }
        Walk(tip, 0);
        return string.Join(" / ", words);
    }

    // When no option could be found, what's on the screen is kept once for each Master, so this can be fixed
    private void Save(List<string> seen)
    {
        if (!_saved.Add(_open)) return;
        Directory.CreateDirectory(folder);
        File.WriteAllLines(Path.Combine(folder, $"master_options_{_open}.txt"), seen);
    }

    public static void DrawSettings(MasterPickSettings s)
    {
        bool on = s.Show, banner = s.ShowBanner; float thick = s.Thickness; var color = s.Color;
        if (ImGui.Checkbox("Square the best Master options for what I'm farming", ref on)) s.Show = on;
        if (ImGui.Checkbox("Say which Master to use at the top of the screen", ref banner)) s.ShowBanner = banner;
        if (ImGui.SliderFloat("Square thickness", ref thick, 1f, 15f, "%.0f")) s.Thickness = thick;
        if (ImGui.ColorEdit4("Square colour", ref color, ImGuiColorEditFlags.NoInputs)) s.Color = color;
        s.WordSize = TextSize.Slider("Master picks", s.WordSize);
    }
}
