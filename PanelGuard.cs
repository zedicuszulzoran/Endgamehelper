using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory;

namespace AtlasGuide;

/// <summary>Tells the plugin when a big game window is open, so it can get out of the way. The same file is in each of my plugins.</summary>
public static class PanelGuard
{
    public static bool GameWindowOpen(GameController game)
    {
        try
        {
            if (!game.InGame || game.IsLoading) return true;
            var ui = game.IngameState.IngameUi;
            return Open(ui.OpenLeftPanel) || Open(ui.OpenRightPanel) || Open(ui.WorldMap) || Open(ui.TreePanel) || Open(ui.AtlasTreePanel)
                || Open(ui.StashElement) || Open(ui.GuildStashElement) || Open(ui.NpcDialog) || Open(ui.TradeWindow) || Open(ui.SellWindow)
                || Open(ui.PurchaseWindow) || Open(ui.SettingsPanel) || Open(ui.MicrotransactionShopWindow) || Open(ui.ResurrectPanel)
                || ui.FullscreenPanels?.Any(Open) == true || ui.LargePanels?.Any(Open) == true;
        }
        catch { return false; } // the game is still changing screens
    }

    private static bool Open(Element e) => e is { IsVisible: true };
}
