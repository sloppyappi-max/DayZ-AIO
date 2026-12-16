# DayZ AIO

A Windows program for making DayZ (PC) mods without setting up a modding toolchain. Fill in what you
want, click **Build mod**, and you get a ready-to-use `@YourMod` folder with a packed `.pbo`.
Then test it in DayZ on your own PC from inside the program, edit the map, park ready-to-drive vehicles, run
airdrops, give yourself admin commands, tune events and the economy, or set up a modded server. In game, an
**F8 Test menu** lets you spawn anything, fly (**F7**), build bunkers, buildings and rock hills in a **Build
mode** made for building (**F6**: you fly, can't be hurt and the mouse builds), change how items look and work,
and save all of it back into your mod.

![Every page of DayZ AIO](docs/overview.png)

## Get it

1. On GitHub, open the repo's **Actions** tab → **DayZ AIO** → the newest run.
2. Download **DayZAIO-windows-x64** at the bottom, unzip it, and run `DayZAIO.exe`.

It's one file and needs nothing installed (it uses the Microsoft Edge WebView2 Runtime that comes with
Windows 10 and 11). Put it anywhere, for example on your desktop.

For testing, also install these free programs from **Steam → Library → Tools**:
**DayZ Server** (to run your mod locally) and **DayZ Tools** (to sign mods and convert textures).
DayZ AIO finds them and DayZ itself through Steam automatically.

**Used DayZ Mod Maker before?** That's this program's old name (up to version 2.7). The first time DayZ AIO starts, it
moves your settings, signing key, downloads and autosave from the old `DayZModMaker` folders in `%AppData%` and
`%LocalAppData%` to `DayZAIO` (close the old program first). If both folders already exist (both versions were
used), signing keys that are only in the old `keys` folder are copied across at every start, and **Build & export**
tells you if a mod has two different keys (see [Signing keys](#signing-keys)). Builds stay in
`Documents\DayZ Mod Maker` if that's where they already are. Your `.dzmod` projects open as before. To double-click them into DayZ AIO, click the button
on **Mod details** once more. You can delete the old `DayZModMaker.exe`.

## What you can make

| Page | What it does |
| --- | --- |
| **New items** | Clothing, backpacks, food, drinks, medical, tools, containers, melee, firearms and magazines based on a searchable list of about 85 vanilla items (or any class you type). Name, description, weight, inventory size, cargo space, health, warmth, stack size, food values, textures and loot spawns. Food and drinks can heal, add blood, reduce shock, cure sickness or stop bleeding. **Colour variants** makes a copy per colour with its own texture in one click. Raw config lines for anything else. |
| **Change vanilla** | Change config values of items already in the game, their loot spawns, and what they **spawn with** (a gun with a magazine, a bag with supplies; written to `cfgspawnabletypes.xml`). |
| **Loot editor** | Load your server's `types.xml` and edit any item's amount, minimum, lifetime, restock, spawn places and tier in a searchable table. Bulk actions on everything listed: multiply amounts, set lifetime, stop spawning, reset. Only the items you change go into your mod. |
| **Crafting** | Two-ingredient recipes. Each ingredient can be used up, lose some quantity, or be kept as a tool. |
| **Spawn loadout** | What fresh spawns get, including items inside items and a weapon with attachments in hands, custom **spawn points**, and starting fed and hydrated. |
| **Gameplay** | **Safe zones** (no damage, enter/leave messages, clear infected and animals), **airdrops** (a crate of loot lands at one of your drop points on a timer, with red smoke and an announcement; loot presets for military, medical, food, base building and car repair), kill feed with the weapon, join/leave messages, indestructible base walls and tents, restart warnings, unlimited stamina, no hunger/thirst, always the same time of day, locked weather, welcome message, rotating server messages. |
| **Vehicles** | **Ready-to-drive** cars and trucks at spots you choose (Ada 4x4, Olga 24, Gunter 2, Sarka 120, M1025, M3S truck, or any modded vehicle with your own parts list): every wheel, door and part fitted and every fluid full. Each spot gets a new one at server start when it's empty. |
| **Admin tools** | Chat commands for the Steam IDs you list: `/heal`, `/god`, `/tp x z`, `/goto`, `/bring`, `/spawn`, `/car`, `/time`, `/day`, `/night`, `/clear`, `/rain`, `/msg`, `/players`, `/pos`, `/kick`. Switch any of them off. Server only; every use is logged with the admin's Steam ID. **Settings in game**: let admins change your mod's settings while the server runs, in a settings window (F9 or another key) or by chat. See [Settings in game](#settings-in-game). |
| **Events** | Load your server's `events.xml` and change how many vehicles, helicopter crashes, wrecks, infected and animals spawn, their lifetime, or turn events off. Search, filter by kind, and change everything listed at once. Only the events you change go into your mod. |
| **Server settings** | `serverDZ.cfg` settings: server name, passwords, slots, first person only, crosshair, day and night speed, voice chat, respawn time. **Economy** settings from the mission's `globals.xml`: most infected and animals, login/logout timers, how long bodies and ruined items stay, flag timers, wear on new loot. **Load from** and **Save to** your local server. |
| **Map editor** | A zoomable map of Chernarus, Livonia, Sakhal or any other map. **Place** buildings and props (rocks and trees by model file, with size and exact height, so they can sit
sunk into the ground), **remove** map objects by class name or model, **clear an area** of trees, bushes, rocks and buildings, park **vehicles**, and add or drag **safe zones**, **spawn points** and **airdrop points**. **Q / E** turn the selected object or vehicle, **Ctrl+D** duplicates it, and **Measure** shows the distance between two points. Add a picture of the map once to see the terrain under the grid. Import placed and deleted objects from DayZ Editor (init.c or .json), or copy your placed objects back out as init.c. Changes are applied every time the server starts; the map's own files are never touched. |
| **Real-world map** | Pick any place on a globe (or search for it) and get a **new DayZ map of that place**: the real hills, valleys and coast, roads and trails where they really are, DayZ buildings standing in for the real ones, and real woods, rivers, lakes, fences and power lines. Then pack it, put it on your server and play it, all from the same page. See [The real-world map maker](#the-real-world-map-maker). |
| **Mod settings** | Change the settings of **the mods on your server**. Finds each mod's settings files in your server folder (`profiles\ModName\…`, the mission's mod folders such as `expansion`, and DayZ's own `cfggameplay.json`), says which mod each belongs to, and opens JSON files as a form: switches for on/off, boxes for numbers and words, lists you can add to, copy and reorder, and a search for any setting. The `settings.json` of a mod made here (with settings in game on) gets its own form: each setting with its name, a switch, number box (with its range), choice or list, the value the mod was made with, and **Reset** / **Reset all**. Other files open as text. Every file is checked before it's saved, the old version is kept (**Undo my last save**), and it won't save while the server runs (mods rewrite their files when it stops). Also links to the pages with your own mod's settings. |
| **Modded server** | Run a server with Workshop mods plus yours. Pick the map, add mods by Workshop link or from **the mods you've downloaded in Steam**, set the load order and which ones players need. **Set up my server** builds your mod and links each Workshop mod into the server folder (so Workshop updates reach the server), copies their keys, sets the map in `serverDZ.cfg` and writes a `start_server.bat` (port, CPU cores, restart after a crash or every few hours). Then **Start** it and **Play** on it from here. |
| **Custom code** | Your own Enforce Script for `3_Game`, `4_World` and `5_Mission`, with example snippets. This is how you make anything the other pages don't cover. |
| **Files & textures** | Add `.paa`, `.rvmat`, `.p3d`, `.ogg` or any file. **Convert PNG/TGA/JPG to .paa** with one click (needs DayZ Tools). |
| **Build & export** | Checks for mistakes (including misspelled class names once a `types.xml` is loaded), builds the mod into a folder, signs it for public servers, exports a `.zip`, or opens the DayZ Tools **Publisher** for the Steam Workshop. |
| **Test in DayZ** | **Quick test** does everything in one click: build, install on your local DayZ Server (with loot settings) and in your game, set the server up for local testing, restart the server, then start DayZ and join as soon as the server has really loaded. If the server crashes while loading a map made here, the app repairs the map and starts it once more. Under **More**: each step on its own, **Stop server**, live-refreshing logs with script errors picked out, plain DayZ with no mods, and **Undo server changes** (puts the backups back). Your test server also gets the **in-game Test menu** (below). |

Templates (**New from template…**) give a working starting point: clothing pack, PvP server essentials,
survival food & crafting, loot & stack rebalance, safe zone hub server, hardcore survival server,
medical & food effects pack, map edits, a modded server starter, vehicles + airdrops + admin, and a car meet server.

The menu is grouped: **Mod** (what goes in the mod), **Server** (how the server plays), **Map** (edit a map, or make
a new one from a real place) and **Finish** (build and test).

## The real-world map maker

**Map → Real-world map** makes a whole new DayZ terrain from a real place:

1. **Where**: turn the globe and click where the middle of your map should be, or search for a town, mountain or
   island. Pick a size from 2.5 km to 20 km across (Chernarus is 15 km). **Look at the real heights** shows the
   square's hills, valleys and coast on the globe before anything is made.

   The globe is a detailed map of the whole Earth that you can zoom right into a street:
   - **Satellite**: satellite pictures (10 m per pixel, so fields, woods, rivers and towns show, single houses don't),
     with every road, track and footpath from OpenStreetMap drawn on top (tracks and paths in bright dashes).
   - **Street map**: the OpenStreetMap map, with roads, tracks, footpaths, railways, buildings, woods, water,
     place names and shaded hills.
   - **3D terrain** (on by default): the real hills and valleys in 3D. Drag with the right mouse button to tilt and
     turn the view; the arrow at the top right turns it back to north.
   - **Simple globe**: the plain globe with coasts and borders, which needs no internet. It's also shown when the
     detailed one can't be (no internet, or graphics without WebGL 2), with a note saying why.

   Click to pick the middle of your map, or press Enter to pick the middle of the view.
2. **Name it**: the world name (also the mod `@Name` and the mission `dayzOffline.name`) and the name shown in game.
   Names DayZ itself uses (Chernarus, Enoch, Livonia, Sakhal and a few of its folders) are refused, so a new map can
   never replace an official one: a place called Enoch gets the name EnochMap.
3. **What goes on it**: roads, trails, buildings, forests, water, walls and fences, power lines; houses filled in
   along streets OpenStreetMap has no houses drawn on; yards like Bohemia's (the fences, sheds, wood piles, wrecks,
   bins and garden trees Bohemia put around the same building on its own maps); which maps' buildings and trees to
   use (Livonia, Sakhal and Nasdara's Takistan style, besides Chernarus); trees where the satellite picture shows
   them (woods OpenStreetMap hasn't drawn, also inside its big farmland shapes, tree rows, gardens and river banks: the picture is Sentinel-2 cloudless by
   EOX, about 7 to 10 m a pixel, and woods show dark green in it); street lamps along town streets and the bus stops,
   benches, playgrounds, fuel pumps and bins OpenStreetMap has; pavements, concrete forecourts and driveways; the
   ground's real colours from the same satellite picture (brown fields, dry meadows and green ones where they really
   are; roads keep their own colour); abandoned car wrecks along the roads and in car parks (the cars Bohemia left
   on its maps, from the building scan, each with its loot spots); how thick the woods are, how steep the
   hills, and a number that varies trees and look-alike buildings.

   **Every DayZ map's buildings and trees**: **Measure DayZ's buildings** starts your DayZ Server once on each DayZ
   map it has (Chernarus, Livonia, Sakhal, Nasdara: 10 to 30 minutes each). On each it measures every building, then
   looks over the whole map for how deep Bohemia sets each building into the ground, every kind of tree and bush, and
   what Bohemia placed around buildings. The maps are put together. When the map is made, a building's look counts
   as well as its size: Nasdara's mud-brick and stone houses are picked in dry lands (North Africa, the Middle East,
   Central Asia) and hardly anywhere else, Sakhal's are picked less often away from the far north, and nothing snowy
   is used in warm places. Sakhal's trees only grow in the north, Nasdara's only in dry lands. Buildings from other
   maps get their loot spots from that map's own mission.
4. **Make the map**: downloads the real heights ([AWS Terrain Tiles](https://registry.opendata.aws/terrain-tiles/))
   and the roads, buildings, water and land use ([OpenStreetMap](https://www.openstreetmap.org/copyright)), then
   builds the map: the height map, a ground texture painted from the land use with DayZ's own ground surfaces
   (grass, tall grass, forest floor, dirt, gravel, concrete, rock), roads made of DayZ road pieces, every real
   building replaced by the DayZ building closest to it in kind and size (turned the same way, on a levelled pad),
   woods of DayZ trees and bushes, lakes, rivers, the sea, place names, and a server mission made from
   your server's Chernarus mission (loot buildings, player spawns, vehicle and crash spots, infected and animal
   areas placed for the new map, and its own loot tiers). Downloads are kept, so making it again is faster.

**Loot tiers**: DayZ only spawns an item that has a tier (`<value name="Tier3"/>` in types.xml) in buildings standing
on land with that tier, so the tiers decide where the good loot is. The map maker works them out by itself and writes
the mission's `areaflags.map`: the land nearest the coast (or the map edge) and the player spawns is Tier 1, then
Tier 2 and Tier 3 further in, and military areas are Tier 4. It also marks DayZ's loot areas (Coast, Town, Village,
Farm, Industrial, Military, Hunting) from the real land use. Under the map's preview you can:

- Pick how the app draws the **boundaries**:
  - **Share of the land**: the **Tier 1 / Tier 2 sliders** set how much of the land each gets (counted from the
    coast and the spawns inland), or pick **Like DayZ**, **More good loot** or **Hardcore**.
  - **Distance from the coast** or **Distance from the spawns**: Tier 1 up to the first distance, Tier 2 up to
    the second, Tier 3 beyond, and Tier 4 from a third distance if you want (for example: everything more than
    6 km inland is Tier 4). Maps made before version 2.7 need making again to get the distances.
  - Turn **Military areas are Tier 4** and **soft edges** (where two tiers meet, both spawn) on or off.
- Draw **tier zones**: click the corners of an area to make a zone with a name and a tier (Tier 1–4 or No loot).
  Click the first corner again, double-click or press Enter to close it; while drawing, right-click takes back the
  last corner and Esc stops. Pick a zone to drag its corners
  (right-click removes one), rename it, change its tier, switch it off or delete it. Zones go over the worked-out
  tiers and are kept when you change the boundaries or make the map again.
- **Paint** Tier 1–4 or **No loot** with a brush, or **draw around an area** to fill it; Shift rubs out back to the
  worked-out tiers. Painting goes over everything. Undo, and see the tier, distances and areas under the mouse.
- See **lines where the tiers meet**, the **loot buildings** as dots, and how many loot buildings each tier has.
  A tier without buildings has nowhere to spawn its loot, and the page says so.
- **Show areas** to see the coast, towns, villages, farms, industry, military and hunting land.
- **Save loot tiers** writes `areaflags.map` into the map's mission and your server's copy of it.

### The 3D editor

**Edit in 3D** (under the map's preview) opens the map in a 3D editor, the way Bohemia's **Buldozer** (Terrain
Builder's 3D view) does, but inside the app and easier: fly over the real ground with its satellite colours, and see
every building, tree, rock, wall, road and pole as a simple shape of its real size. It's drawn to look like DayZ: a
hazy sky with clouds, the sun's shadows, houses with tiled roofs and windows, spruces and leafy trees, grass and rock
on the ground, and the sea with waves and a shore.

- **Looking round**: hold the right mouse button to look, with **W A S D** to fly (**Q** down, **E** up, **Shift**
  faster), or the arrow keys. The **mouse wheel** zooms to where the mouse is, the **middle button** pans,
  **Alt + drag** turns round the selection. **F** shows the selection, **Home** the whole map, **V** walks on the
  ground. Click the small map (bottom right) to go there.
- **Select** (Q): click an object, Shift or Ctrl + click to add or take away, drag for a box, Ctrl+A for everything
  in view. Drag a selected object to move it over the ground (Alt: up and down).
- **Move** (W), **Turn** (E) and **Size** (R) handles: arrows for east, north and up, a ring to turn, a handle to make
  plants and props bigger or smaller (buildings keep their real size, so doors, ladders and loot spots fit).
  **Snap** moves in grid steps (0.1–10 m) and turns in angle steps (1–90°); hold Ctrl to switch it for a moment.
  `[` and `]` turn by the step.
- **Inspector** (right): exact east, north and height, height above the ground, heading, pitch, roll and size;
  **On the ground**, **Level the ground under it** (a flat pad with a soft slope round it), **Select all like
  this**, **Copy beside**, **Make it a …** (swap the model for the one picked in the list) and **Delete**.
- **Place** (P): search the **Models** list (every DayZ building, tree, bush, rock, wall and prop the app knows; loot
  buildings are marked) and click the ground. Each one can get a random turn, and can tilt with the slope.
- **Trees** (B): paint mixed forest, conifers, leaf trees, bushes or rocks with a brush (size, how full, spacing).
  They keep away from buildings, roads and each other, and don't grow on steep ground or in water. Alt or
  **Erase** takes them away.
- **Ground** (T): raise, lower, smooth, flatten or **put back** the map maker's ground. Objects stay on the ground.
- **Undo and redo** everything (Ctrl+Z, Ctrl+Y); copy and paste at the mouse (Ctrl+C, Ctrl+V); Ctrl+S saves.
- **View**: hide or lock buildings, trees, bushes, rocks, walls, roads, power lines, water or other objects; how far
  objects are drawn; the **Light** (a clear day, overcast, morning mist or evening; only the look changes);
  **Shadows from the sun** (turn off if it feels slow); haze; a metre grid on the ground; changed objects shown in
  blue.

**Save** writes the changes into the map's own files: the world file, the grass shading where the ground changed,
the mission's loot spots (`mapgrouppos.xml`) and infected areas for moved, new and deleted buildings, and the
preview. Then **Play it in DayZ** again to have them in DayZ (it packs the map again, and makes the navigation mesh
again if you leave that ticked); the page says when that's needed. Your changes are also kept in the map's `editor` folder, so **making the map again keeps
them** (objects you moved or deleted are found again by their model and place). Changes made for another place,
size or hill height are set aside there instead of being lost, and **View → Undo all my 3D changes** puts the map
back as the map maker made it. For the official maps (Chernarus, Livonia, Sakhal), use **Build mode** in the in-game
Test menu instead.

Then, under **Put it in DayZ**, click **▶ Play it in DayZ**. One click does every step that isn't done yet: it packs
the map and installs it on your server and in DayZ, makes its navigation mesh (untick **Make the navigation mesh
too** to skip it), starts your DayZ Server on the map, waits until the server has really loaded it, and joins it with
DayZ. It asks once before a long step. If the server crashes while loading, the app repairs the map and starts it
again; if that isn't enough, it offers **Find and fix** (Debug page). If DayZ Tools' P: drive isn't ready, it offers
to open DayZ Tools and carries on by itself once P: is mounted. The checklist under the button shows each step, with
a button to do just that one:

- **Measure DayZ's buildings** (once): starts your DayZ Server for a few minutes with a small mission that measures
  every DayZ building and stops it again. Without it only the buildings whose sizes come with the app are used.
- **Pack and install**: needs **DayZ Tools** with the **P: work drive** mounted and the game data extracted (in
  DayZ Tools: Work Drive → Mount, then Extract Game Data). Converts the textures with ImageToPAA, packs `@Name` with
  Addon Builder (big maps take a long time), signs it with your key, and copies it and its mission to your DayZ
  Server and game folders.
- **Navigation mesh** (so infected and animals can find their way), done for you: **Make navmesh** writes an empty
  mission for the map, starts DayZ's diag build (`DayZDiag_x64.exe`, in your DayZ folder) as a server on it with
  its navmesh data server (`-startNavmeshDataServer`), waits until the map has loaded and the data server is open
  (port 36533), opens NavMeshGenerator from DayZ Tools and clicks **Generation → Connect Data Server** (and OK),
  **Generation → Generate** and **File → Save NavMesh** in it for you, then puts the navmesh in the map and packs and installs it again. These are
  the steps of [Bohemia's guide](https://community.bistudio.com/wiki/DayZ:Generating_navigation_mesh). Leave both
  windows alone until it's done; big maps take a long time. If a click doesn't work on your PC, the progress line
  says which menu to click yourself, and the app carries on as soon as the file is saved. Make it again after you
  make the map again (the page tells you).
- **Your DayZ Server**: **Start** runs your server on the map, **Join** starts DayZ on it.

Good to know:

- The 3D editor needs WebGL 2 (any graphics card from the last ten years; update the driver if it says no).
- This is new and **has not been tried in DayZ yet**: it is built from Bohemia's documented terrain formats and
  their terrain sample, and checked by tests here, but the first maps may need fixes. Start with a small map
  ([docs/testing-in-dayz.md](docs/testing-in-dayz.md) lists what to check, step by step).
- Maps are as good as the OpenStreetMap data of the place: towns that are well mapped come out best.
- `areaflags.map` is written in the layout of DayZ's own maps (worked out from Bohemia's published missions:
  4096 × 4096 cells from the south-west corner, one bit per flag in `cfglimitsdefinition.xml`'s order). Clicking
  through NavMeshGenerator is done with Windows UI Automation on menus named as in Bohemia's guide; if a DayZ Tools
  update renames them, you click them yourself and the rest still happens by itself.
- Map data © OpenStreetMap contributors, under the [ODbL](https://opendatacommons.org/licenses/odbl/): if you share
  a map, say so in its description. Coastlines and borders on the simple globe are from Natural Earth (public domain).
- The detailed globe: the street map is [OpenFreeMap](https://openfreemap.org)'s (© OpenMapTiles, data from
  OpenStreetMap), drawn with [MapLibre GL JS](https://maplibre.org) (BSD 3-Clause licence, `ui/js/vendor`). The
  satellite pictures are [EOxCloudless 2024](https://cloudless.eox.at) by EOX IT Services GmbH (contains modified
  Copernicus Sentinel data 2024), free for non-commercial use under
  [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/): don't sell pictures of them. The 3D terrain
  is the same AWS Terrain Tiles the map maker uses. The credits show at the bottom left of the globe (the **i**).

## The in-game Test menu

When you start your test server from DayZ AIO (**Quick test**, or **Start server** and **Play** on
**Test in DayZ** or **Modded server**), a second small mod, `@YourMod_Test`, is loaded with yours. In game,
press **F8** to open a menu with the same idea as this program, so you can try your mod while you play:

| Tab | What you can do |
| --- | --- |
| **Spawn** | Your mod's items, every weapon, magazine, piece of clothing, food, tool, vehicle, infected, animal and building in the game, from every map (Livonia and Sakhal ones are marked), with search. Put it in your hands, in your inventory, on the ground or where you're looking. Vehicles come with every part and full fluids. |
| **Map** | The map you're playing (Chernarus, Livonia, Sakhal or your own map), laid out like iZurvive: it fills the menu, with a km grid numbered 00, 01, 02… along the top and left, a red arrow for you that turns the way you face, and the coordinates and distance next to the mouse. The bar under it has your position, the 6-figure grid reference, height and heading. Drag to move, the wheel or **+** / **-** zoom. Click puts a yellow marker with a dashed line to it and how far it is; right-click removes it; double-click (or **Go to the marker**) teleports you there. **Follow me** keeps you in the middle while you move. It opens again as you left it. |
| **Player & world** | Heal, god mode, **fly** (or **F7**), stop bleeding, cure sickness, food and water, lose health or blood, fix legs, empty your inventory, kill yourself to test respawns. Set the time and weather (or freeze it). Teleport to where you look, to coordinates, to your safe zones, drop points, vehicle spots and spawn points, and back. Repair, damage, ruin, fill, empty, start or delete what you look at. Clear infected, animals, bodies, items or vehicles around you. |
| **Your mod** | Switch each of your mod's features off and on **live** (safe zones, airdrops, kill feed, admin commands, stamina, loadout, messages, locked time and weather and so on), and run things now instead of waiting for their timer: an airdrop, the restart warning, a server message, re-spawning the vehicles. |
| **Reset** | Put everything back **without restarting**: delete everything you spawned, time and weather back to normal, heal you and turn god mode off, turn all your features back on. Or all of it at once. |
| **Stats** | Exact numbers from the server for you and for what you're looking at, updated twice a second. |
| **Damage log** | Every hit you take or give: who, which body part, with what weapon and ammo, how much health, blood and shock it took, the distance, and what's left. |
| **Build** | Build on the map while you play. **Bunkers & military**, **Buildings**, **Walls & fences**, **Wrecks** and **Other objects** list every building and object in the game, from every map (Livonia and Sakhal ones are marked), with search. **Rocks & cliffs** and **Trees & bushes** list the game's rock and plant models. **Build it** starts **Build mode** (below) with a see-through copy that follows your aim. **Move**, **copy** or **delete** whatever you look at, yours or part of the map, **clear** trees, bushes and rocks (or everything) around you, and **undo**. **Build mode & tools** has Build mode on and off, a grid, the mouse wheel step, leaning with the slope and natural variety. |
| **Edit item** | Change what you hold or look at. **Looks**: pick a part of it and give it a colour, the texture of another version of the item (another hoodie colour, a gun's camo) or one of your mod's textures, live. **Condition**: pristine to ruined, quantity, hot to frozen, wet or dry, food stage, battery, live. **Settings for my mod**: weight, inventory size, room inside, capacity, stack size, magazine size, warmth, water absorbency, name, description, health and food values of your own items, or any other config value. |

**The stats overlay** stays on screen while you play (switch it with the button in the menu):

- **You**: health, blood (and blood type), shock, food, water, stamina, energy, heat comfort, wetness, bleeding
  wounds, broken legs, sicknesses and the effects working on you, god mode, what's in your hands (health,
  chamber, magazine), and your position.
- **What you look at**, up to 80 m away (players, infected, animals, vehicles, items, buildings): class name,
  distance, health of every damage zone and which zone you're aiming at, attachments and their health, items
  inside, quantity, temperature, wetness, food stage, when it despawns, and for vehicles speed, engine rpm, fuel,
  oil, coolant and brake fluid.
- **Last hits**: the newest lines of the damage log.

Only you can use it: the program reads your Steam ID from Steam on this PC (add more people's Steam64 IDs on
**Test in DayZ**). Everything is done by the server, so the numbers are the real ones. Config changes (an item's
weight or textures, loot settings) take a restart to show up; **Edit item** saves them for your mod and Quick test
does the restart. Turn it off on **Test in DayZ** if you don't want it. **Never put `@YourMod_Test` on a public server**: it
is only for your own test server, and the program only adds it there.

### Build mode (F6)

A mode made just for building. Press **F6** (or pick something in **F8 > Build**): you fly, nothing can hurt
you, and shooting, punching and raising your hands are switched off so the mouse is free to build.

| | |
| --- | --- |
| **Placing** | A see-through copy follows your crosshair, up to 300 m away, and sits on the ground, a floor or a roof. **Click** places it (click again for another), **right click** or **Delete** puts it away, the **mouse wheel** turns it (15° a notch, **Shift** + wheel 1°), **middle click** swaps to what you're looking at. |
| **Fine control** | Arrow keys turn it and raise it or **sink it into the ground**, **Ctrl** + arrows move it one step, `[` `]` tilt, `;` `'` lean, `-` `=` smaller or bigger (5% to 20 times), **End** straightens it, **Shift** for slow moves, **Insert** places too. |
| **Follow, line up, hold** | **Home** switches between following your aim, **lining up** right next to the last one (walls and fences in a row) and holding still. |
| **Nothing picked** | **Click** (or Insert) picks up what you look at to move it, yours or part of the map; **right** or **middle click** builds more of it; **Delete** deletes it. |
| **Any time** | **Page Up** / **Page Down** build the last things you placed again, **Backspace** undoes. |
| **Settings** (F8 > Build > Build mode & tools) | **Grid** 0.5, 1, 2 or 5 m (and the wheel lands on whole steps); **wheel step** 5°, 15°, 45° or 90°; **lean with the ground's slope**; **natural variety**, a random turn and size after each tree or rock. |

Press **F6** again to stop: you land on whatever is right below you. The bar at the bottom of the screen always
shows what you're placing, its angle, height and size, and the keys.

### Fly (F7)

Press **F7** (or **F8 > Player & world > Fly on / off**). **W A S D** fly where you look: look up to climb and
down to dive. **Shift** is fast (70 m/s), walking slow. **F7** again lands you on whatever is right below you.
If you leave the game while flying you're put on the ground first, so you never log back in up in the air.

DayZ uses **F1** to **F11** for gestures. While the Test mod runs, **F6**, **F7** and **F8** don't start
gestures, and no gesture starts while you fly or build.

### Building and editing in game, saved to your mod

Everything you build, move, delete or clear with **Build**, and every setting and look you save with **Edit
item**, is saved on your server straight away (`profiles\YourMod_Test\changes.json` in the server folder) and
put back if the server restarts before you've added it. **Test in DayZ** shows it under **Changes made in game**:
**Add to my mod** puts new objects (with their exact position, angle, size and height) in the **Map editor**,
removed map objects in its removals, your own items' settings and textures on **New items**, and changes to
vanilla items on **Change vanilla**. **Quick test** and **Build mod** add them for you, so the next build has
them. **Discard** throws them away.

Make hills, cliffs and mountains out of big rocks: build one, make it bigger, tilt it and sink it into the
ground, then overlap a few. Clear an area first to make room for a base or a bunker.

**What a mod can't change:** the ground itself. Its height, the holes and slopes, rivers, lakes and the painted
roads are baked into the map's own files (made with DayZ's Terrain Builder from the map's source). No mod can
raise or dig the ground of Chernarus, Livonia or Sakhal while the game runs, so this program doesn't pretend
to. What you can do instead is above: rocks shaped into hills and cliffs, sunk to any depth, cleared areas, and
any building, wall or bunker from any map. Roads made of objects (concrete slabs, runway pieces) can be placed
like any other object if you find one in the Buildings list.

Rocks, trees and bushes are placed by their model file (like `DZ\rocks\stone5.p3d`): DayZ only lets mods place
models from its own rocks and plants folders, so other buildings and props go in by class name. Changed
settings and textures on items, like any config change, need a restart (Quick test does it).

## Projects and files

- **Save** (Ctrl+S) writes a `.dzmod` project file. **Ctrl+Shift+S** saves a copy elsewhere.
  **Open…** (Ctrl+O) opens one (older `.dzmod.json` files open too). Recent projects are listed on **Mod details**,
  where one click makes Windows open `.dzmod` files with DayZ AIO when you double-click them.
  Textures and other files you added are stored inside the project file.
- **Undo / Redo** (Ctrl+Z / Ctrl+Y, or the buttons at the top) step back through every change. Inside a
  text box, Ctrl+Z undoes typing as usual.
- The window title shows ● when there are unsaved changes, and closing asks whether to save.
  Work is also autosaved, so nothing is lost if the PC crashes.
- Builds go to `Documents\DayZ AIO\<YourMod>` (change it on **Build & export**):

```
YourMod\
  @YourMod\addons\YourMod.pbo   the packed mod
  @YourMod\mod.cpp              launcher info
  @YourMod\keys\YourMod.bikey   after signing: server owners need this file
  source\YourMod\               config.cpp, scripts, data: the unpacked mod
  server\types.xml              loot settings
  server\cfgspawnabletypes.xml  what items spawn with
  server\events.xml             changed events (vehicles, crashes, infected, animals)
  server\globals_changes.xml    economy settings for the mission's globals.xml
  server\cfgeconomycore_snippet.xml, serverDZ_settings.cfg   for installing by hand
  server\start_server.bat       modded server: starts it with every mod in load order
  README.txt                    install, test, sign and publish steps
  YourMod.dzmod                 copy of the project
```

- Your private signing key is kept in `%AppData%\DayZAIO\keys`, never in the mod folder. Back it up:
  you need the same key to sign updates for servers that already have your `.bikey` (**Files on this PC** → **Back up my
  keys…** copies them to a folder you pick). See [Signing keys](#signing-keys).
- Settings (your DayZ folders, recent projects) are in `%AppData%\DayZAIO\settings.json`.

### Signing keys

A server only lets players join with a mod signed by the key whose `.bikey` is in its `keys` folder, so a mod keeps
the same key pair for good: the app makes `YourMod.biprivatekey` and `YourMod.bikey` once, the first time you sign,
and signs every later build with them. It never makes a new key for a mod that already has one: if
`YourMod.bikey` is lost but the private key is still there, it's put back from the last build's `@YourMod\keys`;
if that's gone too, signing stops and tells you instead of signing with a key your servers wouldn't accept.

If you used DayZ Mod Maker (the old name) and DayZ AIO on the same PC, both `%AppData%\DayZModMaker\keys` and
`%AppData%\DayZAIO\keys` can exist. At every start the app copies the key pairs that are only in the other folder
into the one in use (nothing in the old folder is changed or deleted). If one mod has a different key in each,
**Build & export** shows a warning once: the app keeps signing with the key your DayZ Server already has (or, if
the server has neither, the one already in use), and keeps the other one beside it as
`YourMod.biprivatekey.other-1` / `YourMod.bikey.other-1`. Give servers that have the other `.bikey` the one in use.

## What the program changes on your PC

Only when you click the button for it:

- **Install on server**: copies `@YourMod` and its key into the DayZ Server folder, copies the loot files
  (`types.xml`, `cfgspawnabletypes.xml`, `events.xml`) into `mpmissions\<mission>\yourmod_ce`, registers them in the
  mission's `cfgeconomycore.xml`, and changes the economy values you set in `mpmissions\<mission>\db\globals.xml`
  (a dated backup of each file is made first). Loot files you take out of the mod are taken off the server too.
  It only ever replaces folders it put there itself (it leaves a small `dzmm_installed.txt` / `dzmm_ce.txt` in them):
  if another mod already has an `@YourMod` or `yourmod_ce` folder (say your mod is called Trader and the server runs
  the Trader mod), that folder is left alone and the app asks you to give your mod another name.
- **Copy to DayZ**: copies `@YourMod` into the DayZ game folder (by the same rule: only its own folder is replaced).
- **Set up for local testing** (also part of Quick test): sets `verifySignatures = 0` in `serverDZ.cfg`, so an
  unsigned test mod can join (a dated backup is made first). Undo this before letting other players join that server.
- **Play** starts DayZ with BattlEye the same way the DayZ Launcher does: `DayZ_BE.exe 0 1 1 -exe DayZ_x64.exe ...`
  (BattlEye's starter in the DayZ folder). A DayZ server always runs BattlEye and kicks a game started without it
  ("BattlEye: Game restart required"), and joining again from that same game gets the same kick. Close DayZ before
  clicking Play; the app won't start a second copy. If the DayZ folder has no `DayZ_BE.exe`, Play goes through Steam
  instead (`steam.exe -applaunch 221100 ... -nolauncher -world=empty`).
- **Server settings → Save to my server**: writes the settings you filled in to `serverDZ.cfg`, and the economy
  settings to the mission's `db\globals.xml` (only values already in the file; backup first).
- **Modded server → Set up my server**: links each Workshop mod into the DayZ Server folder as `@ModName` (a
  directory junction to Steam's download folder; nothing is copied, and a real folder of the same name is left
  alone), copies each mod's `.bikey` into the server's `keys` folder, writes `start_server.bat` (an older one that
  differs is backed up), and sets `template` in `serverDZ.cfg` to the map you picked (backup first).
- **Undo server changes**: puts the newest backups of `serverDZ.cfg`, `cfgeconomycore.xml` and `globals.xml` back.
  Every change keeps its own dated backup, so clicking it again goes back one more change.
- **Stop server**: closes the DayZ Server started from your server folder.
- **Add to my mod** (also part of Build mod and Quick test): reads `profiles\YourMod_Test\changes.json` in the
  server folder, which the Test menu writes; then deletes it (server stopped) or writes `imported.json` next to it
  so the running server knows those changes are in the mod now. **Discard** does the same without adding them.
- **Open .dzmod files with DayZ AIO**: adds the file type for your Windows user only
  (`HKEY_CURRENT_USER\Software\Classes`).
- **Your folder** (Documents\DayZ AIO, or the one you picked): `Mods\<Mod>` for each build, `Maps\<Name>` for each
  real-world map, `Projects` for saved projects and `Read me.txt` explaining them. Older versions put builds at the top
  and maps in `Real maps`; the app moves them in when it starts (a folder with a file open stays where it is and is
  still used).
- **Real-world map**: maps are made in `Maps\<Name>` in your output folder, downloads are kept in
  `%AppData%\DayZAIO\map downloads`. **Measure DayZ's buildings** writes, for each DayZ map the server has, a scan mission
  (`mpmissions\dzaio_scan_<run>.<world>`, a copy of `mpmissions\dayzOffline.<world>` with the scan's `init.c`),
  `dzaio_scan_<run>.cfg` and a profile folder `dzaio_scan_<run>` into the server folder (a new name for each run, so nothing already there is ever written over or deleted), starts the
  server with them, and removes only those when it's done. The results are kept in
  `%AppData%\DayZAIO\dayz_buildings.json`; if the scan fails, the profile folder with the server's logs is kept. **Pack and install** copies the map's files to `P:\<Name>`
  (a folder of that name that this app didn't make is never replaced), puts `@Name` and its key on the server and
  in the game folder, replaces `mpmissions\dayzOffline.<name>` (so a new map starts with a fresh world; only a mission
  this app made: a map can't be named like one of DayZ's own, such as Enoch or Chernarus; the old copy, with the
  server's saved world in its `storage_1` folder, goes to the map's `backups` folder first, and the newest 3 are
  kept), and writes
  `dzmm_<name>.cfg`, a copy of your `serverDZ.cfg` with the map's mission. `serverDZ.cfg` itself isn't changed.
  **Save loot tiers** replaces `areaflags.map` in the map's mission and in `mpmissions\dayzOffline.<name>`.
  **Make navmesh** writes `mpmissions\dzaio_nav_<run>.<name>`, `dzaio_navmesh_<run>.cfg` and a profile folder
  `dzaio_navmesh_<run>` into the **game** folder (new names each run), runs `DayZDiag_x64.exe` with them and
  NavMeshGenerator, and removes only those when it's done (the profile with the logs is kept if it failed). The
  navmesh is taken only from `<name>.nm` saved after you started the run: first `P:\<Name>\navmesh\<name>.nm`, then
  a file of that exact name in `P:\<Name>`, NavMeshGenerator's folder, Documents, Desktop, Downloads or `P:\`
  (the newest one; never another map's navmesh, and never one still being written). It's saved to `P:\<Name>\navmesh`.
- **Mod settings**: only changes the files you save, and keeps each in its own text format (UTF-8 with or without a
  byte order mark, UTF-16, or an old Windows code page). Before each save the old version goes to
  `%AppData%\DayZAIO\settings backups`, kept apart for each server folder and mission, so **Undo my last save** only
  ever puts back that file's own versions (the last 20 of each file are kept). Closing the app with a settings file
  or loot tiers not saved asks first.

The app's window only ever shows its own page, which is built into the .exe; it doesn't load code from the
internet. The one thing it downloads is the Real-world map page's globe: the street map from OpenFreeMap
(`tiles.openfreemap.org`), and the satellite pictures (EOX) and heights (AWS), which the app downloads for the page
and keeps in `%AppData%\DayZAIO\map downloads` (the heights for good, so a place you looked at is quicker to make;
the pictures for 90 days). Making a map with **Trees from the satellite picture** or **Real colours from the
satellite picture** on downloads the satellite
pictures of the map's square the same way (from that copy when it has one). Like the place search, these requests carry only the app's name, no personal details.
Links open in your normal browser (web pages only), and the page can't open frames, start downloads or ask
for permissions such as the camera or your location. Under a strict content security policy it runs only its own
scripts, so text from a map search or a project file can never run as code. The only things it reads besides its own
files are the 3D editor's map files and those map tiles. The app takes requests only from that page, and every file it writes for the
page stays inside the folder it belongs in.

## Settings in game

On **Admin tools**, turn on **Settings in game** to put your mod's settings in the mod itself, so admins can change
them while the server runs, with no rebuild or restart. Every feature that has something to set takes part:
unlimited stamina, no hunger, kill feed, welcome message, join/leave messages, time of day, restart warnings, safe
zones, rotating messages, weather, spawn loadout, airdrops and the admin commands themselves. The card lists them all.

- **The settings window** (optional): admins press **F9** (or F10, F11, Home, End, Insert, Page Up/Down, Pause) for a
  window with the groups on the left and the settings on the right. Changed settings are shown in amber; type a value
  and press Enter (or **Set**), use **On / Off** for switches, **Reset** for one setting or **Reset all**. Only admins'
  games use the key (everyone else keeps their F-key gesture). The window makes the mod one that players load too.
  Without it, the settings add nothing for players to download.
- **Chat** (always): `/settings` lists the groups, `/get group` shows a group's settings, `/set name value` changes
  one, `/set name default` puts it back.
- **Who can**: the Steam64 IDs on Admin tools and on the card, plus any in `profiles\<ModName>\admins.txt`
  (one per line, read when the server starts). **Add my Steam ID** adds yours.
- **Where they're kept**: `profiles\<ModName>\settings.json`, written every time a setting changes. You can edit it
  on **Mod settings** while the server is stopped. When you change a value in DayZ AIO and build again, the new
  value replaces the one in the file (the file remembers which value it started from).
- Changes are checked (numbers are kept in their range, choices must be one of the options) and each one is logged in
  the server's script log with the admin's Steam ID.

## Help while you work

- **Hover over anything** (or reach it with Tab) and a short note says what it does: every button, field, switch,
  tab and menu entry, in the 3D editor too.
- **Files** (at the top): shows the files your mod is made of (config.cpp, types.xml and the rest) beside the page,
  updated as you change things. Click a file to read it, **Copy** to copy it, ✕ to hide them again. They're hidden
  until you click Files, and the app remembers. Pages that don't change your mod's files (Mod settings, Real-world
  map, Test in DayZ, Debug) have none to show.
- **Files on this PC** (in the menu under Finish): every file the app keeps or has put on your PC, with sizes and
  **Open** buttons. It checks that the mods it installed in DayZ Server and DayZ match your builds, finds leftovers,
  copies your signing keys somewhere safe (**Back up my keys…**) and cleans up old backups, old server logs and
  downloads. Your mods, maps, projects and keys are never removed by a clean-up.
- **Next**: a note at the top of each page says what to do next, with a button that does it: on an empty project,
  where to start; on a page with nothing in it yet, how to fill it; then fixing problems, building, saving and
  testing in game. On the Real-world map page it leads from picking a place to making, packing and playing the map.
  The ✕ hides these notes; **Show what to do next** on Mod details brings them back.
- **The check-up** (the chip at the top: **✓ Ready** or **⚠ 2 to fix**): when the app starts and whenever you come
  back to it, it looks for DayZ, DayZ Server and DayZ Tools in Steam, picks a server mission, repairs the missions of
  maps made by older versions, and notices when the last server start crashed or the P: drive isn't ready. What it
  can't fix by itself is listed with a button that does it (install in Steam, show where it is, Find and fix…).
- **Fixed by itself**: when a step fails for a reason the app knows (DayZ still open, the server still running, a
  folder not found, no mission picked, the internet dropping for a moment, a file in use, the mod not built or
  installed yet, the P: drive not mounted), it fixes that and tries the step again, and says so. Anything that
  closes DayZ or stops your server asks first.
- **Debug** (under Finish): when something goes wrong it shows where DayZ Server stopped while loading and why, its
  last log lines and crash files, the game's script errors and this app's own errors. Under **Fix a mission**:
  **Check and fix** reads every file of a mission, finds a loot file that can't be read or would crash the server,
  and fixes your own maps by itself (in seconds). **Find and fix a crash** starts DayZ Server by itself a few times
  on test copies of a map's mission, each with some of its files swapped for Chernarus's, until it knows which file
  makes the server crash; when it's the loot tiers file, it goes on to find which loot flag in it and where on the
  map, and when it's the loot spots file, which building. Then it puts in the fix for just that (the map keeps its
  own loot), after checking with one start of DayZ Server that the repaired map loads and making a backup; making
  the map again puts the fix in again. **Use Chernarus's …** is the fallback: it uses Chernarus's files for what was
  found. After a crash, the page shows **Find and fix it** at the top. **Copy report** copies all of it to send.

## Things to know

- **Textures** must be `.paa`, with sizes that are powers of two (512, 1024, 2048…).
- **Map edits**: placed objects only need the server, but removing or clearing map objects runs on both the
  server and each player's game (map objects are part of every PC's copy of the map), so a mod with removals
  becomes client + server. Class names to remove come from DayZ Editor, which shows them when you select an
  object. A cleared area keeps players, loot, vehicles and player-built bases.
- **Map pictures** are not included with the program. Add any top-down picture of the whole map (north up,
  edge to edge); it is kept on your PC per map.
- **Modded server**: players subscribe to the Workshop mods marked "Players need it". If your server checks
  signatures (`verifySignatures = 2`), sign your own mod first; Workshop mods come signed. To let friends join
  over the internet, forward UDP ports 2302–2305 and 27016 (or your port and the three after it) to your PC.
- **Loot editor** changes are written as a separate `types.xml` in your mod's own `_ce` folder, which overrides
  the server's entries for the same items. The server's own `db\types.xml` is never edited.
- **Vehicles** are saved by the server like everything else. One that's driven away stays where it was left; its
  spot gets a new vehicle at the next restart (the check runs a minute after the server starts, once saved vehicles
  have loaded). The vanilla random vehicles still come from `events.xml`.
- **Airdrops** use a sea chest by default (any container class works) and disappear after the time you set.
- **Admin commands** are read from chat on the server and only work for the Steam64 IDs you list (17 digits,
  starting 7656119). If two players share a name with an admin, nothing happens.
- **Events** you change are written to your mod's own `events.xml` in its `_ce` folder; the server's
  `db\events.xml` is never edited. Each event keeps everything you didn't change (children, positions, flags).
- **Safe zones and restart warnings** are checked by the server on a timer (every 2 seconds and from server
  start). The actual restart still comes from your host or restart tool.
- **Vanilla class and addon names** in the item catalog come from DayZ's config. If a game update renames
  something, the log on **Test in DayZ** names it; change it on the item's page or under
  Mod details → Extra required addons.
- **Generated scripts** use DayZ's vanilla script API (`modded class PlayerBase`, `MissionServer`,
  `PluginRecipesManager`, …). If an update changes one of those, the logs show the file and line.

## For developers

| Folder | What it is |
| --- | --- |
| `ui/` | The editor (HTML/CSS/JS): mod generator, PBO and ZIP packer, the map view (`js/map.js`), the real-world map page with its globe and loot tier painter (`js/realmap.js`; the detailed globe in `js/streetmap.js` with MapLibre in `js/vendor`, the simple one's coastlines in `js/earth.js`), the Mod settings page (`js/modsettings.js`), all pages. Built into the .exe. Also opens in a browser on its own, with zip download instead of the PC features. |
| `Desktop/` | The Windows program (WPF + WebView2). `Bridge.cs` handles the editor's requests: dialogs, files, Steam folders, DayZ Tools, launching DayZ; `RealMapBridge.cs` the real-world map, `NavMeshBridge.cs` the navmesh run (UI Automation for NavMeshGenerator), `ModSettingsBridge.cs` the Mod settings page. |
| `Core/` | File, Steam, Workshop, server-config, mod settings files (`ModSettings`), signing and log logic, with no UI. |
| `Core/RealMap/` | The real-world map maker: downloads (`GeoClient`), OpenStreetMap parsing, the world generator (`WorldGen*`), the terrain mod writer (`TerrainWriter`: world file, ground textures and materials, config), the mission (`MissionWriter`), loot tiers and `areaflags.map` (`LootTiers`), the building scan (`BuildingScan`), the navmesh server setup (`NavMesh`) and packing with DayZ Tools (`MapPacker`). |
| `Core.Tests/` | Tests for `Core` (`dotnet test Core.Tests`). |
| `tests/smoke.js` | Builds every template and checks the PBOs, the generated scripts and files, and the Test menu's messages; also that every command the page sends has a handler in `Desktop/`, and that the page needs nothing the app's content security policy blocks (`node tests/smoke.js`). |
| `docs/testing-in-dayz.md` | The tests that need DayZ itself on Windows: a mod on a local server, then a small real-world map, then bigger ones. |

Build the program on Windows:

```
dotnet publish Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```
