using System;
using System.Linq;
using Vector2 = System.Numerics.Vector2;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace AtlasGuide;

/// <summary>Finds room for a box beside the game's tooltip without covering it or another plugin's note.</summary>
public static class Placing
{
    public static (float X, float Y) Find(RectangleF tip, RectangleF? note, Vector2 size, Vector2 screen, float gap)
    {
        float ClampX(float x) => Math.Clamp(x, 0f, Math.Max(0f, screen.X - size.X));
        float ClampY(float y) => Math.Clamp(y, 0f, Math.Max(0f, screen.Y - size.Y));
        bool Fits(Vector2 at) => at.X >= 0 && at.Y >= 0 && at.X + size.X <= screen.X && at.Y + size.Y <= screen.Y;
        bool Covers(Vector2 at, RectangleF? other) => other is { } r && at.X < r.Right && r.Left < at.X + size.X && at.Y < r.Bottom && r.Top < at.Y + size.Y;

        // Beside the tooltip first. Then around the note. Under the tooltip comes last, because EnhancedTooltip uses that space
        var places = new[] { new Vector2(tip.Right + gap, ClampY(tip.Top)), new Vector2(tip.Left - size.X - gap, ClampY(tip.Top)) }.ToList();
        if (note is { } n)
            places.AddRange([new Vector2(ClampX(n.Left), n.Bottom + gap), new Vector2(ClampX(n.Left), n.Top - size.Y - gap), new Vector2(n.Right + gap, ClampY(n.Top)), new Vector2(n.Left - size.X - gap, ClampY(n.Top))]);
        places.AddRange([new Vector2(ClampX(tip.Left), tip.Top - size.Y - gap), new Vector2(ClampX(tip.Left), tip.Bottom + gap)]);
        foreach (var at in places)
            if (Fits(at) && !Covers(at, tip) && !Covers(at, note)) return (at.X, at.Y);
        return (ClampX(tip.Right + gap), ClampY(tip.Top));
    }
}
