using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared;
using ExileCore2.Shared.Enums;
using Hexa.NET.ImGui;
using Graphics = ExileCore2.Graphics;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class CraftButtonSettings
{
    public bool Show { get; set; } = true;
    public bool Gear { get; set; } = true;
    public bool WaystonesAndTablets { get; set; } = true;
    /// <summary>In Exalted Orbs. An orb that costs more, or has no known price, is never used.</summary>
    public float MostPerClick { get; set; } = 3f;
    /// <summary>On: one click keeps going on the same item until it's finished. Off: one click uses one orb.</summary>
    public bool WholeItem { get; set; } = true;
    /// <summary>In Exalted Orbs, for one item.</summary>
    public float MostPerItem { get; set; } = 6f;
    /// <summary>In percent. A gamble with worse odds than this isn't taken.</summary>
    public float LeastChance { get; set; } = 10f;
    /// <summary>Currency you don't want used.</summary>
    public HashSet<string> Blocked { get; set; } = [];
    public int Pause { get; set; } = 80;
    public float ButtonSize { get; set; } = 74f;
    public bool SameSizeAsCheck { get; set; } = true;
    public float MoveX { get; set; }
    public float MoveY { get; set; }
    public Vector4 ButtonColor { get; set; } = new(0.92f, 0.92f, 0.92f, 1f);
    public float TipSize { get; set; } = TextSize.Default;
    public float MessageSize { get; set; } = TextSize.Default;
}

/// <summary>Does the next crafting step the advice gives: one click uses one orb on one item in the bag, then stops.</summary>
public class CraftButton(GameController game, Graphics graphics, string folder, Func<Entity, Advice> advise, Func<string, double?> price)
{
    private const int ButtonGap = 6, MessageSeconds = 8;
    private const string WisdomScroll = "Scroll of Wisdom"; // practically free, and poe.ninja has no price for it
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(500);
    private const int ChangeTimeoutMs = 2500;
    private record Step(Entity Item, int X, int Y, RectangleF Spot, Advice Advice, string Orb, RectangleF OrbSpot, double Cost);

    private readonly OverlayButton _button = new(game, graphics, folder, "craft.png");
    private Hand _hand;
    private SyncTask<bool> _running;
    private Step _next;
    private string _why = "", _message = "";
    private DateTime _refreshAt, _messageUntil;

    public void Draw(CraftButtonSettings settings, RectangleF checkButton)
    {
        var panel = game.IngameState.IngameUi.InventoryPanel;
        if (!settings.Show || game.IsLoading || panel is not { IsVisible: true } || checkButton.Width <= 0) { _running = null; return; }
        _hand ??= new Hand(game, () => settings.Pause);
        if (_running != null) TaskUtils.RunOrRestart(ref _running, () => null);
        else if (DateTime.Now >= _refreshAt)
        {
            _refreshAt = DateTime.Now + RefreshEvery;
            _next = FindNext(settings);
        }

        float size = settings.SameSizeAsCheck ? checkButton.Width : settings.ButtonSize;
        var spot = new RectangleF(checkButton.X + settings.MoveX, checkButton.Y - size - ButtonGap + settings.MoveY, size, size);
        var color = OverlayButton.ToColor(settings.ButtonColor);
        _button.Draw(spot, color, _running != null);
        if (_button.UnderMouse(spot) && _running == null)
        {
            if (_next != null) graphics.DrawFrame(_next.Spot, Color.White, 5);
            string[] lines = _next == null
                ? ["CRAFT ONE", _why]
                : ["CRAFT ONE", $"Uses 1 {_next.Orb} ({_next.Cost:0.##} ex)", $"on {Name(_next.Item)} (white box)", .. _next.Advice.Lines.Take(1), settings.WholeItem ? $"Keeps going until it's finished, up to {settings.MostPerItem:0.#} ex." : "One click uses one orb."];
            _button.Tip(spot, color, settings.TipSize, lines);
        }
        if (_button.Clicked(spot) && _running == null)
        {
            if (_next == null) Say(_why);
            else _running = settings.WholeItem ? Finish(_next, settings) : Use(_next);
        }
        if (DateTime.Now < _messageUntil) DrawMessage(spot, color, settings);
    }

    private void DrawMessage(RectangleF spot, Color color, CraftButtonSettings settings)
    {
        using var _ = TextSize.Use(graphics, settings.MessageSize);
        var size = graphics.MeasureText(_message);
        var box = new RectangleF(spot.Left - size.X - 26, spot.Center.Y - size.Y / 2 - 5, size.X + 16, size.Y + 10);
        graphics.DrawBox(box, Color.FromArgb(235, 15, 17, 20));
        graphics.DrawText(_message, new System.Numerics.Vector2(box.X + 8, box.Y + 5), color);
    }

    private void Say(string text) { _message = text; _messageUntil = DateTime.Now.AddSeconds(MessageSeconds); }

    private string Name(Entity item) => game.Files.BaseItemTypes.Translate(item.Path)?.BaseName ?? "this item";

    private IEnumerable<ServerInventory.InventSlotItem> Bag() =>
        game.IngameState.ServerData.PlayerInventories[0].Inventory.InventorySlotItems.Where(s => s.Item is { IsValid: true }).OrderBy(s => s.PosX).ThenBy(s => s.PosY);

    private Step FindNext(CraftButtonSettings settings)
    {
        var onHand = OrbsOnHand();
        string missing = null;
        foreach (var slot in Bag())
        {
            if (StepFor(slot, onHand, settings, out var why) is { } step) return step;
            missing ??= why;
        }
        _why = missing ?? "Nothing in your bag needs crafting.";
        return null;
    }

    /// <param name="why">What's in the way, or null when the item simply doesn't need crafting.</param>
    private Step StepFor(ServerInventory.InventSlotItem slot, Dictionary<string, RectangleF> onHand, CraftButtonSettings settings, out string why)
    {
        why = null;
        if (advise(slot.Item) is not { Uses.Length: > 0 } advice) return null;
        if (!(advice.IsGear ? settings.Gear : settings.WaystonesAndTablets)) return null;
        if (advice.Chance * 100 < settings.LeastChance) { why = $"The odds are only about {advice.Chance:P0}, under your limit of {settings.LeastChance:0}%."; return null; }
        var allowed = advice.Uses.Where(u => !settings.Blocked.Contains(u)).ToList();
        if (allowed.Count == 0) { why = $"{advice.Uses[^1]} is switched off in the settings."; return null; }
        var orb = allowed.FirstOrDefault(onHand.ContainsKey);
        if (orb == null) { why = $"You need a {allowed[^1]} in your bag or the open stash tab."; return null; }
        if ((orb == WisdomScroll ? 0 : price(orb)) is not { } cost) { why = $"I don't know what a {orb} costs, so I won't use one."; return null; }
        if (cost > settings.MostPerClick) { why = $"A {orb} costs {cost:0.#} ex, over your limit of {settings.MostPerClick:0.#}."; return null; }
        return new Step(slot.Item, slot.PosX, slot.PosY, slot.GetClientRect(), advice, orb, onHand[orb], cost);
    }

    private ServerInventory.InventSlotItem SlotAt(Step step) => Bag().FirstOrDefault(s => s.PosX == step.X && s.PosY == step.Y);

    // Changes when an orb has worked
    private static string Print(Entity item) => item?.GetComponent<Mods>() is { } m ? $"{m.ItemRarity}|{m.Identified}|{m.ItemMods?.Count}|{m.Hash}" : "";

    /// <summary>Crafts one item step by step until the advice is to stop, sell or check it, or the money for it is spent.</summary>
    private async SyncTask<bool> Finish(Step first, CraftButtonSettings settings)
    {
        double spent = 0;
        int used = 0;
        var step = first;
        while (true)
        {
            if (spent + step.Cost > settings.MostPerItem) { Say($"Stopped at {spent:0.#} ex, your limit for one item."); return true; }
            var before = Print(step.Item);
            if (!await Use(step)) return false; // it has said why
            spent += step.Cost;
            used++;
            if (!await _hand.Until(() => Print(SlotAt(first)?.Item) is { Length: > 0 } now && now != before, ChangeTimeoutMs)) { Say("The item didn't change, so I stopped."); return false; }
            var slot = SlotAt(first);
            string why = null;
            var next = slot == null ? null : StepFor(slot, OrbsOnHand(), settings, out why);
            if (next == null)
            {
                _refreshAt = default;
                Say($"Used {used} for {spent:0.#} ex. {why ?? (slot != null && advise(slot.Item) is { } now2 ? now2.Title : "Done.")}");
                return true;
            }
            step = next;
        }
    }

    // Name to where it is. The bag first, then the stash tab that's open
    private Dictionary<string, RectangleF> OrbsOnHand()
    {
        var found = new Dictionary<string, RectangleF>();
        foreach (var slot in Bag())
            if (slot.Item.HasComponent<Stack>()) found.TryAdd(Name(slot.Item), slot.GetClientRect());
        if (game.IngameState.IngameUi.StashElement is { IsVisible: true } stash)
            foreach (var item in stash.VisibleStash?.VisibleInventoryItems ?? [])
                if (item.Item is { IsValid: true } e && e.HasComponent<Stack>()) found.TryAdd(Name(e), item.GetClientRect());
        return found;
    }

    private async SyncTask<bool> Use(Step step)
    {
        if (!await _hand.WaitForRelease()) { Say("Stopped."); return false; }
        // Look again: things can move between the click and now
        bool StillThere() => Bag().Any(s => s.Item.Address == step.Item.Address && s.GetClientRect().Center == step.Spot.Center) && advise(step.Item)?.Title == step.Advice.Title;
        if (!StillThere()) { Say("Your bag changed. Click again."); return false; }

        if (!await _hand.RightClick(step.OrbSpot)) { Say("Stopped."); return false; }
        if (!await _hand.Until(() => game.IngameState.IngameUi.Cursor.Action == MouseActionType.UseItem)) { Say($"The {step.Orb} didn't get picked up. Nothing was used."); return false; }
        if (!StillThere()) { Say("Your bag changed. Right click to put the orb back."); return false; }
        if (!await _hand.Click(step.Spot)) { Say("Stopped."); return false; }

        bool used = await _hand.Until(() => game.IngameState.IngameUi.Cursor.Action != MouseActionType.UseItem);
        _refreshAt = default;
        Say(used ? $"Used 1 {step.Orb}. {(advise(step.Item) is { } now ? "Now: " + now.Title : "")}" : "The orb wasn't used. Right click to put it back.");
        return used;
    }

    /// <param name="currency">Everything the craft rules can use.</param>
    public static void DrawSettings(CraftButtonSettings s, IEnumerable<string> currency)
    {
        s.Show = Box("Show the white button that does the next crafting step", s.Show);
        s.Gear = Box("Craft gear", s.Gear);
        s.WaystonesAndTablets = Box("Craft Waystones and Tablets", s.WaystonesAndTablets);
        s.MostPerClick = Slider("Never use an orb that costs more than this (ex)", s.MostPerClick, 0f, 50f, "%.1f");
        s.WholeItem = Box("One click crafts the whole item (off: one orb for each click)", s.WholeItem);
        s.MostPerItem = Slider("Most to spend on one item (ex)", s.MostPerItem, 0f, 100f, "%.1f");
        s.LeastChance = Slider("Skip a gamble with worse odds than this (%)", s.LeastChance, 0f, 100f);
        ImGui.TextUnformatted("Currency it may use:");
        int shown = 0;
        foreach (var name in currency.Distinct())
        {
            if (shown++ % 3 != 0) ImGui.SameLine();
            bool on = !s.Blocked.Contains(name);
            if (ImGui.Checkbox(name + "##use", ref on)) { if (on) s.Blocked.Remove(name); else s.Blocked.Add(name); }
        }
        s.Pause = (int)Slider("Pause between clicks (ms)", s.Pause, 30f, 500f);
        var color = s.ButtonColor;
        if (ImGui.ColorEdit4("Craft button colour", ref color, ImGuiColorEditFlags.NoInputs)) s.ButtonColor = color;
        s.SameSizeAsCheck = Box("Same size as the green button", s.SameSizeAsCheck);
        s.ButtonSize = Slider("Craft button size (when not the same)", s.ButtonSize, 16f, 150f);
        s.MoveX = Slider("Move the craft button left or right", s.MoveX, -2000f, 2000f);
        s.MoveY = Slider("Move the craft button up or down", s.MoveY, -2000f, 2000f);
        s.TipSize = TextSize.Slider("Craft button tooltip", s.TipSize);
        s.MessageSize = TextSize.Slider("Craft button message", s.MessageSize);
    }

    private static bool Box(string label, bool value) { ImGui.Checkbox(label, ref value); return value; }
    private static float Slider(string label, float value, float min, float max, string format = "%.0f") { ImGui.SliderFloat(label, ref value, min, max, format); return value; }
}
