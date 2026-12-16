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
    public bool ShowOdds { get; set; } = true;
    public bool UseEquipmentCheck { get; set; } = true;
    public float TitleSize { get; set; } = TextSize.Default;
    public float DetailSize { get; set; } = TextSize.Default;
}

/// <summary>Live prices in Exalted Orbs, from the NinjaPricer plugin.</summary>
public class LivePrices(GameController game, OwnPrices own)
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
        if (result == null && !HasNinjaPricer) return own.Get(League, name); // not kept here, because it may still be downloading
        return _prices[name] = result;
    }

    private string League => game.IngameState.ServerData?.League;
    private bool HasNinjaPricer => game.PluginBridge.GetMethod<Func<BaseItemType, double>>("NinjaPrice.GetBaseItemTypeValue") != null;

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
            if (worth > 0) return worth;
            if (HasNinjaPricer) return null;
            var mods = item.GetComponent<Mods>();
            var name = mods is { ItemRarity: ItemRarity.Unique, Identified: true } ? mods.UniqueName : game.Files.BaseItemTypes.Translate(item.Path)?.BaseName;
            return own.Get(League, name) is { } each ? each * (item.GetComponent<Stack>()?.Size ?? 1) : null;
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
public class CraftAdvisor(GameController game, Graphics graphics, CraftData data, LivePrices prices, Func<int> leagueDay, CraftSettings settings, SellSettings selling)
{
    private const float Pad = 10f, Gap = 8f, LineGap = 2f;
    private const string TabletClass = "TowerAugmentation";
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(500);
    private static readonly Color Back = Color.FromArgb(240, 23, 26, 31), Dim = Color.FromArgb(255, 200, 203, 210);
    private static readonly string[] Weapons = ["weapon", "bow", "crossbow", "spear", "mace", "warstaff", "staff", "wand", "sceptre", "sword", "axe", "claw", "dagger", "flail", "talisman"];

    private long _lastItem;
    private DateTime _refreshAt;
    private Advice _advice;

    public void Draw()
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
        Box(tip, _advice);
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

    private void Box(RectangleF tip, Advice advice)
    {
        var accent = Accent(advice.Verdict);
        Vector2 title, text = Vector2.Zero;
        using (TextSize.Use(graphics, settings.TitleSize)) title = graphics.MeasureText(advice.Title);
        using (TextSize.Use(graphics, settings.DetailSize))
            foreach (var size in advice.Lines.Select(l => graphics.MeasureText(l))) text = Vector2.Max(text, size);
        float lineHeight = text.Y + LineGap;
        float width = Math.Max(title.X, text.X) + Pad * 2, height = title.Y + LineGap + advice.Lines.Count * lineHeight + Pad * 2;
        var window = game.Window.GetWindowRectangleTimeCache;

        var (x, y) = Placing.Find(tip, NoteOnScreen(), new Vector2(width, height), new Vector2(window.Width, window.Height), Gap);

        var box = new RectangleF(x, y, width, height);
        graphics.DrawBox(box, Back);
        graphics.DrawFrame(box, accent, 2);
        using (TextSize.Use(graphics, settings.TitleSize)) graphics.DrawText(advice.Title, new Vector2(x + Pad, y + Pad), accent);
        using (TextSize.Use(graphics, settings.DetailSize))
            for (int i = 0; i < advice.Lines.Count; i++)
                graphics.DrawText(advice.Lines[i], new Vector2(x + Pad, y + Pad + title.Y + LineGap + i * lineHeight), Dim);
    }

    // Equipment Check's note about the same item, so the two never overlap
    private static RectangleF? NoteOnScreen()
    {
        var note = ImGuiP.FindWindowByName("##equipmentcheck_gear");
        unsafe { if (note.Handle == null || (!note.Active && !note.WasActive)) return null; }
        return new RectangleF(note.Pos.X, note.Pos.Y, note.Size.X, note.Size.Y);
    }

    private readonly ModPool _pool = new(game);

    /// <summary>The smallest sale worth making today, in Exalted Orbs. 0 in the first days of a league.</summary>
    public double Smallest => leagueDay() > selling.SmallestAfterDay ? selling.Smallest : 0;

    /// <summary>What Equipment Check thinks, or nothing when that plugin isn't there.</summary>
    public GearVerdict Rate(Entity item)
    {
        if (!settings.UseEquipmentCheck) return GearVerdict.None;
        try
        {
            var parts = game.PluginBridge.GetMethod<Func<Entity, string>>("EquipmentCheck.GetVerdict")?.Invoke(item)?.Split('|');
            return parts is { Length: 2 } ? new GearVerdict(int.Parse(parts[0]), parts[1] == "1") : GearVerdict.None;
        }
        catch { return GearVerdict.None; } // it is still loading
    }

    private Advice WithOdds(Advice advice, Entity item, ItemFacts gear)
    {
        if (advice is not { Verdict: Verdict.Craft } || gear.Kind == ItemKind.Rare && gear.Mods.Count == 0) return advice;
        int most = gear.Kind == ItemKind.Rare || advice.Uses?.Contains(data.regal) == true ? gear.Slot == "jewel" ? 2 : 3 : 1;
        bool prefixOpen = gear.Mods.Count(m => m.IsPrefix) < most, suffixOpen = gear.Mods.Count(m => !m.IsPrefix) < most;
        var chance = Odds.OfGood(_pool.For(item), data.goods[gear.Slot], data.Age(leagueDay()).rollScale, prefixOpen == suffixOpen ? null : prefixOpen);
        if (chance is not { } c) return advice;
        var lines = advice.Lines.ToList();
        if (settings.ShowOdds)
        {
            var cost = advice.Uses is { Length: > 0 } uses ? prices.InExalts(uses[^1]) : null;
            lines.Insert(Math.Min(1, lines.Count), $"About {c:P0} to add a good one" + (cost is { } ex && c > 0 ? $", so about {ex / c:0.#} ex for each hit (estimate)" : " (estimate)"));
        }
        return advice with { Lines = lines, Chance = c };
    }

    private Advice WithEquipmentCheck(Advice advice, Entity item)
    {
        if (advice == null) return null;
        var rating = Rate(item);
        if (rating.Better && advice.Verdict is Verdict.Stop or Verdict.Sell) return new Advice(Verdict.Check, "PRICE CHECK: COULD BE AN UPGRADE", ["Equipment Check rates it above what you're wearing."]);
        if (rating.Tier > 0 && advice.Verdict == Verdict.Stop) return new Advice(Verdict.Sell, "PRICE CHECK AND SELL", [$"Equipment Check gives it {new string('$', rating.Tier)} for other players.", advice.Lines.FirstOrDefault() ?? ""]) { Listable = true };
        return advice.Verdict == Verdict.Sell ? advice with { Listable = true } : advice;
    }

    public Advice Advise(Entity item)
    {
        data.other.stackSellFrom = Smallest;
        var type = game.Files.BaseItemTypes.Translate(item.Path);
        if (type == null) return null;
        var mods = item.GetComponent<Mods>();
        var slot = mods == null || mods.ItemRarity == ItemRarity.Unique ? null : Slot(type);
        if (slot != null) return Read(item, mods, slot, type?.BaseName) is { } gear ? WithEquipmentCheck(WithOdds(CraftAdvice.For(gear, data, prices.InExalts, leagueDay()), item, gear), item) : null;
        if (ReadOther(item, mods, type) is not { } other) return null;
        var advice = OtherAdvice.For(other, data.other, prices.InExalts, Math.Max(Smallest, data.Age(leagueDay()).uniqueSellFrom));
        return other.Kind == OtherKind.Unique ? WithEquipmentCheck(advice, item) : advice;
    }

    /// <summary>"Sell|USE IT OR SELL IT (12 ex)|12.3|why" for this many of a stackable item, or empty when its price isn't known.</summary>
    public string StackAdvice(string name, int count)
    {
        if (prices.InExalts(name) is not { } each) return "";
        data.other.stackSellFrom = Smallest;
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
        bool odds = s.ShowOdds, check = s.UseEquipmentCheck;
        if (ImGui.Checkbox("Show the rough odds of each craft", ref odds)) s.ShowOdds = odds;
        if (ImGui.Checkbox("Use Equipment Check's rating too, when that plugin is on", ref check)) s.UseEquipmentCheck = check;
        s.TitleSize = TextSize.Slider("Advice title", s.TitleSize);
        s.DetailSize = TextSize.Slider("Advice details", s.DetailSize);
    }
}
