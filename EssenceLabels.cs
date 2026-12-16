using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Elements;
using Hexa.NET.ImGui;
using Graphics = ExileCore2.Graphics;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class EssenceSettings
{
    public bool Show { get; set; } = true;
    public bool ShowEach { get; set; } = true;
    public bool ShowDontCorrupt { get; set; } = true;
    /// <summary>In Exalted Orbs, after paying for the Vaal Orb.</summary>
    public float LeastGain { get; set; } = 0.5f;
    public float MoveX { get; set; }
    public float MoveY { get; set; }
    public float TitleSize { get; set; } = TextSize.Default;
    public float AdviceSize { get; set; } = TextSize.Default;
    public float DetailSize { get; set; } = TextSize.Default;
    public Vector4 CorruptColor { get; set; } = new(1f, 0.3f, 0.3f, 1f);
    public Vector4 WorthColor { get; set; } = new(0.3f, 0.85f, 0.45f, 1f);
}

/// <summary>Writes what an imprisoned monster's essences are worth above it, and whether to use a Vaal Orb on it first.</summary>
public class EssenceLabels(GameController game, Graphics graphics, EssenceData data, Func<string, double?> price, Action<string> log)
{
    private const int MaxDepth = 8, MaxTexts = 60;
    private const float Pad = 10f, Gap = 6f;
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(500);
    private static readonly Color Back = Color.FromArgb(240, 23, 26, 31), Dim = Color.FromArgb(255, 200, 203, 210);

    private record Found(LabelOnGround Label, List<string> Names, EssenceResult Result);

    private readonly HashSet<string> _logged = [];
    private List<Found> _found = [];
    private DateTime _refreshAt;
    private bool _haveOrb;

    public void Draw(EssenceSettings settings)
    {
        if (!settings.Show || PanelGuard.GameWindowOpen(game)) return;
        if (DateTime.Now >= _refreshAt)
        {
            _refreshAt = DateTime.Now + RefreshEvery;
            _found = Find();
        }
        foreach (var monster in _found)
            if (monster.Label.Label is { IsVisible: true } element) DrawOne(element.GetClientRect(), monster, settings);
    }

    private List<Found> Find()
    {
        var found = new List<Found>();
        foreach (var label in game.IngameState.IngameUi.ItemsOnGroundLabelsVisible ?? [])
        {
            // Dropped items have labels too, and NinjaPricer already prices those
            if (label?.ItemOnGround?.Path is not { } path || path.Contains("WorldItem") || label.Label == null) continue;
            var texts = new List<string>();
            Collect(label.Label, 0, texts);
            var names = EssenceAdvice.Names(texts);
            if (names.Count == 0) continue;
            bool corrupted = texts.Any(t => t.Contains("Corrupted", StringComparison.OrdinalIgnoreCase));
            var result = EssenceAdvice.Judge(names, corrupted, data, price);
            found.Add(new Found(label, names, result));
            if (_logged.Add($"{label.ItemOnGround.Id}{corrupted}")) log($"Essence monster ({path}): {string.Join(", ", names)}{(corrupted ? ", corrupted" : "")}. Worth {result.Worth:0.##} ex, Vaal Orb {result.Gain:+0.##;-0.##;0} ex");
        }
        if (found.Count > 0)
            _haveOrb = game.IngameState.ServerData.PlayerInventories[0].Inventory.InventorySlotItems.Any(s => s.Item is { IsValid: true } e && game.Files.BaseItemTypes.Translate(e.Path)?.BaseName == data.vaalOrb);
        return found;
    }

    private static void Collect(Element element, int depth, List<string> texts)
    {
        if (element == null || depth > MaxDepth || texts.Count >= MaxTexts) return;
        if (element.Text is { Length: > 0 } text) texts.Add(text);
        foreach (var child in element.Children) Collect(child, depth + 1, texts);
    }

    private void DrawOne(RectangleF label, Found monster, EssenceSettings s)
    {
        var lines = new List<(string Text, Color Color, float Size)> { ($"ESSENCES: {monster.Result.Worth:0.#} ex", OverlayButton.ToColor(s.WorthColor), s.TitleSize) };
        var frame = OverlayButton.ToColor(s.WorthColor);
        if (monster.Result.Gain is { } gain)
        {
            if (gain >= s.LeastGain)
            {
                frame = OverlayButton.ToColor(s.CorruptColor);
                lines.Add(($"CORRUPT IT: about +{gain:0.#} ex on average", frame, s.AdviceSize));
                if (!_haveOrb) lines.Add(("You have no Vaal Orb in your bag.", Dim, s.DetailSize));
            }
            else if (s.ShowDontCorrupt) lines.Add(("Don't corrupt it", Dim, s.AdviceSize));
        }
        else if (monster.Result.Corrupted) lines.Add(("Already corrupted", Dim, s.AdviceSize));
        if (s.ShowEach)
            foreach (var group in monster.Names.GroupBy(n => n))
                lines.Add(($"{(group.Count() > 1 ? $"{group.Count()}x " : "")}{group.Key}: {(price(group.Key) is { } p ? $"{p:0.##} ex" : "no price")}", Dim, s.DetailSize));

        var sizes = lines.Select(l => { using var _ = TextSize.Use(graphics, l.Size); return graphics.MeasureText(l.Text); }).ToList();
        float width = sizes.Max(x => x.X) + Pad * 2, height = sizes.Sum(x => x.Y + 2) + Pad * 2;
        var window = game.Window.GetWindowRectangleTimeCache;
        float x = Math.Clamp(label.Center.X - width / 2 + s.MoveX, 0f, Math.Max(0f, window.Width - width));
        float y = Math.Clamp(label.Top - height - Gap + s.MoveY, 0f, Math.Max(0f, window.Height - height));
        var box = new RectangleF(x, y, width, height);
        graphics.DrawBox(box, Back);
        graphics.DrawFrame(box, frame, 2);
        float at = y + Pad;
        for (int i = 0; i < lines.Count; i++)
        {
            using (TextSize.Use(graphics, lines[i].Size)) graphics.DrawText(lines[i].Text, new Vector2(x + Pad, at), lines[i].Color);
            at += sizes[i].Y + 2;
        }
    }

    public static void DrawSettings(EssenceSettings s)
    {
        s.Show = Box("Show what imprisoned monsters' essences are worth", s.Show);
        s.ShowEach = Box("List each essence and its price", s.ShowEach);
        s.ShowDontCorrupt = Box("Also say when not to corrupt", s.ShowDontCorrupt);
        s.LeastGain = Slider("Say CORRUPT when it gains at least this much (ex)", s.LeastGain, 0f, 20f, "%.1f");
        var corrupt = s.CorruptColor;
        if (ImGui.ColorEdit4("Corrupt colour", ref corrupt, ImGuiColorEditFlags.NoInputs)) s.CorruptColor = corrupt;
        var worth = s.WorthColor;
        if (ImGui.ColorEdit4("Worth colour", ref worth, ImGuiColorEditFlags.NoInputs)) s.WorthColor = worth;
        s.MoveX = Slider("Move essence label left or right", s.MoveX, -1000f, 1000f);
        s.MoveY = Slider("Move essence label up or down", s.MoveY, -1000f, 1000f);
        s.TitleSize = TextSize.Slider("Essence worth", s.TitleSize);
        s.AdviceSize = TextSize.Slider("Corrupt advice", s.AdviceSize);
        s.DetailSize = TextSize.Slider("Essence list", s.DetailSize);
    }

    private static bool Box(string label, bool value) { ImGui.Checkbox(label, ref value); return value; }
    private static float Slider(string label, float value, float min, float max, string format = "%.0f") { ImGui.SliderFloat(label, ref value, min, max, format); return value; }
}
