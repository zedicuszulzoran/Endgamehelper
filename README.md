# EndgameHelper

An ExileCore2 plugin for the Path of Exile 2 endgame. It tells you what to do next, ticks it off when you've done it, and helps you craft and sell what you pick up.

**It works by itself.** Everything it needs is built in, prices included.

![What it shows](docs/features.png)

## Best features

- **Reads like a quest.** Your next steps sit under the game's own quest list: a gold name and one short goal. The full guide is behind a small **Guide** button.
- **Ticks itself.** Roadmap steps, Atlas nodes, Masters and kills are read from the game.
- **Atlas route.** Your next point is circled on the open Atlas tree, with the option to pick on choice nodes.
- **The right Master.** Pick what you're farming, and it names the Master that suits it and squares the options to take.
- **No more wasted red maps.** With no Tablet in the map device, the start button is covered. Hold **Ctrl** to run the map anyway.
- **Crafts for you.** One click takes an item through its steps until it's worth selling or not worth any more orbs. You set which currency it may use, the most to spend and the worst odds to accept.
- **Sells for you.** One button gives the junk to a vendor. Another puts an item in your merchant tab with a price.
- **Hover advice.** Craft it, sell it, use it or vendor it, with live prices and rough odds.
- **Every part has its own switch**, and one switch hides it all. Text sizes, colours and positions can be changed too.

## Install

1. Download [AtlasGuide.zip](AtlasGuide.zip) and unzip it into `Plugins/Source` in your ExileCore2 folder. You should end up with `Plugins/Source/AtlasGuide`. Keep that folder name.
2. Start ExileCore2, press F12 and tick **EndgameHelper**.
3. Open your Atlas tree and click through each mechanic's tree once, so it can read your points.

You can also add this repository's address in PluginUpdater.

## Good to know

- **Odds are estimates.** The game hides the real modifier weights. The plugin reads which modifiers an item can get, counts each kind the same and treats higher tiers as rarer.
- **Automatic clicks** only start when you click a button, and holding the right mouse button stops them. The vendor button leaves the final accept to you unless you change that.
- **Vendor and merchant buttons are new.** Try them with cheap items first.
- Steps the game doesn't show, such as "Buy 5 Logbooks", still have to be ticked by hand. If you untick a box, it stays unticked.
- Ritual and Temple both have 36 points and no name on screen, so set those two with the + and - buttons.
- If a Master's options don't get squares, the plugin saves `master_options_<name>.txt` in `config/AtlasGuide`. Send me that file and I can fix it.
- The guide shows in your hideout and the endgame town, never in maps or the campaign.
- The money plan is written for an Ice Shot bow build. You can edit it, like every other guide file, from the settings.
- The folder and settings file are still called AtlasGuide, the plugin's first name, so existing settings keep working.
- ExileCore2 reads the game's memory and this plugin can click for you. Both are against the game's terms, so use it at your own risk.

## Better with these, but not needed

| Plugin | What it adds |
|---|---|
| NinjaPricer | Its prices are used instead of the built-in ones. [My version](https://github.com/zedicuszulzoran/NinjaPricer) also adds sell or hold advice from past leagues |
| Map Profit | Your own loot record: ex an hour, best earners and best maps |
| Equipment Check | A second opinion before anything goes to a vendor. Copy `extras/VerdictBridge.txt` into its folder as `VerdictBridge.cs` |
| [My ExileMaps](https://github.com/zedicuszulzoran/ExileMaps) | Prefers maps with the mechanic you're farming |
