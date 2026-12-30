# Weapon gems, Ancient Spires and recipes: how the game stores them

Researched 2026-12-30 from the install (types, resources and text of the December 2026 build) and 159 save files
(fixtures, captures, backups, Steam and local folders). Everything was read only; worlds were read from copies.
**Tested in-game since:** one gem the editor put in (see `in-game-findings.md`, "Weapon gems"). Nothing else here has been.

| | Stored in | Can the character editor do it? |
| --- | --- | --- |
| Weapon gems | the character, in the weapon's item record | Yes |
| Ancient Spires | the world (`world_knowledge`); the character has its own copy | Needs world editing: one entry per Spire |
| Recipes | not stored: worked out from the world's progress | Needs world editing, and changes quest progress |

## 1. Weapon gems

- **The socket is item field bit 5: `[u32 gem item id][u8 gem level]`.** The last byte is the gem's level. The owner's Steam character2 carried a Gem of Burning (`da5cbec2`) in the same wand at 5 (2026-11-04), 8
  (11-23) and 12 (12-14), and kept it at 12 in the next wand (12-23). The game wrote these.
- **All those weapons were Legendary with 5 of 5 enhancements** (`05 05`). The game's text agrees: "Fully upgrade the
  weapon to unlock the Gem Slot."
- **Not every weapon has a socket.** `BalancingTable.gemSlotProbability`: Common 0, Uncommon 5%, Rare 25%, Epic 50%,
  Legendary 100%. 40 weapons have `gemSlotOverride` set (likely: always a socket). Without a socket the record has no bit 5.
- **29 gems exist** (category `WeaponGem`), with no weapon restriction in their item data.
- **Level:** the item data says 1–105, but the game cut loose gems written at 80 and 105 to 55 (2026-10-26). Use 1–55.

**To test in-game:** a socket added to a weapon without one; a gem on a weapon that isn't fully
enhanced; taking the gem out at a Gem Forge.

## 2. Ancient Spires

Each Spire's map marker is placed in the world with a `KnowledgeQuery`, and shows when one Bool is 1. (The map spec's
§6.2 calls them rule-less because it read only the templates; the rule is on the placed entity, in
`SceneEntityChunkResource.spawnData`.)

| Spire | Id |
| --- | --- |
| Springlands | `ed07beac` |
| Low Meadows | `e612c2e2` |
| Revelwood | `5cf9bdfe` |
| Nomad Highlands | `37083b7d` |
| Blackmire | `aaf2179c` |
| Kindlewastes | `d6eb0ee8` |
| Veilwater Basin | `de1e1afd` |
| Albaneve Summits | `02a1fae5` |

- **The two Cinder's Cradle points** (Sky Islands, Citadel) have no id of their own. They need several dungeons cleared.
- **The query reads the world's knowledge**, not the character's (`isExplicitPlayerKnowledgeQuery` is 0). The ids are in
  both registries, and the saves hold them on both sides.
- **The game doesn't copy a character's Spires into a world.** "Equip Test" knows Nomad Highlands and Blackmire, and is a
  known user of Steam `world0`, last saved in the same second. `world0` has neither.
- **Side effects look small:** 3 to 16 rules use each id. None gives a skill point or unlocks a recipe.
- That a visible marker is enough to fast travel is an **inference**.

**Decoding a placed entity:** `entries[i].spawnIndexStart` points into `indices`: a count byte, then that many u16
indices into `components`.

## 3. Recipes

- **Recipe ids are in `player_knowledge`, but only as marks:** 1 = looked at, 2 = crafted, 3 = both (from the values in
  the saves and `RecipeKnowledgeType`). They don't unlock anything.
- **The unlock is a rule** (`RecipeInfo.knowledgeRequirement`) over found items, quests, rescued crafters and flame level.
- **It reads the world.** Run on character2 with `world2` (flame level 5 fits best), the world version of the rules
  explains 1,173 of the 1,200 looked-at recipes, and the personal version 1,106. The game says so too: "crafting
  recipes are shared serverwide" and "This recipe is not unlocked yet on the server."
- **All player knowledge set would add only 26 recipes** in `world2` (1,248 to 1,274 of 2,570).
- **World knowledge would open most:** every item marked found gives 2,115; every world flag 2,267; with flame level 10,
  2,391. Setting every flag would also finish quests and events, so it isn't a safe button.

## 4. World files

`worldN.ksd` is the same container as a character. `KsdFile` rewrites all three of the owner's worlds byte for byte, and
`world_knowledge` has the `player_knowledge` layout (version 100), so `PlayerKnowledge` reads and writes it unchanged. The
editor has no world backups, picker or version checks yet.

**First world test:** a copy of a throwaway world with one Spire id appended. Does the Spire show, can you travel there,
and does the game keep it after saving?
