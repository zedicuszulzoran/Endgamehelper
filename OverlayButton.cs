using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using ExileCore2;
using Hexa.NET.ImGui;
using Graphics = ExileCore2.Graphics;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

/// <summary>A round button drawn on the game, with a tooltip.</summary>
public class OverlayButton
{
    private static readonly Color TipBack = Color.FromArgb(235, 15, 17, 20);
    private readonly GameController _game;
    private readonly Graphics _graphics;
    private readonly string _icon;
    private readonly bool _hasIcon;
    private bool _wasDown;

    /// <param name="picture">A picture built into the dll. ExileCore2 runs plugins from Plugins\Temp without loose files, so it's copied to the config folder first.</param>
    public OverlayButton(GameController game, Graphics graphics, string folder, string picture)
    {
        (_game, _graphics, _icon) = (game, graphics, "endgamehelper_" + picture);
        using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(picture);
        if (source == null) return;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, _icon);
        using (var file = File.Create(path)) source.CopyTo(file);
        _hasIcon = _graphics.InitImage(_icon, path);
    }

    public void Draw(RectangleF spot, Color color, bool pressed = false)
    {
        if (_hasIcon) _graphics.DrawImage(_icon, spot, color);
        else _graphics.DrawBox(spot, color);
        if (pressed) _graphics.DrawFrame(new RectangleF(spot.X - 3, spot.Y - 3, spot.Width + 6, spot.Height + 6), Color.White, 3);
    }

    public bool UnderMouse(RectangleF spot)
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        return spot.Contains(new Vector2(cursor.X, cursor.Y) - _game.Window.GetWindowRectangleTimeCache.TopLeft);
    }

    /// <summary>True once per click, and only when the press started on the button. Call it every frame.</summary>
    public bool Clicked(RectangleF spot)
    {
        bool down = System.Windows.Forms.Control.MouseButtons == System.Windows.Forms.MouseButtons.Left;
        bool pressed = down && !_wasDown;
        _wasDown = down;
        return pressed && !ImGui.GetIO().WantCaptureMouse && _game.Window.IsForeground() && UnderMouse(spot);
    }

    /// <summary>The first line is the title, in the button's colour.</summary>
    public void Tip(RectangleF spot, Color color, float pixels, params string[] lines)
    {
        if (!UnderMouse(spot)) return;
        const float pad = 10f, gap = 8f;
        using var _ = TextSize.Use(_graphics, pixels);
        var sizes = lines.Select(l => _graphics.MeasureText(l)).ToList();
        float line = sizes.Max(s => s.Y) + 2, width = sizes.Max(s => s.X) + pad * 2, height = line * lines.Length + pad * 2;

        // Above the button, or below it when there's no room
        float x = Math.Clamp(spot.Center.X - width / 2, 0f, Math.Max(0f, _game.Window.GetWindowRectangleTimeCache.Width - width));
        float y = spot.Top - height - gap >= 0 ? spot.Top - height - gap : spot.Bottom + gap;
        var box = new RectangleF(x, y, width, height);
        _graphics.DrawBox(box, TipBack);
        _graphics.DrawFrame(box, color, 2);
        for (int i = 0; i < lines.Length; i++) _graphics.DrawText(lines[i], new Vector2(x + pad, y + pad + i * line), i == 0 ? color : Color.White);
    }

    public static Color ToColor(Vector4 c) => Color.FromArgb(Byte(c.W), Byte(c.X), Byte(c.Y), Byte(c.Z));
    private static int Byte(float f) => (int)(Math.Clamp(f, 0f, 1f) * 255);
}
