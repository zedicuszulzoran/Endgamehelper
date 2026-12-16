using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using Hexa.NET.ImGui;
using Graphics = ExileCore2.Graphics;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class BagCheckSettings
{
    public bool ShowButton { get; set; } = true;
    public bool OnlyInTown { get; set; }
    /// <summary>Takes its size and place from the HighlightedItems buttons while that plugin is on.</summary>
    public bool MatchHighlightedItems { get; set; } = true;
    public float ButtonSize { get; set; } = 74f;
    public float MoveX { get; set; }
    public float MoveY { get; set; }
    public Vector4 ButtonColor { get; set; } = new(0.27f, 0.9f, 0.39f, 1f);
    public float WordSize { get; set; } = TextSize.Default;
    public bool ShowTip { get; set; } = true;
    public float TipSize { get; set; } = TextSize.Default;
    public float FrameThickness { get; set; } = 3f;
}

/// <summary>A button over the inventory that marks every item in the bag with what to do with it. It only draws: no item is ever moved.</summary>
public class BagCheck
{
    private const int ButtonGap = 6;
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(500);
    private static readonly Color WordBack = Color.FromArgb(225, 15, 17, 20);

    private readonly GameController _game;
    private readonly Graphics _graphics;
    private readonly Func<Entity, Advice> _advise;
    private readonly OverlayButton _button;
    private List<(RectangleF Spot, string Word, Color Color)> _marks = [];
    private DateTime _refreshAt;
    private bool _on;

    /// <summary>Where the button is, for putting another one next to it. Empty while it isn't shown.</summary>
    public RectangleF Place { get; private set; }

    public BagCheck(GameController game, Graphics graphics, string iconFolder, Func<Entity, Advice> advise)
    {
        (_game, _graphics, _advise) = (game, graphics, advise);
        _button = new OverlayButton(game, graphics, iconFolder, "check.png");
    }

    public void Draw(BagCheckSettings settings)
    {
        var panel = _game.IngameState.IngameUi.InventoryPanel;
        bool inTown = _game.Area?.CurrentArea is { IsTown: true } or { IsHideout: true };
        if (!settings.ShowButton || _game.IsLoading || panel is not { IsVisible: true } || (settings.OnlyInTown && !inTown)) { _on = false; Place = default; return; }
        var bag = panel[InventoryIndex.PlayerInventory]?.InventoryUIElement?.GetClientRect() ?? default;
        if (bag.Width <= 0) return;

        var tooltip = _game.IngameState.UIHover?.AsObject<HoverItemIcon>()?.Tooltip is { IsVisible: true } tip ? tip.GetClientRect() : default;
        bool Covered(RectangleF r) => tooltip.Width > 0 && tooltip.Intersects(r);

        var button = Place = Spot(settings, bag);
        var color = OverlayButton.ToColor(settings.ButtonColor);
        if (!Covered(button)) _button.Draw(button, color, _on);
        if (_button.Clicked(button)) { _on = !_on; _refreshAt = default; }
        if (_on) DrawMarks(settings, Covered);
        if (!settings.ShowTip || Covered(button)) return; // last, so it's on top of the marks
        if (_on) _button.Tip(button, color, settings.TipSize, "CHECK MY BAG", "Click to hide the words on your items.");
        else _button.Tip(button, color, settings.TipSize, "CHECK MY BAG", "Marks every item with what to do:", "craft, sell, check, keep or vendor.", "It never moves or sells anything.");
    }

    private void DrawMarks(BagCheckSettings settings, Func<RectangleF, bool> covered)
    {
        if (DateTime.Now >= _refreshAt)
        {
            _refreshAt = DateTime.Now + RefreshEvery; // items move, and an orb changes one in place
            _marks = Marks();
        }
        foreach (var mark in _marks.Where(m => !covered(m.Spot))) DrawMark(mark.Spot, mark.Word, mark.Color, settings);
    }

    private RectangleF Spot(BagCheckSettings settings, RectangleF bag)
    {
        float size = settings.ButtonSize;
        var spot = new RectangleF(bag.Left + size / 2 + (size + ButtonGap) * 2, bag.Top - size, size, size);
        if (settings.MatchHighlightedItems)
            try { if (_game.PluginBridge.GetMethod<Func<RectangleF>>("HighlightedItems.NextButtonSpot")?.Invoke() is { Width: > 0 } theirs) spot = theirs; }
            catch { /* HighlightedItems is off or still loading */ }
        return new RectangleF(spot.X + settings.MoveX, spot.Y + settings.MoveY, spot.Width, spot.Height);
    }

    private List<(RectangleF, string, Color)> Marks()
    {
        var marks = new List<(RectangleF, string, Color)>();
        foreach (var slot in _game.IngameState.ServerData.PlayerInventories[0].Inventory.InventorySlotItems)
            if (slot.Item is { IsValid: true } item && _advise(item) is { } advice)
                marks.Add((slot.GetClientRect(), CraftAdvice.Word(advice), CraftAdvisor.Accent(advice.Verdict)));
        return marks;
    }

    private void DrawMark(RectangleF spot, string word, Color color, BagCheckSettings settings)
    {
        int thickness = (int)settings.FrameThickness;
        _graphics.DrawFrame(new RectangleF(spot.X + thickness, spot.Y + thickness, spot.Width - thickness * 2, spot.Height - thickness * 2), color, thickness);

        float room = spot.Width - thickness * 2, pixels = settings.WordSize;
        Vector2 size;
        using (TextSize.Use(_graphics, pixels)) size = _graphics.MeasureText(word);
        if (size.X > room) pixels *= room / size.X; // one-square items are narrow
        using (TextSize.Use(_graphics, pixels))
        {
            size = _graphics.MeasureText(word);
            var at = new Vector2(spot.Center.X - size.X / 2, spot.Bottom - thickness * 2 - size.Y);
            _graphics.DrawBox(new RectangleF(at.X, at.Y, size.X, size.Y), WordBack);
            _graphics.DrawText(word, at, color);
        }
    }

    public static void DrawSettings(BagCheckSettings s)
    {
        s.ShowButton = Box("Show the green button over my inventory (marks every item: craft, sell, check or vendor)", s.ShowButton);
        s.OnlyInTown = Box("Button only in town and hideout", s.OnlyInTown);
        s.MatchHighlightedItems = Box("Same size as the HighlightedItems buttons, and next to them", s.MatchHighlightedItems);
        var color = s.ButtonColor;
        if (ImGui.ColorEdit4("Button colour", ref color, ImGuiColorEditFlags.NoInputs)) s.ButtonColor = color;
        s.ButtonSize = Slider("Button size (when not matching)", s.ButtonSize, 16f, 150f);
        s.MoveX = Slider("Move the button left or right", s.MoveX, -2000f, 2000f);
        s.MoveY = Slider("Move the button up or down", s.MoveY, -2000f, 2000f);
        s.FrameThickness = Slider("Item frame thickness", s.FrameThickness, 1f, 10f);
        s.WordSize = TextSize.Slider("Words on items", s.WordSize);
        s.ShowTip = Box("Say what the button does when I hover it", s.ShowTip);
        s.TipSize = TextSize.Slider("Button tooltip", s.TipSize);
    }

    private static bool Box(string label, bool value) { ImGui.Checkbox(label, ref value); return value; }
    private static float Slider(string label, float value, float min, float max) { ImGui.SliderFloat(label, ref value, min, max, "%.0f"); return value; }
}
