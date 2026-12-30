# To do

## 1. Remaining plan work

- **In-game checks still left over from the final walkthrough** (icons after a game patch, the first launch after a reboot, a Steam update while the editor is open): see "Left over from the final walkthrough (Task 21)" in `docs/research/in-game-findings.md`.
- **Clear fog of war:** works in-game (owner, 2026-10-27). Not reported yet: whether Midhollow, Fox Chase and the Ancient Spires show without being visited (map spec `2026-10-26-map-fog-and-locations-design.md` §8, check 2).
- **Discover all locations:** works in-game (owner, 2026-10-27). Still open (map spec §8): whether discovered places show under the fog (check 2), and whether visiting one later still gives discovery XP (check 6). **The Ancient Spires** aren't discovered by it: unlocking them for fast travel would need research into how the game records an activated spire (map spec §6.3, §9).
- **Enhancements** (the upgrades that cost Runes) can be edited since 1.0.3, by rules read from the game data and real saves. Enhanced boots and a bow looked right in-game (owner, 2026-12-28). **Still open:** the unlock order, the shown damage number, and whether a fully enhanced weapon's gem slot opens. See "Enhancements" in `docs/research/in-game-findings.md`.
- **Weapon gems** can be put in, levelled and taken out since 2026-12-30. A gem the editor put into a Legendary staff works in-game (owner, 2026-12-30). **Still open:** a Rare weapon at 3 of 3, lowered enhancements, loose gem levels, and adding a gem slot. See "Weapon gems" in `docs/research/in-game-findings.md`.
- **Layout bug, Selected panel** (1.0.4, seen 2026-12-30 at the default 1440×900): a weapon whose gem has a long description scrolls a little and cuts off "Remove from backpack", though there's free height below the panel. Seen on a Legendary Undergrowth Staff with a Gem of Burning (`.fields` 344 px tall in 329). Cause not known yet; start with `fit.js` and the `.inventory .detail` rules in `app.css`. Selecting an item must still never resize the inventory.
- **Layout bug, Add item** (1.0.4, seen 2026-12-30): in the "All" category, long internal names without spaces (`Ability_JumpAttack_SlashUp_2H_…`) run over the neighbouring cards and add a sideways scrollbar.

## 2. Cleanup

- **The test character "Equip Test"** (`keen games\Enshrouded\default\character4.ksd`, a Lab copy of Steam character1): delete it in-game when testing is done.
- **The Steam test character "Steam Closed"** (made in the game as "Steam Test"; `remote\character3.ksd`, played in Steam `world0`): delete it in-game when testing is done.
- **The test character "Places Test"** (`keen games\Enshrouded\default\character3.ksd`, a Lab copy of Steam character2): delete it in-game when testing is done.
- **The test character "Fog Test"** (`keen games\Enshrouded\default\character2.ksd`, a Lab copy of Steam character2): delete it in-game when testing is done.
- **The test character "Leftover Checks"** (`keen games\Enshrouded\default\character1.ksd`): delete it in-game when testing is done. Every earlier test character, and the six unused copies in the Steam folder, were removed on 2026-10-26 (to the Recycle Bin).
- **In-game checks:** always use a new throwaway world. Test characters were played in Steam `world0` (session A, and "Final Check"), and the game saved that world.
