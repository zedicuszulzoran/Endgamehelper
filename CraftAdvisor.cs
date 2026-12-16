using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.PoEMemory.Models;
using ExileCore2.Shared.Enums;
using Hexa.NET.ImGui;
using Graphics = ExileCore2.Graphics;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector2 = System.Numerics.Vector2;

namespace AtlasGuide;

public class CraftSettings
{
    public bool Show { get; set; } = true;
    public bool OnlyInTown { get; set; } = true;
    public bool ShowVendor { get; set; } = true;
    public bool SkipWorn { get; set; } = true;
    public float TitleSize { get; set; } = TextSize.Default;
    public float DetailSize { get; set; } = TextSize.Default;
}

/// <summary>Live prices in Exalted Orbs, from the NinjaPricer plugin.</summary>
public class LivePrices(GameController game)
{
    private const string Unit = "Exalted Orb";
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(2);
    private readonly Dictionary<string, double?> _prices = new();
    private Dictionary<string, BaseItemType> _bases;
    private DateTime _clearAt;

    public double? InExalts(string name)
    {
        if (DateTime.Now >= _clearAt) { _prices.Clear(); _trends.Clear(); _clearAt = DateTime.Now + KeepFor; }
        if (_prices.TryGetValue(name, out var known)) return known;
        double? result = null;
        try
        {
            double item = Raw(name), unit = Raw(Unit);
            if (item > 0 && unit > 0) result = item / unit;
        }
        catch { /* NinjaPricer is off or still loading */ }
        return _prices[name] = result;
    }

    private readonly Dictionary<string, string> _trends = new();

    /// <summary>"SELL|why" or "HOLD|why" from past leagues, or empty when they don't agree or it isn't known yet.</summary>
    public string Trend(string name)
    {
        if (DateTime.Now >= _clearAt) InExalts(name); // clears both caches
        if (_trends.TryGetValue(name, out var known)) return known;
        string result = "";
        try
        {
            var getTrend = game.PluginBridge.GetMethod<Func<BaseItemType, string>>("NinjaPrice.GetTrendText");
            if (getTrend != null && Bases.TryGetValue(name, out var type)) result = getTrend(type) ?? "";
        }
        catch { /* NinjaPricer is off or still loading */ }
        return _trends[name] = result;
    }

    /// <summary>The day of the league, or null until NinjaPricer knows it.</summary>
    public int? LeagueDay()
    {
        try { return game.PluginBridge.GetMethod<Func<int>>("NinjaPrice.GetLeagueDay")?.Invoke() is > 0 and var day ? day : null; }
        catch { return null; }
    }

    /// <summary>What this exact item or stack is worth, or null when unknown.</summary>
    public double? Worth(Entity item)
    {
        try
        {
            double worth = game.PluginBridge.GetMethod<Func<Entity, double>>("NinjaPrice.GetValue")?.Invoke(item) ?? 0;
            return worth > 0 ? worth : null;
        }
        catch { return null; } // NinjaPricer is off or still loading
    }

    private Dictionary<string, BaseItemType> Bases =>
        _bases ??= game.Files.BaseItemTypes.Contents.Values.Where(b => !string.IsNullOrEmpty(b.BaseName)).GroupBy(b => b.BaseName).ToDictionary(g => g.Key, g => g.First());

    private double Raw(string name)
    {
        var getValue = game.PluginBridge.GetMethod<Func<BaseItemType, double>>("NinjaPrice.GetBaseItemTypeValue");
        return getValue != null && Bases.TryGetValue(name, out var type) ? getValue(type) : 0;
    }
}

/// <summary>Shows the next crafting step beside the tooltip of the item under the cursor.</summary>
public class CraftAdvisor(GameController game, Graphics graphics, CraftData data, LivePrices prices, Func<int> leagueDay)
{
    private const float Pad = 10f, Gap = 8f, LineGap = 2f;
    private const string TabletClass = "TowerAugmentation";
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(500);
    private static readonly Color Back = Color.FromArgb(240, 23, 26, 31), Dim = Color.FromArgb(255, 200, 203, 210);
    private static readonly string[] Weapons = ["weapon", "bow", "crossbow", "spear", "mace", "warstaff", "staff", "wand", "sceptre", "sword", "axe", "claw", "dagger", "flail", "talisman"];

    private long _lastItem;
    private DateTime _refreshAt;
    private Advice _advice;

    public void Draw(CraftSettings settings)
    {
        if (!settings.Show || game.IsLoading) return;
        if (settings.OnlyInTown && game.Area?.CurrentArea is not ({ IsTown: true } or { IsHideout: true })) return;

        var hover = game.IngameState.UIHover?.AsObject<HoverItemIcon>();
        if (hover?.Item is not { IsValid: true } item || hover.Tooltip is not { IsVisible: true } tooltip) return;
        var tip = tooltip.GetClientRect();
        if (tip.Width <= 0 || tip.Height <= 0 || (settings.SkipWorn && IsWorn(hover.GetClientRect()))) return;

        if (item.Address != _lastItem || DateTime.Now >= _refreshAt)
        {
            _lastItem = item.Address;
            _refreshAt = DateTime.Now + RefreshEvery; // using an orb changes the item in place
            _advice = Advise(item);
        }
        if (_advice == null || (_advice.Verdict == Verdict.Stop && !settings.ShowVendor)) return;
        Box(tip, _advice, settings);
    }

    // Worn gear is in the inventory window but outside the bag
    private bool IsWorn(RectangleF item)
    {
        var panel = game.IngameState.IngameUi.InventoryPanel;
        if (panel is not { IsVisible: true } || !panel.GetClientRect().Contains(item.Center)) return false;
        var bag = panel[InventoryIndex.PlayerInventory]?.InventoryUIElement;
        return bag != null && bag.GetClientRect() is { Width: > 0 } grid && !grid.Contains(item.Center);
    }

    public static Color Accent(Verdict verdict) => verdict switch
    {
        Verdict.Craft => Color.FromArgb(255, 250, 209, 26),
        Verdict.Sell => Color.FromArgb(255, 77, 217, 115),
        Verdict.Check => Color.FromArgb(255, 163, 148, 250),
        _ => Color.FromArgb(255, 230, 110, 100)
    };

    private void Box(RectangleF tip, Advice advice, CraftSettings settings)
    {
        var accent = Accent(advice.Verdict);
        Vector2 title, text = Vector2.Zero;
        using (TextSize.Use(graphics, settings.TitleSize)) title = graphics.MeasureText(advice.Title);
        using (TextSize.Use(graphics, settings.DetailSize))
            foreach (var size in advice.Lines.Select(l => graphics.MeasureText(l))) text = Vector2.Max(text, size);
        float lineHeight = text.Y + LineGap;
        float width = Math.Max(title.X, text.X) + Pad * 2, height = title.Y + LineGap + advice.Lines.Count * lineHeight + Pad * 2;
        var window = game.Window.GetWindowRectangleTimeCache;

        // Right of the tooltip, or left when there's no room. EnhancedTooltip already uses the space underneath.
        float x = tip.Right + Gap;
        if (x + width > window.Width && tip.Left - width - Gap >= 0) x = tip.Left - width - Gap;
        x = Math.Clamp(x, 0f, Math.Max(0f, window.Width - width));
        float y = Math.Clamp(tip.Top, 0f, Math.Max(0f, window.Height - height));

        var box = new RectangleF(x, y, width, height);
        graphics.DrawBox(box, Back);
        graphics.DrawFrame(box, accent, 2);
        using (TextSize.Use(graphics, settings.TitleSize)) graphics.DrawText(advice.Title, new Vector2(x + Pad, y + Pad), accent);
        using (TextSize.Use(graphics, settings.DetailSize))
            for (int i = 0; i < advice.Lines.Count; i++)
                graphics.DrawText(advice.Lines[i], new Vector2(x + Pad, y + Pad + title.Y + LineGap + i * lineHeight), Dim);
    }

    public Advice Advise(Entity item)
    {
        var type = game.Files.BaseItemTypes.Translate(item.Path);
        if (type == null) return null;
        var mods = item.GetComponent<Mods>();
        var slot = mods == null || mods.ItemRarity == ItemRarity.Unique ? null : Slot(type);
        if (slot != null) return Read(item, mods, slot, type?.BaseName) is { } gear ? CraftAdvice.For(gear, data, prices.InExalts, leagueDay()) : null;
        return ReadOther(item, mods, type) is { } other ? OtherAdvice.For(other, data.other, prices.InExalts, data.Age(leagueDay()).uniqueSellFrom) : null;
    }

    /// <summary>"Sell|USE IT OR SELL IT (12 ex)|12.3|why" for this many of a stackable item, or empty when its price isn't known.</summary>
    public string StackAdvice(string name, int count)
    {
        if (prices.InExalts(name) is not { } each) return "";
        var facts = new OtherFacts(OtherKind.Priced, ItemKind.Normal, false, 0, 0, each * count, prices.Trend(name));
        var advice = OtherAdvice.For(facts, data.other, prices.InExalts, data.Age(leagueDay()).uniqueSellFrom);
        return advice == null ? "" : string.Join("|", advice.Verdict, advice.Title, (each * count).ToString(System.Globalization.CultureInfo.InvariantCulture), advice.Lines.FirstOrDefault() ?? "");
    }

    private string Slot(BaseItemType type)
    {
        var tags = (type.Tags ?? []).Concat(type.MoreTagsFromPath ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return data.goods.Keys.FirstOrDefault(k => k != "weapon" && tags.Contains(k))
            ?? (Weapons.Any(tags.Contains) ? "weapon" : null)
            ?? data.classSlots.GetValueOrDefault(PlainClass(type));
    }

    // "One Hand Mace" and "OneHandMace" are the same class
    private static string PlainClass(BaseItemType type) => (type.ClassName ?? "").Replace(" ", "").ToLowerInvariant();

    private OtherFacts ReadOther(Entity item, Mods mods, BaseItemType type)
    {
        var rarity = mods?.ItemRarity switch
        {
            ItemRarity.Magic => ItemKind.Magic, ItemRarity.Rare => ItemKind.Rare, ItemRarity.Unique => ItemKind.Unique, _ => ItemKind.Normal
        };
        int tier = item.GetComponent<ExileCore2.PoEMemory.Components.Map>()?.Tier ?? 0;
        var price = prices.Worth(item);
        OtherKind? kind = rarity == ItemKind.Unique ? OtherKind.Unique
            : tier > 0 ? OtherKind.Waystone
            : type.ClassName == TabletClass ? OtherKind.Tablet
            : price != null ? OtherKind.Priced
            : data.other.vendorClasses.Contains(PlainClass(type)) ? OtherKind.Junk
            : null; // quest items and the like
        if (kind == null) return null;
        bool locked = mods?.IsMirrored == true || item.GetComponent<Base>()?.isCorrupted == true;
        return new OtherFacts(kind.Value, rarity, locked, tier, mods?.ExplicitMods?.Count ?? 0, price, kind == OtherKind.Priced ? prices.Trend(type.BaseName) : "");
    }

    private static ItemFacts Read(Entity item, Mods mods, string slot, string baseName)
    {
        ItemKind? kind = mods.ItemRarity switch
        {
            ItemRarity.Normal => ItemKind.Normal, ItemRarity.Magic => ItemKind.Magic,
            ItemRarity.Rare => ItemKind.Rare, ItemRarity.Unique => ItemKind.Unique, _ => null
        };
        if (kind == null) return null;

        var explicits = (mods.ExplicitMods ?? []).Where(m => m.ModRecord?.AffixType is ModType.Prefix or ModType.Suffix)
            .Select(m => new ModFact(m.ModRecord.AffixType == ModType.Prefix, Stats(m))).ToList();
        var implicits = (mods.ImplicitMods ?? []).SelectMany(m => Stats(m).Keys).ToHashSet();
        bool locked = mods.IsMirrored || mods.IsSanctified || item.GetComponent<Base>()?.isCorrupted == true;
        return new ItemFacts(slot, kind.Value, mods.Identified || kind == ItemKind.Normal, locked, mods.ItemLevel, explicits, implicits, baseName);
    }

    private static Dictionary<string, int> Stats(ItemMod mod)
    {
        var stats = new Dictionary<string, int>();
        var names = mod.ModRecord?.StatNames;
        if (names == null || mod.Values == null) return stats;
        for (int i = 0; i < Math.Min(names.Length, mod.Values.Count); i++)
            if (names[i] != null) stats[names[i].MatchingStat.ToString()] = mod.Values[i];
        return stats;
    }

    public static void DrawSettings(CraftSettings s)
    {
        bool show = s.Show, town = s.OnlyInTown, vendor = s.ShowVendor;
        if (ImGui.Checkbox("Show advice when I hover an item (craft, sell or vendor)", ref show)) s.Show = show;
        if (ImGui.Checkbox("Hover advice only in town and hideout", ref town)) s.OnlyInTown = town;
        if (ImGui.Checkbox("Also say when to vendor an item", ref vendor)) s.ShowVendor = vendor;
        bool worn = s.SkipWorn;
        if (ImGui.Checkbox("Say nothing about gear I'm wearing", ref worn)) s.SkipWorn = worn;
        s.TitleSize = TextSize.Slider("Advice title", s.TitleSize);
        s.DetailSize = TextSize.Slider("Advice details", s.DetailSize);
    }
}
