// Explanations on hover: rest the mouse on any button, field, switch, tab or menu entry (or reach it with Tab) and a
// short note says what it does. The note comes from the control itself (data-tip or title), the hint under its field,
// or the list below (keyed by the control's id or data attributes), so pages only need to say it once.
(function () {
  'use strict';
  // page menu
  const SEC = {
    mod: 'Your mod\'s name, author and version, and a start page with what each part of the app does.',
    items: 'Add your own items: clothing, backpacks, weapons, food, tools and containers, with their names, stats and textures.',
    tweaks: 'Change DayZ\'s own items: stack sizes, weights, cargo space, or guns that spawn with a magazine.',
    crafting: 'Recipes: combine two items to make something new.',
    scripts: 'Your own Enforce Script code, added to the mod as it is (for things the app has no page for).',
    assets: 'Files the mod needs: textures (.paa), models and anything else, packed into the mod.',
    gameplay: 'Server rules: safe zones, kill feed, raid protection, restart warnings, stamina, locked time and weather, airdrops.',
    loadout: 'What fresh spawns start with, and where on the map they spawn.',
    vehicles: 'Cars and boats that spawn on the map, with their parts filled in.',
    admin: 'Chat commands for admins (teleport, heal, spawn items, god mode…), and which Steam IDs may use them.',
    loot: 'Load your server\'s types.xml and change how much of anything spawns, where and for how long.',
    events: 'Load events.xml: how many cars, heli crashes, infected hordes and animals the server keeps on the map.',
    server: 'serverDZ.cfg and globals.xml: server name, slots, first person, day and night speed, zombie and loot counts.',
    modded: 'Start a server with Workshop mods (CF, Expansion…) next to yours, in the right order.',
    modsettings: 'Edit the settings files of every mod on your server (JSON and XML), with a backup before each save.',
    world: 'Place buildings and objects on Chernarus or Livonia, or remove the game\'s own, with a map you can click.',
    realmap: 'Make a whole new DayZ map from any real place: real hills, roads, buildings, woods and water.',
    build: 'Check the mod for mistakes and build it: a ready @mod folder with packed .pbo files, or a .zip.',
    test: 'Start DayZ and a local test server with your mod, to try it in game.',
    debug: 'What went wrong and where: the server\'s and the game\'s logs, crash files, the app\'s own errors and a report to copy.',
    storage: 'Every file DayZ AIO keeps or put on your PC, where it is and how big, with clean-ups and a copy of your signing keys.',
  };
  // controls by id or data attribute value (numbers in keys like items.3.name are written *)
  const TIPS = {
    '#template': 'Start a new project from a ready-made example mod. Your current project is replaced (it asks first if it isn\'t saved).',
    '#undoBtn': 'Take back your last change (Ctrl+Z).',
    '#redoBtn': 'Do again what you took back (Ctrl+Y).',
    '#openBtn': 'Open a project you saved before (.dzmod file).',
    '#saveBtn': 'Save this project as a file, to work on it later or share it (Ctrl+S).',
    '#buildBtn': 'Build the mod: checks it, then makes the @mod folder with packed .pbo files (or a .zip in the browser).',
    '#copyBtn': 'Copy the file shown here, to paste it somewhere else.',
    '#filesClose': 'Hide the files. The Files button at the top shows them again.',
    'act:fs-refresh': 'Look through the folders again (after you changed something outside the app).',
    'act:fs-keys': 'Copy your signing keys to a folder you pick (a USB stick or a cloud folder is best), so another PC can sign your mods the same way.',
    'act:fs-remove': 'Remove this for good. Only things DayZ AIO made can be removed here.',
    'act:fs-clean=all': 'Removes leftovers of stopped jobs, the old backups of server files (the first and newest are kept) and server logs older than a week.',
    'act:fs-clean=leftovers': 'Removes what a stopped scan, navmesh or check left in your folders.',
    'act:fs-clean=backups': 'Keeps each server file\'s first backup (how it was before DayZ AIO) and its newest ones, and removes the rest.',
    'act:fs-clean=logs': 'Removes DayZ Server\'s logs older than a week. The newest stay for the Debug page.',
    'act:fs-clean=downloads': 'Removes the downloaded heights, map data and satellite pictures. The next map you make downloads them again.',
    'act:fs-clean=modbackups': 'Removes Mod settings backups older than a month.',

    // Mod details
    'k:meta.author': 'Your name or your group\'s. Written into the mod\'s config.cpp and README.',
    'k:meta.version': 'The mod\'s version, like 1.0. Change it when you publish an update so players can tell them apart.',
    'k:meta.description': 'A few words about the mod, for its README and the Workshop description.',
    'act:open-recent': 'Open this project again.',
    'act:associate': 'Make Windows open .dzmod project files with DayZ AIO when you double-click them.',
    'act:go': (el) => SEC[el.dataset.v] || 'Go to that page.',
    'ms:go': (el) => 'Go to the ' + (el.firstChild ? el.firstChild.textContent.trim() : '') + ' page: ' + (SEC[el.dataset.v] || ''),
    'ms:reload': 'Look through your server folder for settings files again (after you added or changed mods).',
    // lists of things on the left of a page
    'act:sel-item': 'Show this item to edit it.',
    'act:sel-ov': 'Show this change to edit it.',
    'act:sel-rec': 'Show this recipe to edit it.',
    'act:add-item': 'Add a new item to your mod. You pick what kind of item it\'s based on.',
    'act:add-ov': 'Change one of DayZ\'s own items (by its class name).',
    'act:add-rec': 'Add a crafting recipe: two items combined into something new.',
    'act:dup-item': 'Make a copy of this item to start a similar one.',
    'act:del-item': 'Delete this item from your mod.',
    'act:del-ov': 'Remove this change: the vanilla item stays as DayZ made it.',
    'act:del-rec': 'Delete this recipe.',
    // New items
    'on:base': 'The DayZ item yours is based on. It gets its model, animations and behaviour; you change the rest.',
    'k:items.*.displayName': 'The name players see in their inventory.',
    'k:items.*.description': 'The text players see when they look at the item.',
    'k:items.*.weight': 'How heavy it is, in grams (1000 g = 1 kg).',
    'k:items.*.sizeW': 'How many inventory slots wide it is.',
    'k:items.*.sizeH': 'How many inventory slots high it is.',
    'k:items.*.cargoH': 'How many rows of storage it has inside (0 for none).',
    'k:items.*.cargoW': 'How many columns of storage it has inside (0 for none).',
    'k:items.*.health': 'How much damage it takes before it\'s ruined.',
    'k:items.*.heat': 'How warm it keeps the player, from 0 (not at all) to 1 (very).',
    'k:items.*.textures.*': 'The texture (.paa) for this part of the model, as a path inside your mod, like MyMod\\data\\hoodie_co.paa.',
    'act:tex-add': 'Add another texture slot (some models have more than one part to colour).',
    'act:tex-del': 'Remove the last texture slot.',
    'act:tex-fill': 'Use the texture of slot 1 for every slot.',
    'k:items.*.nutrition.energy': 'How much energy (kcal) eating all of it gives.',
    'k:items.*.nutrition.water': 'How much water (ml) eating or drinking all of it gives.',
    'k:items.*.effects.bleeding': 'Using it stops the player bleeding.',
    'k:items.*.extra': 'Lines added to this item\'s class in config.cpp as they are, for settings the app has no field for.',
    '#varNames': 'Colour names, comma separated (like Red, Blue, Black). Each makes a copy of the item with that name.',
    '#varTex': 'The texture path for the copies; write {colour} where the colour name goes, like MyMod\\data\\hoodie_{colour}_co.paa.',
    'act:variants': 'Make a copy of this item for each colour above, with its own name and texture.',
    // spawning (items and changed vanilla items)
    'k:items.*.spawn.restock': 'How long the server waits before spawning more of it after some are taken, in seconds.',
    'k:overrides.*.spawn.restock': 'How long the server waits before spawning more of it after some are taken, in seconds.',
    'k:items.*.spawn.category': 'The loot category (types.xml): which spawn spots in buildings it may use.',
    'k:overrides.*.spawn.category': 'The loot category (types.xml): which spawn spots in buildings it may use.',
    'k:items.*.spawn.cost': 'Which spawns first when the server tops up loot: higher spawns sooner (100 is normal).',
    'k:overrides.*.spawn.cost': 'Which spawns first when the server tops up loot: higher spawns sooner (100 is normal).',
    'k:items.*.spawn.usage': (el) => 'Spawns in ' + el.dataset.v + ' buildings and places (a usage flag in types.xml). Tick every kind of place it should be found in.',
    'k:overrides.*.spawn.usage': (el) => 'Spawns in ' + el.dataset.v + ' buildings and places (a usage flag in types.xml). Tick every kind of place it should be found in.',
    'k:items.*.spawn.value': (el) => el.dataset.v === 'Unique' ? 'Spawns only in the map\'s special places (the Unique tier).' : 'Spawns in ' + el.dataset.v.replace('Tier', 'tier ') + ' areas: tier 1 is the coast and towns, tier 4 the far military bases.',
    'k:overrides.*.spawn.value': (el) => el.dataset.v === 'Unique' ? 'Spawns only in the map\'s special places (the Unique tier).' : 'Spawns in ' + el.dataset.v.replace('Tier', 'tier ') + ' areas: tier 1 is the coast and towns, tier 4 the far military bases.',
    'k:items.*.spawn.cargo': 'Items that spawn inside it, one class name per line (with a chance, like Rag 0.5).',
    'k:overrides.*.spawn.cargo': 'Items that spawn inside it, one class name per line (with a chance, like Rag 0.5).',
    'k:items.*.spawn.attach': 'Items that spawn attached to it, one class name per line (with a chance, like Mag_AKM_30Rnd 0.5).',
    'k:overrides.*.spawn.attach': 'Items that spawn attached to it, one class name per line (with a chance, like Mag_AKM_30Rnd 0.5).',
    // Change vanilla
    'k:overrides.*.cls': 'The class name of the DayZ item to change, like AKM or Hatchet.',
    'k:overrides.*.section': 'Where DayZ defines the item: CfgVehicles for most items, CfgWeapons for guns, CfgMagazines for magazines and ammo boxes.',
    'k:overrides.*.parent': 'The class the item is based on in DayZ (needed to change it without breaking it). Filled in for known items.',
    'k:overrides.*.addon': 'The DayZ addon the item comes from, so your change loads after it. Filled in for known items.',
    'k:overrides.*.props': 'The config.cpp values to change, one per line, like weight = 500;. The buttons below add common ones.',
    'act:ins-prop': (el) => 'Add the line ' + el.dataset.v + ' to the values to change, then edit the number.',
    // Crafting
    'k:recipes.*.name': 'The recipe\'s name in the player\'s crafting menu.',
    'k:recipes.*.ing.*.use': 'What happens to this ingredient when crafting: used up, some of its quantity used, or kept like a tool.',
    'k:recipes.*.ing.*.amount': 'How much of its quantity is used (for things like rags or water bottles).',
    'k:recipes.*.count': 'How many of the result crafting makes.',
    'k:recipes.*.seconds': 'How long crafting takes, in seconds.',
    'k:recipes.*.instant': 'Craft at once, without the crafting animation.',
    // Custom code
    'k:scripts.game': 'Enforce Script for the game module (3_Game): settings classes and code both the server and players run early.',
    'k:scripts.world': 'Enforce Script for the world module (4_World): items, players and the things in the world.',
    'k:scripts.mission': 'Enforce Script for the mission module (5_Mission): server start, players connecting, menus.',
    '#snip-game': 'Ready-made examples for the game module.',
    '#snip-world': 'Ready-made examples for the world module.',
    '#snip-mission': 'Ready-made examples for the mission module.',
    'act:snip': 'Add the chosen example to the end of this code, to change to your needs.',
    // Files & textures
    'act:convert': 'Turn pictures (PNG, TGA, JPG) into DayZ\'s .paa textures with DayZ Tools, and add them to the mod.',
    // Gameplay
    'k:features.tentsNoDamage': 'Tents and other things players put down can\'t be damaged or destroyed.',
    'k:features.weather': 'The weather on your server: changing as normal, or always the same.',
    'k:features.time.mode': 'Normal days and nights, or the clock stopped at one time of day.',
    'k:features.welcome.enabled': 'Show players a message on screen when they join.',
    'k:features.welcome.title': 'The heading of the welcome message.',
    'k:features.welcome.seconds': 'How long the welcome message stays on screen.',
    'k:features.broadcast.title': 'The heading shown above each repeated message.',
    'k:features.broadcast.minutes': 'How often a message is shown to everyone.',
    'k:features.broadcast.messages': 'The messages, one per line; they are shown in turn.',
    'k:features.zones.god': 'Players inside a safe zone take no damage.',
    'k:features.zones.message': 'Tell players on screen when they walk into or out of a safe zone.',
    'k:features.zones.list.*.name': 'The zone\'s name, shown to players entering it.',
    'k:features.zones.list.*.pos': 'The middle of the zone, as x z map coordinates (from the Map editor or iZurvive).',
    'k:features.zones.list.*.radius': 'How far the zone reaches from its middle, in metres.',
    'act:del-zone': 'Remove this safe zone.',
    'act:add-zone': 'Add another safe zone.',
    'k:features.restart.hours': 'How often the server restarts, in hours. Players get warnings before.',
    'k:features.restart.warnings': 'When to warn players before a restart, in minutes, comma separated (like 15, 5, 1).',
    'k:features.airdrop.lifetime': 'How long a dropped crate stays before it disappears, in minutes.',
    'k:features.airdrop.smoke': 'Put red smoke next to a dropped crate, so players can find it.',
    'act:ad-preset': (el) => 'Fill the airdrop crate with ' + el.textContent.trim().toLowerCase() + ' loot (you can change the list after).',
    // Spawn loadout
    'k:loadout.enabled': 'Give fresh spawns the items below instead of DayZ\'s normal starting clothes.',
    '#loAdd': 'Type the class name of an item to add to the loadout, then press Enter.',
    'act:lo-add': 'Add the item typed in the box to the loadout.',
    'act:preset': (el) => 'Replace the loadout with the "' + el.dataset.v + '" example.',
    // Vehicles
    'act:add-veh': (el) => 'Add a ' + el.textContent.replace('+', '').trim() + ' to your vehicles, with all its parts.',
    'k:vehicles.*.ori': 'Which way it faces, in degrees (0 is north, 90 east).',
    'k:vehicles.*.parts': 'The parts it spawns with, one class name per line (wheels, doors, battery, spark plug…).',
    'act:del-veh': 'Remove this vehicle.',
    // Admin tools
    'k:admin.commands.heal': 'Admins can type /heal to heal themselves, or /heal name to heal a player.',
    'k:admin.commands.god': 'Admins can type /god to take no damage (again to stop).',
    'k:admin.commands.goto': 'Admins can type /goto name to teleport to a player.',
    'k:admin.commands.bring': 'Admins can type /bring name to teleport a player to them.',
    'k:admin.commands.car': 'Admins can type /car to spawn a ready-to-drive car next to them (or next to a player).',
    'k:admin.commands.weather': 'Admins can type /clear or /rain to change the weather.',
    'k:admin.commands.msg': 'Admins can type /msg text to show a message to everyone.',
    'k:admin.commands.players': 'Admins can type /players to list who is online.',
    'k:admin.commands.pos': 'Admins can type /pos to see where they are (map coordinates).',
    'k:admin.commands.kick': 'Admins can type /kick name to kick a player.',
    // Loot editor
    'act:loot-server': 'Read types.xml from your server\'s mission again (your changes stay).',
    'act:loot-pick': 'Open a types.xml file from anywhere on your PC.',
    'on:lootcat': 'Show only items of one loot category.',
    'on:lootchanged': 'Show only the items you changed.',
    '#bulkMul': 'The number to multiply the amounts of the items shown by (like 2 for twice as many, 0.5 for half).',
    'act:loot-mul': 'Multiply how many of every item shown spawn (their nominal and min) by the number on the left.',
    '#bulkLife': 'How long items lie on the ground before they disappear, in seconds.',
    'act:loot-life': 'Give every item shown the lifetime on the left.',
    'act:loot-off': 'Stop every item shown from spawning (nominal and min 0).',
    'act:loot-reset-all': 'Undo your changes to every item shown: they spawn as in the types.xml you loaded.',
    // Events
    'act:ev-server': 'Read events.xml from your server\'s mission.',
    'act:ev-pick': 'Open an events.xml file from anywhere on your PC.',
    // Server settings
    'act:cfg-load': 'Read the settings from your server\'s serverDZ.cfg into this page.',
    'act:cfg-save': 'Write these settings into your server\'s serverDZ.cfg (a backup is made first).',
    'act:cfg-clear': 'Empty every server setting in this project (your server\'s file isn\'t changed).',
    'act:glob-load': 'Read the economy settings from your mission\'s globals.xml into this page.',
    'act:glob-save': 'Write these economy settings into your mission\'s globals.xml (a backup is made first).',
    'act:glob-clear': 'Empty every economy setting in this project (your server\'s file isn\'t changed).',
    // Modded server
    'on:map': 'The map your server runs.',
    'k:modded.mods.*.name': 'The mod\'s folder name, like @CF. Mods load in this list\'s order, top first.',
    'k:modded.mods.*.id': 'The mod\'s Steam Workshop ID (the number in its Workshop address), to copy it from your Workshop downloads.',
    'k:modded.mods.*.on': 'Load this mod. Untick to leave it out without deleting it from the list.',
    'act:mod-del': 'Remove this mod from the list.',
    'act:mod-add': 'Add a mod to the list by its folder name.',
    'act:ws-find': 'List the Workshop mods you have downloaded in Steam, to add them with one click.',
    'act:show-file': (el) => 'Show ' + el.dataset.v.split('/').pop() + ' (on the right), the file that starts your server with these mods.',
    'act:srv-setup': 'Build your mod, then copy it, the Workshop mods and their keys to your server (and your game).',
    'act:srv-start': 'Start your server with all the mods in the list.',
    'act:srv-play': 'Start DayZ with the same mods and join your server.',
    'act:stop-server': 'Stop the server the app started.',
    // Map editor
    'act:map-tool': (el) => ({
      move: 'Drag to move around the map; click a marker to select it.',
      place: 'Click the map to place an object there.',
      remove: 'Click a building, tree or rock of the map to remove it.',
      clear: 'Click and drag to clear an area of trees, bushes and rocks (or everything).',
      zone: 'Click to put a safe zone there.',
      point: 'Click to put a player spawn point there.',
      vehicle: 'Click to put a vehicle there.',
      drop: 'Click to put an airdrop point there.',
      measure: 'Click two places to measure the distance between them.',
    }[el.dataset.v] || 'A map tool.'),
    'act:map-go': 'Zoom the map to the position typed in the box (x z, or x y z).',
    'act:map-fit': 'Zoom out to see the whole map.',
    'act:map-pic': 'Use your own picture of the map (like an iZurvive screenshot) as the background.',
    'act:add-obj': 'Add an object to place, by class name and position.',
    'act:add-rm': 'Add something of the map to remove, by class name and position.',
    'k:objects.*.pos': 'Where it stands: x y z map coordinates (y is the height).',
    'k:objects.*.ori': 'How it\'s turned: yaw pitch roll in degrees.',
    'k:objects.*.scale': 'How big it is: 1 is normal size.',
    'k:objects.*.exact': 'Use the height exactly as written, instead of putting it on the ground.',
    'act:del-obj': 'Remove this object.',
    'act:clear-obj': 'Remove every object you placed.',
    'k:removals.*.type': 'The class name of what to remove (like Land_Wreck_Volha_Police), or empty for anything there.',
    'k:removals.*.pos': 'Where it is: x z map coordinates.',
    'k:removals.*.radius': 'How far from that point to remove, in metres.',
    'k:removals.*.what': 'What to remove there: everything, or only trees, bushes and rocks.',
    'act:del-rm': 'Put this back on the map.',
    'act:clear-rm': 'Put back everything you removed from the map.',
    '#importText': 'Paste objects from DayZ Editor or another mod here (SpawnObject lines or a .dze export), then click Import.',
    'act:import-obj': 'Add the objects in the box above to the map.',
    'act:import-rm': 'Add the removed objects in the box above to the map\'s removals.',
    'act:map-initc': 'Copy your placed objects as init.c lines, for DayZ Editor or another mission.',
    // Build & export
    'act:choose-output': 'Choose the folder the built mod goes into.',
    'act:build': 'Check the mod and build it: the @mod folder with packed .pbo files.',
    'act:save': 'Save this project as a file, to work on it later or share it.',
    // Test in DayZ
    'act:choose-path': (el) => ({ dayz: 'Choose your DayZ game folder.', server: 'Choose your DayZ Server folder.', tools: 'Choose your DayZ Tools folder.' }[el.dataset.v] || 'Choose the folder.'),
    'on:mission': 'The mission (map) your test server runs.',
    'act:detect': 'Look through your Steam libraries for DayZ, DayZ Server and DayZ Tools again.',
    'act:quick': 'Build the mod, install it on your local server and in DayZ, start the server and join it, in one go.',
    'act:gc-check': 'Look again for things you built or changed in game with the Test menu.',
    'act:launch-server-plain': 'Start your local server without any mods (to check DayZ itself works).',
    'act:launch-game-plain': 'Start DayZ without any mods.',
    'act:install-server': 'Copy the built mod and its key to your local DayZ Server.',
    'act:install-game': 'Copy the built mod into your DayZ game folder, so the game can load it.',
    'act:prepare': 'Set up your local server for testing (it accepts unsigned test mods). A backup of serverDZ.cfg is made first.',
    'act:launch-server': 'Start your local server with the mod.',
    'act:launch-game': 'Start DayZ with the mod and join your local server.',
    'act:logs': 'Show the newest lines of the server\'s and game\'s log files, to find script errors.',
    'on:livelogs': 'Read the logs again every 5 seconds while this page is open.',
    'act:restore-server': 'Put back the newest backups of serverDZ.cfg and cfgeconomycore.xml that DayZ AIO made.',
    // Real-world map
    'rm:search': 'Search for the place (or type coordinates like 46.37, 14.11).',
    'rm:result': 'Pick this place for the middle of your map and fly there.',
    'rm:peek': 'Download the real heights of the square and show its hills, valleys and coast on the globe.',
    'rmk:title': 'The map\'s name players see in game (in the server browser and on the loading screen).',
    'rm:build': 'Download the real heights and OpenStreetMap data and make the DayZ map from them.',
    'rm:cancel': 'Stop what is running. Nothing half-made is kept.',
    'rm:scan': 'Measure DayZ\'s buildings (starts your DayZ Server for a few minutes), so real buildings get the best-fitting ones.',
    'rm:recheck': 'Look again for DayZ, DayZ Server and DayZ Tools, and what is done.',
    'rm:pack': 'Pack the map into its @mod with DayZ Tools and install it on your server and in DayZ.',
    'rm:navwiki': 'Bohemia\'s guide to the navigation mesh (opens in your browser).',
    'rm:navmesh': 'Make the navigation mesh, which infected and animals need to walk the map. Then the map is packed again.',
    'rm:server': 'Start your local server with this map.',
    'rm:join': 'Start DayZ and join your local server on this map.',
    'rm:folder': 'Open the map\'s folder on your PC.',
    'rm:edit3d': 'Open the map in the 3D editor, to move, add and remove buildings, trees and objects and shape the ground.',
    'rm:again': 'Fill in the options this map was made with, to make it again with changes.',
    'rm:open': 'Show this map below.',
    'rm:delete': 'Delete this map from this PC (copies on your server or game folder stay).',
    // 3D editor
    'm3tab:place': 'DayZ\'s models: pick one, then click the ground to place it.',
    'm3tab:brush': 'Brushes: paint trees and bushes, rub them out, and raise, lower, flatten or smooth the ground.',
    'm3tab:layers': 'What to show: kinds of objects, the ground, water and the map\'s grid. Hidden and locked kinds can\'t be picked.',
    'm3cat': (el) => el.dataset.m3cat === '-1' ? 'Show models of every kind.' : 'Show only ' + el.textContent.trim().toLowerCase() + '.',
    'm3:help': 'Every key and mouse button of the 3D editor (F1).',
    'm3:helpclose': 'Close this help. F1 or the ? button shows it again.',
    'm3k:light': 'The time of day and weather the 3D view is drawn in: a clear day, an overcast day, morning mist or evening. It only changes the look, not the map.',
    'm3k:shadows': 'Draws the sun\'s shadows under buildings and trees near where you look. Turn it off if the 3D view feels slow.',
    'm3k:fog': 'Fades far away ground and objects into the haze, the way DayZ does.',
    'm3k:showChanged': 'Tints everything you moved, placed or changed since the map was made in blue, so you can find it again.',
    'm3k:gridLines': 'Draws a grid of lines on the ground, to line things up.',
    'm3k:dist': 'How far away objects are still drawn. Lower is faster.',
    'm3k:speed': 'How fast the camera flies with W A S D.',
    'm3k:grid': 'With snapping on, objects move in steps of this many metres.',
    'm3k:angle': 'With snapping on, objects turn in steps of this many degrees.',
    'm3:reset': 'Puts the whole map back the way the map maker made it. It asks first, and your changes are kept in a file.',
  };

  let tip = null, timer = 0, at = null;
  const INTERACTIVE = 'button, a[href], input:not([type=hidden]), select, textarea, summary, [role=button], [role=tab], [tabindex="0"]';
  const norm = (v) => String(v).replace(/\.\d+(?=\.|$)/g, '.*');

  function own(el) {
    // the note replaces the browser's own (which would show as well); screen readers still get it
    if (el.title) { el.dataset.tip = el.title; el.setAttribute('aria-description', el.title); el.removeAttribute('title'); }
    return el.dataset.tip || '';
  }
  /** What el does, in a sentence or two ('' when nothing says). */
  function explain(el) {
    if (!el) return '';
    let t = own(el);
    if (t) return t;
    if (el.id && TIPS['#' + el.id]) return typeof TIPS['#' + el.id] === 'function' ? TIPS['#' + el.id](el) : TIPS['#' + el.id];
    if (el.dataset.sec && SEC[el.dataset.sec]) return SEC[el.dataset.sec];
    for (const [k, v] of Object.entries(el.dataset)) {
      if (k === 'tip' || k === 'v') continue;
      const key = k + ':' + norm(v);
      const hit = (el.dataset.v !== undefined && TIPS[key + '=' + el.dataset.v]) || TIPS[key] || TIPS[k];
      if (hit) return typeof hit === 'function' ? hit(el) : hit;
    }
    // a control inside something that explains it: a label with a tip, a switch's small text, a field's hint
    const lab = el.closest('label');
    if (lab && lab !== el) {
      t = own(lab);
      if (t) return t;
      const small = lab.querySelector('.check small, :scope > span > small');
      if (small && small.textContent.trim()) return small.textContent.trim();
      const hint = lab.querySelector(':scope > small.hint');
      if (hint && hint.textContent.trim()) return hint.textContent.trim();
    }
    if (el.tagName === 'SUMMARY') return 'Click to show or hide: ' + el.textContent.trim().replace(/\s+/g, ' ');
    const box = el.closest('[data-tip-all]');
    if (box) return box.dataset.tipAll;
    const aria = el.getAttribute('aria-label');
    if (aria && aria.trim().split(/\s+/).length >= 3) return aria;
    return '';
  }

  function show(el, now) {
    clearTimeout(timer);
    const text = explain(el);
    if (!text) { hide(); return; }
    const go = () => {
      if (!el.isConnected) return;
      if (!tip) {
        tip = document.createElement('div');
        tip.id = 'tip';
        tip.setAttribute('role', 'tooltip');
        document.body.appendChild(tip);
      }
      tip.textContent = text;
      tip.className = 'show';
      at = el;
      el.setAttribute('aria-describedby', 'tip');
      const r = el.getBoundingClientRect(), w = tip.offsetWidth, h = tip.offsetHeight;
      let x = Math.min(Math.max(8, r.left + r.width / 2 - w / 2), window.innerWidth - w - 8);
      let y = r.bottom + 8;
      if (y + h > window.innerHeight - 8) y = Math.max(8, r.top - h - 8);
      // beside a menu entry, not over the next ones
      if (el.closest('#nav') && r.right + w + 16 < window.innerWidth) { x = r.right + 10; y = Math.min(Math.max(8, r.top + r.height / 2 - h / 2), window.innerHeight - h - 8); }
      tip.style.left = Math.round(x) + 'px';
      tip.style.top = Math.round(y) + 'px';
    };
    if (now) go(); else timer = setTimeout(go, 450);
  }
  function hide() {
    clearTimeout(timer);
    if (tip) tip.className = '';
    if (at) { at.removeAttribute('aria-describedby'); at = null; }
  }
  const target = (e) => {
    const el = e.target && e.target.closest ? e.target.closest(INTERACTIVE) : null;
    if (!el || el.closest('[data-no-tip]')) return null;
    // a field's text box: explain it from its label (the whole label is what the mouse is on)
    return el;
  };
  document.addEventListener('mouseover', (e) => {
    const el = target(e) || (e.target.closest && e.target.closest('label.check, label.field, .chips label'));
    const c = el && el.matches && el.matches('label') ? el.querySelector('input, select, textarea') || el : el;
    if (c === at && tip && tip.className) return;
    if (c) show(c, false); else hide();
  });
  document.addEventListener('focusin', (e) => {
    const el = target(e);
    if (el && el.matches(':focus-visible')) show(el, true); else hide();
  });
  document.addEventListener('focusout', hide);
  document.addEventListener('mousedown', hide, true);
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape') hide(); }, true);
  window.addEventListener('scroll', hide, true);
  window.addEventListener('blur', hide);

  /** Adds explanations (keys as in TIPS). */
  function add(list) { Object.assign(TIPS, list); }
  window.DZTips = { explain, add, INTERACTIVE, SEC, TIPS };
})();
