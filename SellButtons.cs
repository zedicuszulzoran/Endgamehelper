using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared;
using ExileCore2.Shared.Enums;
using Hexa.NET.ImGui;
using Graphics = ExileCore2.Graphics;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector4 = System.Numerics.Vector4;

namespace AtlasGuide;

public class SellSettings
{
    public bool Vendor { get; set; } = true;
    public bool PressAccept { get; set; }
    public bool Merchant { get; set; } = true;
    /// <summary>In Exalted Orbs. Known prices below this aren't worth selling once the league is a few days old.</summary>
    public float Smallest { get; set; } = 3f;
    public int SmallestAfterDay { get; set; } = 2;
    // Asking prices for gear nobody has a price for, by how many $ it gets
    public float AskOne { get; set; } = 5f;
    public float AskTwo { get; set; } = 10f;
    public float AskThree { get; set; } = 100f;
    public float ButtonSize { get; set; } = 74f;
    public bool SameSizeAsCheck { get; set; } = true;
    public int Pause { get; set; } = 80;
    public float MoveX { get; set; }
    public float MoveY { get; set; }
    public Vector4 VendorColor { get; set; } = new(1f, 0.45f, 0.35f, 1f);
    public Vector4 MerchantColor { get; set; } = new(1f, 0.82f, 0.25f, 1f);
    public float TipSize { get; set; } = TextSize.Default;
    public float MessageSize { get; set; } = TextSize.Default;
}

/// <summary>
/// Two buttons over the bag. One hands everything marked VENDOR to the vendor whose window is open. The other puts one item marked SELL
/// into the merchant tab that's open, with a price. Each works only when clicked, and holding the right mouse button stops it.
/// </summary>
public class SellButtons(GameController game, Graphics graphics, string folder, Func<Entity, Advice> advise, Func<Entity, double?> worth, Func<Entity, GearVerdict> rate, Action<string> log)
{
    private const int ButtonGap = 6, MessageSeconds = 8, MenuTimeoutMs = 2000;
    private const string Exalted = "Exalted";
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(500);
    private record Item(Entity Entity, int X, int Y, RectangleF Spot, string Name);

    private readonly OverlayButton _vendor = new(game, graphics, folder, "vendor.png"), _merchant = new(game, graphics, folder, "merchant.png");
    private Hand _hand;
    private SyncTask<bool> _running;
    private List<Item> _toVendor = [], _toList = [];
    private DateTime _refreshAt, _messageUntil;
    private string _message = "";

    // A player's stall is a different window, so it never counts as a vendor
    private bool VendorOpen => Visible(game.IngameState.IngameUi.SellWindow) || Visible(game.IngameState.IngameUi.SellWindowHideout) || Visible(game.IngameState.IngameUi.PurchaseWindow);
    private bool MerchantOpen => Visible(game.IngameState.IngameUi.OfflineMerchantPanel);
    private static bool Visible(Element e) => e is { IsVisible: true };

    public void Draw(SellSettings settings, RectangleF checkButton)
    {
        bool vendor = settings.Vendor && VendorOpen, merchant = settings.Merchant && MerchantOpen;
        if (game.IsLoading || checkButton.Width <= 0 || !Visible(game.IngameState.IngameUi.InventoryPanel) || !(vendor || merchant || _running != null)) { _running = null; return; }
        _hand ??= new Hand(game, () => settings.Pause);
        if (_running != null) TaskUtils.RunOrRestart(ref _running, () => null);
        else if (DateTime.Now >= _refreshAt) { _refreshAt = DateTime.Now + RefreshEvery; Sort(); }

        float size = settings.SameSizeAsCheck ? checkButton.Width : settings.ButtonSize;
        var spot = new RectangleF(checkButton.X + settings.MoveX, checkButton.Y - (size + ButtonGap) * 2 + settings.MoveY, size, size); // above the craft button
        if (vendor) Button(_vendor, spot, settings.VendorColor, settings, _toVendor, () => ToVendor(settings),
            ["VENDOR", $"Hands over {_toVendor.Count} item{(_toVendor.Count == 1 ? "" : "s")} marked VENDOR.", settings.PressAccept ? "Then it accepts the trade." : "In a trade window, you press accept yourself.", "Look at the red boxes first."]);
        if (merchant) Button(_merchant, spot, settings.MerchantColor, settings, _toList.Take(1).ToList(), () => ToMerchant(settings),
            ["PUT UP FOR SALE", _toList.Count == 0 ? "Nothing in your bag is worth listing." : $"{_toList[0].Name} for {Ask(_toList[0].Entity, settings)} ex.", _toList.Count > 1 ? $"{_toList.Count - 1} more after it." : "", "One item for each click, into the open tab."]);
        if (DateTime.Now < _messageUntil) Message(spot, settings);
    }

    private void Button(OverlayButton button, RectangleF spot, Vector4 tint, SellSettings settings, List<Item> items, Func<SyncTask<bool>> run, string[] tip)
    {
        var color = OverlayButton.ToColor(tint);
        button.Draw(spot, color, _running != null);
        if (_running == null && button.UnderMouse(spot))
        {
            foreach (var item in items) graphics.DrawFrame(item.Spot, color, 5);
            button.Tip(spot, color, settings.TipSize, tip.Where(t => t.Length > 0).ToArray());
        }
        if (!button.Clicked(spot) || _running != null) return;
        Sort(); // the bag can have changed since the last look
        _running = run();
    }

    private IEnumerable<Item> Bag() =>
        game.IngameState.ServerData.PlayerInventories[0].Inventory.InventorySlotItems.Where(s => s.Item is { IsValid: true }).OrderBy(s => s.PosX).ThenBy(s => s.PosY)
            .Select(s => new Item(s.Item, s.PosX, s.PosY, s.GetClientRect(), game.Files.BaseItemTypes.Translate(s.Item.Path)?.BaseName ?? "an item"));

    private void Sort()
    {
        var all = Bag().Select(i => (Item: i, Advice: advise(i.Entity))).Where(i => i.Advice != null).ToList();
        _toVendor = all.Where(i => i.Advice.Verdict == Verdict.Stop).Select(i => i.Item).ToList();
        _toList = all.Where(i => i.Advice is { Verdict: Verdict.Sell, Listable: true }).Select(i => i.Item).OrderByDescending(i => worth(i.Entity) ?? 0).ToList();
    }

    private bool StillThere(Item item) => Bag().Any(b => b.X == item.X && b.Y == item.Y && b.Entity.Address == item.Entity.Address);

    private async SyncTask<bool> ToVendor(SellSettings settings)
    {
        var items = _toVendor.ToList();
        if (items.Count == 0) { Say("Nothing in your bag is marked VENDOR."); return false; }
        if (!await _hand.WaitForRelease()) { Say("Stopped."); return false; }
        int done = 0;
        foreach (var item in items)
        {
            if (!VendorOpen) { Say($"The vendor closed. {done} handed over."); return false; }
            // Judged again right before the click, because this can't always be undone
            if (!StillThere(item) || advise(item.Entity)?.Verdict != Verdict.Stop) continue;
            if (!await _hand.Click(item.Spot, holdControl: true)) { Say($"Stopped. {done} handed over."); return false; }
            if (!await _hand.Until(() => !StillThere(item) || InOffer(item.Entity), MenuTimeoutMs)) { Say($"{item.Name} didn't move, so I stopped. {done} handed over."); return false; }
            log($"EndgameHelper: gave {item.Name} to the vendor.");
            done++;
        }
        var accept = new Element[] { game.IngameState.IngameUi.SellWindow, game.IngameState.IngameUi.SellWindowHideout }.OfType<SellWindow>().FirstOrDefault(Visible)?.AcceptButton;
        if (accept is not { IsVisible: true }) { Say($"{done} handed over."); return true; }
        if (settings.PressAccept) { await _hand.Click(accept.GetClientRect()); Say($"{done} sold to the vendor."); }
        else { _hand.MoveTo(accept.GetClientRect()); Say($"{done} in the window. Check them, then press accept."); }
        return true;
    }

    private bool InOffer(Entity item) =>
        new Element[] { game.IngameState.IngameUi.SellWindow, game.IngameState.IngameUi.SellWindowHideout }.OfType<SellWindow>().Where(Visible).Any(w => w.YourOfferItems?.Any(i => i.Item?.Address == item.Address) == true);

    /// <summary>What to ask: the known price, or a starting price by how good Equipment Check says it is.</summary>
    private int Ask(Entity item, SellSettings settings)
    {
        double price = worth(item) ?? rate(item).Tier switch { >= 3 => settings.AskThree, 2 => settings.AskTwo, _ => settings.AskOne };
        return (int)Math.Max(1, Math.Round(Math.Max(price, settings.Smallest)));
    }

    private async SyncTask<bool> ToMerchant(SellSettings settings)
    {
        if (_toList.FirstOrDefault() is not { } item) { Say("Nothing in your bag is worth listing."); return false; }
        if (!await _hand.WaitForRelease()) { Say("Stopped."); return false; }
        int ask = Ask(item.Entity, settings);
        if (!StillThere(item) || !MerchantOpen) { Say("Your bag changed. Click again."); return false; }
        if (!await _hand.Click(item.Spot, holdControl: true)) { Say("Stopped."); return false; }

        if (!await _hand.Until(() => Menu() != null, MenuTimeoutMs))
        {
            Say(StillThere(item) ? $"{item.Name} didn't go in. Is the tab full?" : $"{item.Name} went in, but no price box opened. Set about {ask} ex yourself.");
            return false;
        }
        if (Menu() is not { } menu) { Say("The price box closed. Set the price yourself."); return false; }
        if (!Text(menu.Currency).Contains(Exalted, StringComparison.OrdinalIgnoreCase)) { Say($"The price box isn't set to Exalted Orbs. Choose them, then type {ask}."); return false; }
        if (!await _hand.Type(menu.Amount.GetClientRect(), ask)) { Say("Stopped. Check the price."); return false; }
        if (!await _hand.Until(() => Digits(Text(menu.Amount)) == ask.ToString(), MenuTimeoutMs)) { Say($"The price should say {ask}. Check it, then confirm it yourself."); return false; }
        if (!await _hand.Click(menu.Apply.GetClientRect())) { Say("Stopped. Check the price."); return false; }
        await _hand.Until(() => Menu() == null, MenuTimeoutMs);
        log($"EndgameHelper: listed {item.Name} for {ask} ex.");
        Say($"{item.Name} is up for {ask} ex.");
        _refreshAt = default;
        return true;
    }

    private (Element Amount, Element Currency, Element Apply)? Menu()
    {
        var ui = game.IngameState.IngameUi;
        if (ui.AsyncItemRightClickPriceMenu is { IsVisible: true, PriceAmountInput: not null, ApplyButton: not null } a) return (a.PriceAmountInput, a.PriceCurrencyDropdown, a.ApplyButton);
        if (ui.ItemRightClickPriceMenu is { IsVisible: true, PriceAmountInput: not null, ApplyButton: not null } b) return (b.PriceAmountInput, b.PriceCurrencyDropdown, b.ApplyButton);
        return null;
    }

    private static string Text(Element e, int depth = 0) =>
        e == null || depth > 3 ? "" : (e.Text ?? "") + " " + string.Join(" ", (e.Children ?? []).Where(c => c.IsVisible).Select(c => Text(c, depth + 1)));
    private static string Digits(string text) => new(text.Where(char.IsDigit).ToArray());

    private void Say(string text) { _message = text; _messageUntil = DateTime.Now.AddSeconds(MessageSeconds); }

    private void Message(RectangleF spot, SellSettings settings)
    {
        using var _ = TextSize.Use(graphics, settings.MessageSize);
        var size = graphics.MeasureText(_message);
        var box = new RectangleF(spot.Left - size.X - 26, spot.Center.Y - size.Y / 2 - 5, size.X + 16, size.Y + 10);
        graphics.DrawBox(box, Color.FromArgb(235, 15, 17, 20));
        graphics.DrawText(_message, new System.Numerics.Vector2(box.X + 8, box.Y + 5), Color.White);
    }

    public static void DrawSettings(SellSettings s)
    {
        s.Vendor = Box("Show the vendor button while a vendor is open", s.Vendor);
        s.PressAccept = Box("Accept the vendor trade for me too", s.PressAccept);
        s.Merchant = Box("Show the put up for sale button while a merchant tab is open", s.Merchant);
        s.Smallest = Slider("Smallest sale worth making (ex)", s.Smallest, 0f, 50f, "%.1f");
        s.SmallestAfterDay = (int)Slider("That starts after league day", s.SmallestAfterDay, 0f, 30f);
        s.AskOne = Slider("First price for $ gear (ex)", s.AskOne, 1f, 100f);
        s.AskTwo = Slider("First price for $$ gear (ex)", s.AskTwo, 1f, 500f);
        s.AskThree = Slider("First price for $$$ gear (ex)", s.AskThree, 1f, 2000f);
        s.SameSizeAsCheck = Box("Sell buttons the same size as the green button", s.SameSizeAsCheck);
        s.ButtonSize = Slider("Sell button size (when not the same)", s.ButtonSize, 16f, 150f);
        s.Pause = (int)Slider("Pause between selling clicks (ms)", s.Pause, 30f, 500f);
        s.MoveX = Slider("Move the sell buttons left or right", s.MoveX, -2000f, 2000f);
        s.MoveY = Slider("Move the sell buttons up or down", s.MoveY, -2000f, 2000f);
        var vendor = s.VendorColor; var merchant = s.MerchantColor;
        if (ImGui.ColorEdit4("Vendor button colour", ref vendor, ImGuiColorEditFlags.NoInputs)) s.VendorColor = vendor;
        if (ImGui.ColorEdit4("Sale button colour", ref merchant, ImGuiColorEditFlags.NoInputs)) s.MerchantColor = merchant;
        s.TipSize = TextSize.Slider("Sell button tooltips", s.TipSize);
        s.MessageSize = TextSize.Slider("Sell button messages", s.MessageSize);
    }

    private static bool Box(string label, bool value) { ImGui.Checkbox(label, ref value); return value; }
    private static float Slider(string label, float value, float min, float max, string format = "%.0f") { ImGui.SliderFloat(label, ref value, min, max, format); return value; }
}
