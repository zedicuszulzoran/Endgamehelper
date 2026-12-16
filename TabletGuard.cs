using System;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory.Components;
using Hexa.NET.ImGui;
using Keys = System.Windows.Forms.Keys;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class TabletGuardSettings
{
    public bool Show { get; set; } = true;
    /// <summary>Red maps start at tier 11.</summary>
    public int FromTier { get; set; } = 11;
    public int FewestTablets { get; set; } = 1;
    public float WordSize { get; set; } = TextSize.Default;
    public Vector4 Color { get; set; } = new(0.85f, 0.16f, 0.14f, 0.96f);
}

/// <summary>
/// Covers the button that starts a map while the map device has a red map in it and no Tablets, so a click lands on this and not on the game.
/// Holding Ctrl takes the cover away, for when you mean it.
/// </summary>
public static class TabletGuard
{
    private const ImGuiWindowFlags Cover = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing;

    /// <summary>Whether to stop you. No game access, so it can be tested.</summary>
    public static bool Stops(int mapTier, int slots, int tablets, int fromTier, int fewest) =>
        mapTier >= fromTier && slots > 0 && tablets < Math.Min(fewest, slots);

    public static void Draw(GameController game, TabletGuardSettings settings)
    {
        if (!settings.Show || Input.IsKeyDown(Keys.ControlKey) || Input.IsKeyDown(Keys.LControlKey)) return;
        var device = game.IngameState.IngameUi.WorldMap?.MapDeviceElement;
        if (device is not { IsVisible: true } || device.TraverseButton is not { IsVisible: true } button) return;

        int tier = (device.Items ?? []).Select(i => (int)(i.Item?.GetComponent<Map>()?.Tier ?? 0)).DefaultIfEmpty(0).Max();
        var slots = device.TabletSlots ?? [];
        int tablets = slots.Count(s => s.Item?.Item is { IsValid: true });
        if (!Stops(tier, slots.Count, tablets, settings.FromTier, settings.FewestTablets)) return;

        var spot = button.GetClientRect();
        if (spot.Width <= 0) return;
        string[] lines = [tablets == 0 ? "NO TABLETS IN THE MAP DEVICE" : $"ONLY {tablets} TABLET{(tablets == 1 ? "" : "S")}", "Hold Ctrl to run it anyway"];
        ImGui.PushStyleColor(ImGuiCol.WindowBg, settings.Color);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 6f);
        TextSize.Push(settings.WordSize);
        float width = Math.Max(spot.Width, lines.Max(l => ImGui.CalcTextSize(l).X) + 24), height = Math.Max(spot.Height, ImGui.GetTextLineHeightWithSpacing() * lines.Length + 16);
        ImGui.SetNextWindowPos(new Vector2(spot.Center.X - width / 2, spot.Center.Y - height / 2));
        ImGui.SetNextWindowSize(new Vector2(width, height));
        if (ImGui.Begin("##EndgameHelperTabletGuard", Cover))
            foreach (var line in lines)
            {
                ImGui.SetCursorPosX((width - ImGui.CalcTextSize(line).X) / 2);
                ImGui.TextUnformatted(line);
            }
        ImGui.End();
        TextSize.Pop();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
    }

    public static void DrawSettings(TabletGuardSettings s)
    {
        bool on = s.Show; int tier = s.FromTier, fewest = s.FewestTablets; var color = s.Color;
        if (ImGui.Checkbox("Stop me starting a map without Tablets (hold Ctrl to start it anyway)", ref on)) s.Show = on;
        if (ImGui.SliderInt("From this Waystone tier (red maps start at 11)", ref tier, 1, 16)) s.FromTier = tier;
        if (ImGui.SliderInt("Fewest Tablets", ref fewest, 1, 3)) s.FewestTablets = fewest;
        if (ImGui.ColorEdit4("Warning colour", ref color, ImGuiColorEditFlags.NoInputs)) s.Color = color;
        s.WordSize = TextSize.Slider("Tablet warning", s.WordSize);
    }
}
