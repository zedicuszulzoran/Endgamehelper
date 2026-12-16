using System;
using System.Collections.Generic;
using System.Linq;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.Shared.Enums;
using Hexa.NET.ImGui;
using Color = System.Drawing.Color;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

/// <summary>One point of the suggested route. <c>from</c> is the node it is reached from, so branches draw correctly.</summary>
public class RouteNode { public int id, from; public string name, why; }

/// <summary>Which numbered option to take on a point that offers a choice, counted as the game numbers them.</summary>
public class OptionPick { public int id, option; public string text, label; } // label replaces the number

public class RouteSettings
{
    public bool Show { get; set; } = true;
    public bool ShowPicks { get; set; } = true;
    public float PickSize { get; set; } = 2f;
    public float NameSize { get; set; } = TextSize.Default;
    public float ReasonSize { get; set; } = TextSize.Default;
    public Vector4 PickColor { get; set; } = new(1f, 0.85f, 0.2f, 1f);
    public int Steps { get; set; } = 6;
    public float CircleSize { get; set; } = 1.25f;
    public float Thickness { get; set; } = 4f;
    public Vector4 NextColor { get; set; } = new(0.20f, 1f, 0.45f, 1f);
    public Vector4 LaterColor { get; set; } = new(0.64f, 0.58f, 0.98f, 0.9f);
}

/// <summary>Draws the suggested route over the open Atlas tree. It only draws, and never clicks or spends points.</summary>
public static class AtlasRoute
{
    private const float PulseSpeed = 3f, PulseAmount = 0.12f;

    /// <summary>The next points to take, in order, leaving out the ones you already have.</summary>
    public static List<RouteNode> Upcoming(IEnumerable<RouteNode> route, ISet<int> have, int count) =>
        route.Where(n => !have.Contains(n.id)).Take(Math.Max(0, count)).ToList();

    /// <summary>The line between two circles, shortened so it stops at their edges. Null when they overlap.</summary>
    public static (Vector2 A, Vector2 B)? Between(Vector2 a, float ra, Vector2 b, float rb)
    {
        var d = b - a;
        float length = d.Length();
        if (length <= ra + rb) return null;
        d /= length;
        return (a + d * ra, b - d * rb);
    }

    public static Color Rgb(Vector4 c) => Color.FromArgb(Byte(c.W), Byte(c.X), Byte(c.Y), Byte(c.Z));
    private static int Byte(float v) => (int)Math.Round(Math.Clamp(v, 0f, 1f) * 255f);

    public static void Draw(ExileCore2.Graphics g, TreePanel panel, List<RouteNode> route, ISet<int> have, RouteSettings s)
    {
        if (!s.Show || route == null || route.Count == 0 || panel?.IsVisible != true) return;
        var next = Upcoming(route, have, s.Steps);
        if (next.Count == 0) return;

        var wanted = next.SelectMany(n => new[] { n.id, n.from }).ToHashSet();
        var spots = new Dictionary<int, (Vector2 Center, float Radius)>();
        foreach (var p in panel.Passives)
        {
            if (p.PassiveSkill is not { } skill || !wanted.Contains(skill.PassiveId)) continue;
            var r = p.GetClientRectCache;
            spots[skill.PassiveId] = (new Vector2(r.Center.X, r.Center.Y), r.Width * 0.5f * s.CircleSize);
        }

        foreach (var (n, i) in next.Select((n, i) => (n, i)).Reverse()) // next node last, so it sits on top
        {
            if (!spots.TryGetValue(n.id, out var here)) continue;
            var color = Rgb(i == 0 ? s.NextColor : s.LaterColor);
            if (spots.TryGetValue(n.from, out var prev) && Between(prev.Center, prev.Radius, here.Center, here.Radius) is { } line)
                g.DrawLine(line.A, line.B, s.Thickness, color);
            float pulse = i == 0 ? 1f + PulseAmount * MathF.Sin((float)(Environment.TickCount64 % 100000) / 1000f * PulseSpeed) : 1f;
            g.DrawCircle(here.Center, here.Radius * pulse, color, i == 0 ? s.Thickness * 1.5f : s.Thickness, 48);
            var label = i == 0 ? $"NEXT: {n.name}" : $"Step {i + 1}";
            float below = here.Radius + 6f;
            using (TextSize.Use(g, s.NameSize))
            {
                g.DrawTextWithBackground(label, here.Center + new Vector2(0f, below), color, FontAlign.Center, Color.FromArgb(200, 10, 10, 14));
                below += g.MeasureText(label).Y + 2f;
            }
            if (i == 0 && !string.IsNullOrEmpty(n.why))
                using (TextSize.Use(g, s.ReasonSize)) g.DrawTextWithBackground(n.why, here.Center + new Vector2(0f, below), Color.White, FontAlign.Center, Color.FromArgb(200, 10, 10, 14));
        }
    }

    /// <summary>Puts the option number inside every point that offers a choice.</summary>
    public static void DrawPicks(ExileCore2.Graphics g, TreePanel panel, List<OptionPick> picks, RouteSettings s)
    {
        if (!s.ShowPicks || picks == null || panel?.IsVisible != true) return;
        var byId = picks.ToDictionary(p => p.id);
        using (g.SetTextScale(s.PickSize))
            foreach (var p in panel.Passives)
            {
                if (p.PassiveSkill is not { } skill || !byId.TryGetValue(skill.PassiveId, out var pick)) continue;
                var r = p.GetClientRectCache;
                var text = pick.label ?? pick.option.ToString();
                var size = g.MeasureText(text);
                g.DrawTextWithBackground(text, new Vector2(r.Center.X, r.Center.Y - size.Y * 0.5f), Rgb(s.PickColor), FontAlign.Center, Color.FromArgb(230, 10, 10, 14));
            }
    }

    public static void DrawSettings(RouteSettings s)
    {
        bool picks = s.ShowPicks; float pickSize = s.PickSize; Vector4 pickColor = s.PickColor;
        if (ImGui.Checkbox("Show which option to choose (the number in the circle)", ref picks)) s.ShowPicks = picks;
        if (ImGui.SliderFloat("Option number size", ref pickSize, 1f, 5f)) s.PickSize = pickSize;
        if (ImGui.ColorEdit4("Option number colour", ref pickColor)) s.PickColor = pickColor;
        s.NameSize = TextSize.Slider("Route names", s.NameSize);
        s.ReasonSize = TextSize.Slider("Route reasons", s.ReasonSize);
        bool on = s.Show; int steps = s.Steps; float size = s.CircleSize, thick = s.Thickness; Vector4 a = s.NextColor, b = s.LaterColor;
        if (ImGui.Checkbox("Show the suggested route on the Atlas tree", ref on)) s.Show = on;
        if (ImGui.SliderInt("Steps to show", ref steps, 1, 20)) s.Steps = steps;
        if (ImGui.SliderFloat("Circle size", ref size, 0.8f, 2.5f)) s.CircleSize = size;
        if (ImGui.SliderFloat("Line thickness", ref thick, 1f, 12f)) s.Thickness = thick;
        if (ImGui.ColorEdit4("Next node colour", ref a)) s.NextColor = a;
        if (ImGui.ColorEdit4("Later nodes colour", ref b)) s.LaterColor = b;
    }
}
