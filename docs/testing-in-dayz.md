# Testing in DayZ

The automated checks (`dotnet test Core.Tests`, `node tests/smoke.js`) test what the app writes, but not what DayZ
does with it. These tests need a Windows PC with DayZ, DayZ Server and DayZ Tools from Steam. Do them in this order,
and only go on to the next one when the one before works.

Run each step and write down what happened. When something goes wrong, keep the logs:
- **Server:** `profiles` in your DayZ Server folder: the newest `script_*.log`, `*.RPT` and `*.ADM`.
- **Game:** `%LocalAppData%\DayZ`: the newest `script_*.log`, `*.RPT` and `crash_*.log`.
- **The app's messages:** on the **Test in DayZ** page, or under the map's card on the real-world map page.

## 1. A clothing or weapon mod on a local server

1. Open DayZ AIO and start a **Blank mod**. On **Mod details**, name it `TestGear`.
2. **Items**: add a Hoodie (Clothing: tops) with any texture, and an M4-A1 (Firearms) with a changed name and
   damage.
3. **Finish → Test in DayZ → Quick test**. Wait until DayZ has started and joined your local server.
4. In game:
   - [ ] The server lets you join, with no "BattlEye", "signature" or "mod" error.
   - [ ] **F8** opens the Test menu, and you can spawn `TestGear_Hoodie…` and the new M4.
   - [ ] The hoodie shows your texture on the ground, in your hands and when worn, and has its own name in the
     inventory.
   - [ ] The M4 fires, takes its magazine, and does the damage you set.
   - [ ] After a server restart, the items are in the loot (if you gave them loot settings).
5. **Logs**: the **Test in DayZ** page has no script errors marked in red.
6. **Signing**: on **Build & export**, click **Sign for public servers**. Then set `verifySignatures = 2` in `serverDZ.cfg`, start the
   server again and join.
   - [ ] You can join.
   - [ ] When you sign again after a rebuild, the same `.bikey` is used (its date in the server's `keys` folder
     doesn't change).
7. Put `verifySignatures` back with **Undo server changes**.

## 2. A small 2.5 km real-world map

1. **Map → Real-world map**: pick a small place with a village, a road and some woods. Size **2.5 km**, name
   `TestMap`. **Make the map**.
2. **Measure DayZ's buildings** (once). Then check:
   - [ ] It finishes, and nothing named `dzaio_scan_…` is left in the server's `mpmissions` folder or the server
     folder.
3. Mount the **P: drive** and extract the game data in DayZ Tools, then **Pack and install**. Check:
   - [ ] It finishes.
   - [ ] `@TestMap\addons\testmap.pbo` (and its `.bisign`) are in the server and game folders.
   - [ ] `mpmissions\dayzOffline.testmap` is on the server.
4. **Make navmesh**. Leave the DayZ Diag and NavMeshGenerator windows alone. Check:
   - [ ] It finishes and says it packed the map again.
   - [ ] `P:\TestMap\navmesh\testmap.nm` exists.
   - [ ] Nothing named `dzaio_nav_…` / `dzaio_navmesh_…` is left in the game folder.
5. **Start server**, then **Join**. In game:
   - [ ] The map loads (no "missing world" or "wrp" error), and you spawn on land.
   - [ ] The ground, roads and water are where the satellite picture had them. Trees and buildings stand on the
     ground (not floating or buried).
   - [ ] Buildings can be entered, and doors open.
   - [ ] Loot spawns inside buildings (give it a few minutes after the server starts).
   - [ ] Infected spawn near the village. They walk round buildings (not through walls) and follow you.
   - [ ] Animals spawn in the fields and woods and run away.
6. **3D editor**:
   1. **Edit in 3D**: move a house, delete a tree and place a new building, then **Save**.
   2. **Pack and install** again, and **Make navmesh** again.
   3. Join and check:
      - [ ] The changes are in the game.
      - [ ] Loot spawns in the new building.
      - [ ] Infected walk round the new building.
7. **Making the map again** keeps the 3D changes. After you make it again:
   - [ ] Your moved house is still moved.
8. **Pack and install** once more. Check:
   - [ ] The map's `backups` folder now has a copy of the old `dayzOffline.testmap`.

## 3. Bigger maps

Only after section 2 works. Try 5 km, then 10 km, then 20 km, and note how long each step takes (packing and the
navmesh are slow on big maps). The same checks apply.
