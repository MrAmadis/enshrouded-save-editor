# In-game findings

Format per experiment: experiment → observation → decision.

## Session A — 2026-10-25

### Setup and the Steam-folder attempt

- **First attempt:** `make-experiments --remote <Steam remote>` created `character3–8.ksd` in the Steam folder.
- **Observation:** the game listed only the 3 Steam characters. Its log shows it enumerates Steam files through Steam's catalogue: "[savedata2-migration] Found steam file 'character0.ksd'…". That catalogue, `remotecache.vdf`, lists only files the game wrote, so Steam never registered the copies, even after the game started. The copies are invisible and inert.
- **Local characters:**
  - The game also has local characters, stored in `C:\Users\vedra\Saved Games\keen games\Enshrouded\default\` with their own backups in `default\backup\`.
  - Steam and local characters are listed separately ("[LOCAL]" tag) and numbered separately.
  - The owner created a local character "Test" (`character0.ksd`, 278 bytes: `character_data` + `player_character`).
- **Storage tag:** `character_data` bytes 1–4 differ by storage. Steam characters have `93 7B 40 B6`; the local "Test" has `a8 23 b2 28`.
- **Decision (owner):** use local characters. `make-experiments --source <Steam remote> --target <local default> --registry copies-local.json` created local `character1–6.ksd`, carrying the local tag copied from "Test".
  - All Steam files, the local "Test" and the game's backups are verified unchanged by hash.
  - The 6 Steam-folder copies stay in place, unused. Offer the owner a cleanup at the end.

### Results (owner report, plus `watch` captures in `tests/fixtures/experiments/local/`)

| Experiment | Observation | Decision |
|---|---|---|
| All six | Listed as [LOCAL] and all load. The game autosaves each loaded character every ~30 s. Each save changes `character_data` (same size), `player_character`, `voiceover` and `player_knowledge`. | Local copies with the local tag are a valid test path. |
| **Test Plain** | Loads as Amadis level 7, gear and skills unchanged. The rank-0 entries (Wizard, Snake Eater, Dark Arts) are **not learned** and **not connected** in the tree. | Rank 0 = not learned, confirmed. The current SkillsEditor treatment stands. |
| **Test Repack** | Loads at level 9. The XP bar is empty at XP 0, and 4 skill points are available. | Our writer is accepted: every section recompressed at zstd level 3, new revision and time. The points formula is confirmed. XP 0 = an empty bar, which fits XP counting **into the current level** (to confirm with a non-zero value). |
| **Test Slots** | See the slot map below. All 48 counts appear and none is missing. | Set the `InventoryLayout` constants (Task 12). |
| **Test Items** | Health Potion 20 ✓. Fireball I 600 → **shown and saved as 500**: the game clamped it (watch diff: `x600 → x500`). Copper Ore 250 ✓. Wolf's Snarl Longbow level 20, power 30 ✓. Adventurer Helmet level 10 ✓. Ring of Health ✓. The game kept our field sets for every new record. | The cap at MaxStack is correct, because the game clamps anyway. `NewItemFields` defaults are accepted for a bow, armour and a ring. |
| **Test Skills** | All 10 learned. Passives show on the stats. 56 points left (69 − 13) ✓. The owner learned **Athlete** in-game: the game appended entry `F2A8B9BE` at rank 1, exactly as our Learn does. | Learn representation confirmed. |
| **Test Skills (inventory)** | From the 14:11:51 capture on, our parser reports **Inventory NotFound**. The Equipped mask went `ffff → cfff` (bits 12 and 13 cleared, i.e. two positions emptied), and the next header byte went `03 → 02`. **Owner (after the session):** they "took off all gear other than glider and hook". | First observation of an **empty Equipped position**. The strict parser must accept mask holes and work out the meaning of that byte (Task 12). Until then the editor correctly opens such a character with its inventory read-only. **Task 12:** see "Taking off gear" below. Every capture is now `Full`. |
| **Test Overspend …** | The 40-character name shows in full in the character list. On load the game **reset the whole tree**: 30 entries → 20, every rank 0 or removed. | **Drop Unlimited** (owner's decision, spec §10.5). Overspend can't be kept. **Done in Task 12:** `PointsMode` is gone, and `Learn` always applies the points budget. |
| **Name box** (owner, after the session) | The in-game character creator accepts up to **15 characters**. The game still displays the 40-character name written directly. | The editor matches the creator: `CharacterEditor.MaxNameLength = 15` (Task 12, ruling T12-R4 updated). The Lab's direct writes of longer names are unaffected. |

### Taking off gear (Test Skills, `watch` captures in `local/character5/`, Task 12)

The game's 30-second autosaves of "Test Skills" while the owner took off all gear but the glider and the hook:

| Capture | Equipped header | Records | What moved |
|---|---|---|---|
| 13:54:16 (Lab) … 14:11:21 | `ff ff 03 00` | 16: 0–4 appearance, 5 Adventurer Helmet, 6 Chest, 7 Gloves, 8 Trousers, 9 Boots, 10 Lesser Ring of Stamina, 11 Ring of Health, 12 Hero's Shield, 13 Improved Grappling Hook, 14 Advanced Glider, 15 Small Backpack | – |
| 14:11:51 | `ff cf 02 00` | 14: positions 12 and 13 empty, so record 12 is the glider and 13 the backpack | Shield → Inventory 30, hook → Inventory 31: the free **action bar** slots |
| 14:12:19 … 14:12:55 | `1f e0 02 00` | 8: 0–4 appearance, 5 hook (position 13), 6 glider, 7 backpack | Hook back on from 31. Lesser Ring of Stamina → 31; Ring of Health, then the five armour pieces → Extra 1–6 (Inventory 0–39 was full) |

What this settles (Task 12, docs/research/player-character.md §1a and §4):
- **The Equipped header is a u32 field mask.** Bits 0–15 are the positions above, and the mask marks the occupied ones. Records are stored in mask-bit order, and each record's slot byte is its index. The map is confirmed: 0–4 appearance, 5 helmet, 6 chest, 7 arms, 8 legs, 9 boots, 10–11 rings, 12 shield, 13 grappling hook, 14 glider, 15 backpack.
- **Header byte 2 is mask bits 16–18,** and each set bit adds one u16 after the Equipped records. `03` and `05` mean two u16s, `02` one. Our parser assumed two, so it read 2 bytes off from 14:11:51 on. Each of the 55 payloads we have fits this.
- **The game's own placement** put the unequipped shield and hook into free action bar slots (30, 31) before the extension. The editor's Add doesn't do that (ruling T12-R2: base backpack, then extension; the action bar only when targeted).
- **Decision (T12-R3):** the editor now swaps an item with the Equipped item in a position it fits. That keeps the mask, byte 2 and the record count. Equipping into an empty position and unequipping **stay disabled**: they change the mask, and when the game changes byte 2 alongside isn't known (below).

**Byte 2: what is and isn't known.** Read as Inventory slot numbers, the u16 values are:
- character0: bit 16 = 6, bit 17 = 13.
- character1 and Test Skills: bit 16 = 0 (the bow), bit 17 = 1 (Copper Arrow ×88).
- character2: bit 16 = 14, bit 18 = 15.
- character2's backups: (21, 22), (20, 12), (19, 10), (14, 5).

In Test Slots (a character2 copy), the "Q" marker sat on Inventory slot 14, which is bit 16's value. Bit 16 cleared in the same 30 seconds as the shield and the hook came off, while slot 0 still held the bow. Re-equipping the hook and taking off seven armour and ring pieces didn't touch byte 2. One observation can't separate "bit 16 follows the shield" from "bit 16 is a slot reference (the Q marker) that the game dropped for another reason".

### Slot map (Test Slots, a copy of character2 with Small Backpack `_NEW`)

| Save container / slots | In-game place |
|---|---|
| Inventory 0–7 | backpack row 1 |
| Inventory 8–15 | backpack row 2 |
| Inventory 16–23 | action bar row 1 (keys 1–8) |
| Inventory 24–31 | action bar row 2 |
| Inventory 32–39 | backpack row 3 |
| Extra 0–7 | backpack row 4, the first backpack-extension row |
| Extra 8–15 (empty in the test) | backpack row 5. The character screen shows "Backpack Extension 16" for the Small Backpack (`_NEW`, "two rows"). |

- The grid is 8 columns. The base backpack is 3 rows (24 slots: Inventory 0–15 and 32–39). The extension adds 8 × rows-of-the-equipped-backpack in Extra.
- **Equipped** (character2, 11 records): helmet, chest, arms, legs, boots, shield ("Block"), backpack, grappling hook, glider, ring, ring. Weapons live in the action bar, not in Equipped.
- **The ammo slot** on the character screen shows a stack that stays in the inventory. Inventory slot 14 carries a "Q" marker, so ammo is a reference, not a separate record.

## Session B — 2026-10-25

### Item levels ("Try Me", `watch` captures in `local-b/character7/`)

**Owner report:** bows with a level range ("1–50") take the level set in the editor. "Bow Of The Serpent" always shows its own level in-game, whatever level the editor wrote.

| Capture | Record | Observation |
|---|---|---|
| 21:51:51 | Bow Of The Serpent `1cf81b28` (levels 21–21), Extra 2 | Written at level 22, durability 381/381. |
| 21:54:26 | the same | The game rewrote it to level 21 and durability 356/356. |
| 21:54:58 → 21:56:24 | `1cf81b28`, and `425f24be` (20–20, Epic) | Both written at 25; the game put them back to 21 and 20. |
| 21:57:21 → 21:58:03 | `456ea73b` (16–16) | Written at 30; back to 16, durability 381 → 321. |
| 21:59:05 → 22:00:01 | three Talion's Bows `9ecd0c33` (1–50) | Levels 50, 18 and 50 kept. Durability recomputed: 381 → 490, 361, 490. |

What this settles:
- **"Bow Of The Serpent" is five items** in the game data, each of a fixed level and rarity: levels 16, 21, 26 and 36 (Rare) and 20 (Epic). The "Try Me" copy held three of them.
- **The game rewrites a written level on fixed-level gear** (min level = max level) and recomputes its durability. **Range items keep the written level**; only their durability is recomputed.
- **In the owner's real saves, a fixed-level item's level is its base plus the rarity field's second byte,** which looks like an upgrade count: the Alchemist Apprentice set is 5 + 5 = 10, the Lesser Ring of Health 5 + 4 = 9. The one exception is character0's Hero's Shield: level 14 against base 10, with no rarity field.

**Decision** (replaces T10-R1, "levels 1–55 for any record with a level field", and T10-R1b, "a new item copies a same-id record's level"):
- **Fixed-level items:** the level isn't editable, and a new one is added at its base level (no upgrades). The Inventory tab and the Add item panel show it read-only.
- **Ranged items:** levels within their range. A new one defaults to the character's level, clamped to the range.
- **Items missing from the game data:** levels 1–55, as before.
- **Upgrades** (the rarity field's second byte) aren't editable; a new item gets 0. *(Changed on 2026-12-28: "Enhancements", below.)*
- **Durability:** the game recomputes it, so the copied value is fine.

## Final walkthrough (Task 21) — 2026-10-26

On "Final Check" (local `character8.ksd`, a copy of Steam character1), with the published build reading game data and icons
from the install. **Owner: "All good."** `watch` captures in `local-c/character8/`:

| Capture | Written by | What changed |
|---|---|---|
| 11:39:35 | the editor | Level 18 → 19. 7 skills learned (Refund all and a rebuild before the save). Copper Arrow ×88 → ×500. Materials ×50 added. Bow Of The Serpent `a7b1345e` (fixed level 26) added at 26. A ring swapped into the second ring position, the old one into the extension. |
| 11:39:47 | the editor | Name → "Final Check 123" (`character_data` only). |
| 11:41:39 | the game | Everything kept: name, level 19, XP, all 7 skills and every record. Only the new bow's durability was recomputed (381 → 358), as for every added weapon. |

What this settles:
- The full §11 walkthrough on install data: every edit loads and is kept, and a skill rebuild after Refund all holds.
- **Fixed-level gear added at its base level is kept** (the bow stayed at 26).

Not exercised in the captures (no shield, ward, gem or changed-level item was edited), so the walkthrough checks below stay open.

## Leftover checks — 2026-10-26

On "Leftover Checks" (local `character1.ksd`, a fresh copy of Steam character1; the earlier test characters were removed
first). The editor's code, on the install's data, wrote: Pikemead's Bulwark (a lore shield, `Craft_Shield_T2_…`) swapped
into the shield position; Ghostly Ward (`Ward_T2_Loot`) added; the three clubs whose level became 1–50 at level 30; Gem of
Skulls at 80 and Gem of Agility at 105; Butter ×5. `watch` captures in `local-d/character1/`.

| Check | Owner | The game's saves |
|---|---|---|
| Enshrouded started with the editor open, icons shown | No problem | – |
| Lore shield in the shield position | Kept | Kept at position 12; durability recomputed (85 → 77) |
| Added ward (flags `13`) | Normal; equipped in place of the lore shield | Kept; durability recomputed (85 → 60); equipped at 12 |
| Clubs at 30 | Shown at 30 | Kept at 30; durability recomputed (381 → 335) |
| Gems at 80 and 105 | Both shown at 55 | **Rewritten to 55** at the first save |
| Butter | A consumable, edible | Eaten: ×5 → ×4 |

What this settles:
- **No item level goes past 55**, gems included, though their data range is 1–105. The editor now caps every level at 55
  (`InventoryLayout.LevelRange`).
- **Lore shields and wards belong in the shield position.** The install gives them the Shield slot; with only the reference
  data (no slot for either), the editor now knows lore shields (`Craft_Shield_*`) by name, as it already knew wards.
- **Ranged levels, new wards and Butter's category** from the install are right.
- **The editor holding install files open** doesn't stop the game from starting.
- The Shroud Meteor Scroll's fixed level doesn't matter in a save: it is a stack, and stacks carry no level field.

## Clear fog of war — 2026-10-27

"Fog Test", a Lab copy of Steam character2 (level 8, about 2.5 % of the fog grid cleared), in the local folder as
`character2.ksd`. The owner cleared its fog in the editor (Character → Map → Clear fog of war), saved, and loaded it in the
game.

- **The game accepts a fully cleared grid** (owner: "Works"). Clearing the fog is settled (map spec §8, check 1).
- Not reported: whether markers with no unlock rule (Midhollow, Fox Chase, the Ancient Spires) show without a visit
  (map spec §8, check 2). It only matters for the on-hold Discover all locations.

## Discover all locations — 2026-10-27

"Places Test", a fresh Lab copy of Steam character2 (21 of the 271 locations discovered), in the local folder as
`character3.ksd`. The owner discovered all locations in the editor, saved, and played it in the game. Its fog was cleared
as well.

- **The discovered places show on the map, and they are kept after the game saves** (owner). Appending the knowledge
  entries works (map spec §8, check 3).
- **Nothing else changed** that the owner could see: quests, skill points, achievements.
- **No Ancient Spire was added.** As expected: the spires' markers have no unlock rule (map spec §6.2), so Discover
  doesn't touch them, and fast travel to a spire not yet visited doesn't come with it (check 5).
- Not checked: whether discovered places show under the fog (the copy's fog was cleared too; check 2), the ids in both
  registries apart (check 4), and discovery XP when a discovered place is visited (check 6).

## Steam characters — 2026-10-27

A game-made Steam throwaway: the owner created "Steam Test" in the game (Steam Cloud on; `remote\character3.ksd`, level 1),
played it briefly and quit. Steam's catalogue (`remotecache.vdf`) then listed it with the file's exact SHA-1, so the
cloud held that version. Each step below was checked by comparing the file's SHA-1 with the catalogue's (read only; the
only writes to the Steam folder were the editor's Save changes and the game's own saves).

1. **Saved with Steam open.** In the editor: name "Steam Edit", level 1 → 5, Copper Ore ×50 added; Save changes (revision
   6; backup of the game's revision 5 kept). The catalogue didn't change until the game ran. Owner: when the game
   launched, Steam uploaded the edited save; there was no conflict dialog, and the game showed every edit. On quit the
   game saved revision 7, still with the edits, and the catalogue's SHA-1 matched it.
2. **Saved with Steam closed.** Steam exited; in the editor: name "Steam Closed", level 6; Save changes (revision 8).
   Owner: Steam synced when the game launched, no conflict dialog, and every edit was in the game. On quit the game saved
   revision 9 with the edits; the catalogue's change number went from 52 to 54 (two uploads) and its SHA-1 matched the
   file.

What this settles:
- **Steam Cloud keeps the editor's edits** to a Steam character, whether Steam is open or closed while the editor saves:
  Steam sees the file changed since its last sync and uploads it when the game starts. Editing `remotecache.vdf` isn't
  needed, and the editor doesn't.
- **Saving doesn't need Steam closed**, so the editor doesn't warn about Steam (main spec §10.2).
- Not seen: the game using its own `remoteackup\` copies instead.

## Equip and unequip — 2026-10-27

"Equip Test", a Lab copy of Steam character1 (level 18, all 16 Equipped positions filled, byte 2: bit 16 = 0 the bow,
bit 17 = 1 Copper Arrow ×88), in the local folder as `character4.ksd`, with `watch` capturing into
`tests/fixtures/experiments/local-e/character4/`.

| Capture | Written by | Equipped mask | Byte 2 |
|---|---|---|---|
| 09:29:08 (rev 18) | the Lab copy | `0003ffff`, all 16 | bit 16 = 0, bit 17 = 1 |
| 09:30:26 (rev 19) | the editor: helmet and shield unequipped (to Extra 1–2) | `0003efdf` | unchanged |
| 09:31:39 … 09:32:47 (rev 20–23) | the game, four saves | `0003efdf` | unchanged |
| 09:33:07 (rev 24) | the editor: both equipped again | `0003ffff` | unchanged |
| 09:34:03 (rev 25) | the game | `0003ffff` | unchanged |

Owner: "all works". The two slots were empty in the game, the items in the backpack, and it held through an autosave and
a reload; equipped again, both were worn.

What this settles:
- **The game accepts the editor's equip and unequip** with header byte 2 kept as read. It kept the editor's mask and
  records through its own saves, and never changed byte 2, with the shield off or on.
- **The 16 Equipped records after re-equipping are byte-identical** to the original's, and the game's next save kept
  them so.
- So the byte 2 change seen in session A (bit 16 cleared as the shield and hook came off in the game) wasn't the shield
  coming off by itself; what the game uses those bits for is still unknown, and the editor still keeps them as read.

## Game update: `character_data` 4, `player_character` 6 — 2026-12-16

A player reported on Nexus (2026-12-15) that the editor refused current saves: "only works for character with data
version 3 not 4". The game update of December 2026 writes `character_data` 4 and `player_character` 6 (spec §6.2). The
editor now reads both pairs, the `player_character` tail being 30 bytes in version 6.

"Test V6" (`default\character5.ksd`, local): a Lab copy of the owner's Steam character2 as the updated game saved it on
2026-12-14 (build 1321983). The owner edited it with the fixed editor, loaded it in the game (build 1326332, the patch
of 2026-12-15) and let it autosave.

Owner: "works as expected". The file afterwards: revision 3920 → 3922 (the editor's save, then the game's), level 22
as edited, still `character_data` 4 and `player_character` 6, every checksum valid, and the editor reads the game's
save back with the inventory `Full`.

What this settles:
- **The game accepts the editor's writes in the new versions**, and the patch of 2026-12-15 still writes 4 and 6.
- **A second version 6 record**, written by the newer build, fits the 30-byte tail.

## Enhancements — 2026-12-28

The upgrades that cost Runes and Legendary Runes. The game's interface calls them **Enhancements**; each one unlocks a perk. From the game's text and data (build of 2026-12-15) and 48 save and backup files, read only:
- **They are the rarity field's second byte.** The game's `PerkContainerNew` is two bytes, `availablePerks` and `unlockedPerks`, like the field: rarity, then enhancements.
- **The maximum is the rarity's number:** Common 1, Uncommon 2, Rare 3, Epic 4, Legendary 5. No saved item had more. Uncommon to Legendary were seen at their maximum; Common was only seen at 0, so its 1 is inferred.
- **Items have up to 5 perks** (`ItemInfo.perkIds`). Weapons and gear with fewer have as many as their base rarity's number (the Blackguard set: Rare, 3). Torches, throwables and starting rags have none.
- **Each is worth one level:** fixed-level gear is always at its base plus its enhancements.
- **Only weapons and equipment had any.** Tools and ammunition with a rarity were always at 0, and the game's text names only weapons, shields, armour and rings.

**Decision:** the editor sets 0 to the rarity's number, never more than the item's perks, on weapons and equipment. The level moves with them, and a ranged item's level range too (1–50 with 5 is 6–55). A lower rarity drops the enhancements that no longer fit, with their levels. No Runes are charged.

**In-game** (owner, 2026-12-28, 1.0.3, character "Test V6"): Archmage Boots added as Legendary with 5 (level 25) and a Bow Of The Serpent as Rare with 2 (level 38) looked right. The save the game writes afterwards wasn't compared.

**Still open:** whether perks unlock in the listed order, whether the game shows +10% for a plain damage perk, and whether an enhanced weapon's gem slot opens.

## Weapon gems — 2026-12-30

The editor puts gems into weapons, changes their level and takes them out, by rules read from the game's own saves and text
(`gems-spires-recipes.md`).

**In-game** (owner, 2026-12-30, editor 1.0.4): a Gem of Burning at level 12, put into a Legendary Undergrowth Staff at 5 of 5, works. The game kept the gem and its level in the save it wrote afterwards (revision 4517 to 4520).

**Still open**, to check on a throwaway character:

1. How a gem the editor put in shows at the Gem Forge, and whether it can be taken out there.
2. A gem in a Rare weapon at 3 of 3. The editor treats that as fully upgraded; only 5 of 5 was seen.
3. A weapon with a gem whose enhancements were then lowered: is the gem kept, hidden or removed?
4. A loose gem added at a chosen level: does it keep the level?
5. A gem slot added to a weapon without one (the editor doesn't offer this yet).

## Still open

- ~~The in-game name box limit~~: 15 characters (owner, above).
- ~~Upgrades on ranged items~~: their level includes them ("Enhancements", above).
- **For session B: when the game sets or clears header byte 2 (Equipped mask bits 16–18).** *(Equipping and unequipping no longer wait on this: the editor keeps byte 2 as read, and the game accepted that; "Equip and unequip", above.)* Suggested checks, each on a local copy with `watch` running:
  1. Take off **only the shield**, wait for an autosave, then put it back on. Does bit 16 clear and come back? With which u16 value?
  2. Without touching gear, change what the "Q" marker points at (or the ammo slot). Does bit 16's or bit 17's value change?
  3. Take off **only the backpack** (or another non-shield piece). Does byte 2 stay as it is?
  4. If 1–3 show byte 2 is independent of the gear positions: a Lab copy with one armour position emptied by the editor (record removed, mask bit cleared, byte 2 untouched). Does the game load it, show the slot empty, and keep the item in the backpack?
- The meaning of the Equipped u16 values, the inventory header byte x (`01`/`02`), and the 22-byte tail.
- **Left over from the final walkthrough (Task 21).** The rest were settled by the leftover checks (above).
  - **Icons after a game patch:** WebView2 may still show the old icons of the previous build. Do the new ones show after a game update?
  - **First launch on a cold disk:** about 0.4 s to read the install and 0.18 s for the first icon, both measured with a warm file cache. How long is it after a reboot?
  - **Steam updating the game while the editor is open** (it holds `enshrouded.kfc_resources` and some `.dat` files open; the game itself starts fine).
