using System;
using ExileCore2;
using Hexa.NET.ImGui;

namespace AtlasGuide;

/// <summary>Text sizes in pixels, so the same number looks the same in every plugin whatever ExileCore2's own font size is. The same file is in each of my plugins.</summary>
public static class TextSize
{
    public const float Default = 22f, Min = 10f, Max = 60f;
    /// <summary>The size panels were first laid out for. Widths grow with the text from here.</summary>
    private const float DesignedFor = 16f;

    public static float Width(float designed, float pixels) => designed * pixels / DesignedFor;

    public static void Push(float pixels) => ImGui.PushFont(ImGui.GetFont(), Math.Clamp(pixels, Min, Max));
    public static void Pop() => ImGui.PopFont();

    /// <summary>For text drawn straight onto the game. MeasureText is right while this is in use.</summary>
    public static IDisposable Use(ExileCore2.Graphics graphics, float pixels) => graphics.SetTextScale(Math.Clamp(pixels, Min, Max) / ImGui.GetStyle().FontSizeBase);

    public static float Slider(string label, float pixels)
    {
        ImGui.SliderFloat(label + " (text size)", ref pixels, Min, Max, "%.0f");
        return pixels;
    }
}
