# EndgameHelper

An ExileCore2 (Path of Exile 2) plugin that guides you through the 1.0 endgame.

## What it does

- **Overview:** your next step, your next core Atlas node, and points in each Atlas tree.
- **Roadmap:** a checklist from your first Waystones to your second mechanic.
- **Core tree:** suggested node order, starting paths and choice nodes.
- **Atlas tree route:** circles your next points on the open Atlas tree, joins them with lines and marks which option to pick. It only draws, and never clicks or spends points.
- **Mechanics:** pick a league mechanic and follow its money-making plan: what to set up once, what to do every map, Tablets, what to sell with live prices, and what to avoid. With ExileMaps, the route also favours maps that have it.
- **Make it yours:** change any strategy or add your own in the settings, choose which tabs show, set the colours, or edit copies of every guide file.
- **Masters:** how to unlock every Hilda, Doryani and Jado point, which Master to do next, and good picks for each. Steps tick themselves when you open a Master's window on the Atlas.
- **Hover advice:** hover any item in town or your hideout to see the next step: craft it, price check and sell it, or vendor it. Covers gear, uniques, waystones, tablets, currency and flasks. What counts as worth selling gets stricter as the league gets older.
- **Money:** the league day, what to farm next, and what to sell or hold today.
- **Text sizes:** a slider for every part, in pixels.
- Reads your Atlas points from the game when you open each tree.
- Only shows in your hideout and the endgame town, never in maps or the campaign.
- Gets out of the way when your stash or another big game window is open.
- Hides while you point at its text, so it never blocks your view. The tabs always work, and holding **Ctrl** keeps the whole panel up so you can tick boxes.

## Install

1. Download this repository (Code, then Download ZIP).
2. Put the files in `Plugins/Source/AtlasGuide` in your ExileCore2 folder. Keep the folder name `AtlasGuide`.
3. Start ExileCore2, press F12 and tick **EndgameHelper**.
4. Open your Atlas tree and click through each mechanic's tree once so it can read your points.

## Good to know

- Ritual and Temple both have 36 points and no name on screen, so set those two with the + and - buttons.
- The folder and settings file are still called AtlasGuide, the plugin's first name, so existing settings keep working.
- Prices come from the NinjaPricer plugin. Without it, advice still shows but says "price unknown".
- Sell and hold advice from past leagues needs a NinjaPricer version that provides `NinjaPrice.GetTrendText` and `NinjaPrice.GetLeagueDay`. With the standard NinjaPricer that part stays empty.
- Craft rules are in `craft.json` and the money plan is in `money.json`. The plan is written for an Ice Shot bow build.
- Strategies are in `mechanics.json` (checked 16 December 2026) and the other guide text is in `atlas.json`.
- To change them, use **Your own strategies** or **Your own guide files** in the settings. Your versions are saved in `config/AtlasGuide` and survive plugin updates. A guide file you've copied no longer gets updates until you delete the copy.
- The ExileMaps part needs a version that asks for `EndgameHelper.GetMechanics`. The standard ExileMaps ignores it.
