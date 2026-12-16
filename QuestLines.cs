using System;
using System.Collections.Generic;
using System.Linq;
using ExileCore2;
using Hexa.NET.ImGui;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class QuestLineSettings
{
    public bool Show { get; set; } = true;
    public bool Roadmap { get; set; } = true;
    public bool Farming { get; set; } = true;
    public bool AtlasPoint { get; set; } = true;
    public bool Master { get; set; } = true;
    public float TitleSize { get; set; } = TextSize.Default;
    public float GoalSize { get; set; } = TextSize.Default;
    public float ButtonSize { get; set; } = TextSize.Default;
    public float Width { get; set; } = 420f;
    public float MoveX { get; set; }
    public float MoveY { get; set; }
    public Vector4 TitleColor { get; set; } = new(0.93f, 0.78f, 0.45f, 1f);
    public Vector4 GoalColor { get; set; } = new(0.88f, 0.87f, 0.83f, 1f);
}

public record QuestLine(string Title, string Goal);

/// <summary>Shows what to do next the way the game lists quests: a gold name and one short goal, on the right, with no window behind it.</summary>
public static class QuestLines
{
    private const ImGuiWindowFlags Plain = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing;
    private const ImGuiWindowFlags Small = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing;
    private const float Edge = 24f, Gap = 10f, DefaultTop = 0.38f;

    /// <returns>True when the Guide button was clicked.</returns>
    public static bool Draw(GameController game, QuestLineSettings s, IReadOnlyList<QuestLine> lines, bool guideOpen)
    {
        var screen = game.Window.GetWindowRectangleTimeCache;
        // Under the game's own quests, so the two read as one list
        var theirs = game.IngameState.IngameUi.QuestTracker is { IsVisible: true } tracker ? tracker.GetClientRect() : default;
        float top = theirs.Height > 1 && theirs.Bottom < screen.Height * 0.75f ? theirs.Bottom + Gap : screen.Height * DefaultTop;
        var corner = new Vector2(screen.Width - Edge + s.MoveX, top + s.MoveY);

        ImGui.SetNextWindowPos(corner, ImGuiCond.Always, new Vector2(1f, 0f));
        bool clicked = false;
        ImGui.Begin("##EndgameHelperGuideButton", Small);
        TextSize.Push(s.ButtonSize);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 7f);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.13f, 0.13f, 0.21f, 0.85f));
        if (ImGui.Button(guideOpen ? "Close guide" : "Guide")) clicked = true;
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        TextSize.Pop();
        float buttonHeight = ImGui.GetWindowSize().Y;
        ImGui.End();

        if (lines.Count == 0) return clicked;
        ImGui.SetNextWindowPos(corner + new Vector2(0f, buttonHeight), ImGuiCond.Always, new Vector2(1f, 0f));
        ImGui.Begin("##EndgameHelperQuests", Plain);
        float width = TextSize.Width(s.Width, s.GoalSize);
        foreach (var line in lines)
        {
            Right(line.Title, s.TitleColor, s.TitleSize, width);
            foreach (var part in Wrap(line.Goal, s.GoalSize, width)) Right(part, s.GoalColor, s.GoalSize, width);
            ImGui.Dummy(new Vector2(1f, 6f));
        }
        ImGui.End();
        return clicked;
    }

    private static void Right(string text, Vector4 color, float pixels, float width)
    {
        TextSize.Push(pixels);
        var size = ImGui.CalcTextSize(text);
        var at = ImGui.GetCursorScreenPos() + new Vector2(Math.Max(0f, width - size.X), 0f);
        var draw = ImGui.GetWindowDrawList();
        uint shadow = ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.95f));
        foreach (var by in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1), new Vector2(2, 2) }) draw.AddText(at + by, shadow, text); // readable on any ground
        draw.AddText(at, ImGui.ColorConvertFloat4ToU32(color), text);
        ImGui.Dummy(new Vector2(width, size.Y));
        TextSize.Pop();
    }

    private static List<string> Wrap(string text, float pixels, float width)
    {
        var lines = new List<string>();
        TextSize.Push(pixels);
        var line = "";
        foreach (var word in text.Split(' '))
        {
            var longer = line == "" ? word : line + " " + word;
            if (line != "" && ImGui.CalcTextSize(longer).X > width) { lines.Add(line); line = word; }
            else line = longer;
        }
        if (line != "") lines.Add(line);
        TextSize.Pop();
        return lines;
    }

    public static void DrawSettings(QuestLineSettings s)
    {
        s.Show = Box("Show my next steps like the game's quest list", s.Show);
        s.Roadmap = Box("Next roadmap step", s.Roadmap); ImGui.SameLine();
        s.Farming = Box("What to farm", s.Farming); ImGui.SameLine();
        s.AtlasPoint = Box("Next Atlas point", s.AtlasPoint); ImGui.SameLine();
        s.Master = Box("Next Master", s.Master);
        s.TitleSize = TextSize.Slider("Quest names", s.TitleSize);
        s.GoalSize = TextSize.Slider("Quest goals", s.GoalSize);
        s.ButtonSize = TextSize.Slider("Guide button", s.ButtonSize);
        float width = s.Width, x = s.MoveX, y = s.MoveY; var title = s.TitleColor; var goal = s.GoalColor;
        if (ImGui.SliderFloat("Quest list width", ref width, 200f, 900f, "%.0f")) s.Width = width;
        if (ImGui.SliderFloat("Move the quest list left or right", ref x, -3500f, 100f, "%.0f")) s.MoveX = x;
        if (ImGui.SliderFloat("Move the quest list up or down", ref y, -1500f, 1500f, "%.0f")) s.MoveY = y;
        if (ImGui.ColorEdit4("Quest name colour", ref title, ImGuiColorEditFlags.NoInputs)) s.TitleColor = title;
        if (ImGui.ColorEdit4("Quest goal colour", ref goal, ImGuiColorEditFlags.NoInputs)) s.GoalColor = goal;
    }

    private static bool Box(string label, bool value) { ImGui.Checkbox(label, ref value); return value; }
}
