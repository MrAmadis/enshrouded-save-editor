# Critique fixes and the gem picker

Approved by the owner on 2026-12-30: "fix all five first, then build the gem picker inline". Gem facts come from
`docs/research/gems-spires-recipes.md`.

## Part 1: the five fixes

1. **Undo everywhere.** One Undo, in the bottom bar, on every tab; the Skills tab's own button goes. Ctrl+Z undoes and
   Ctrl+S saves. Ctrl+Z in a field with typing that isn't applied yet, or in a search box, stays the browser's. Ctrl+S
   applies the field being typed in first. Both do nothing while a dialog is open.
2. **Unsaved-edits bar.** One opaque line: "11 unsaved edits · Undo · Show". Show opens the list. The bar is always
   there, so the first edit doesn't resize the page, and `fit.js` leaves room for it. Changing the same thing again right
   away is one edit (23 → 27) and one undo step. Changing it back to where it started drops the edit and puts the exact
   old state back.
3. **Gem level when adding.** A loose gem gets a level field (flags `01`, as the game writes them), so Add item offers 1–55.
4. **Keyboard.** Dialogs take the focus, keep Tab inside, close on Esc and give the focus back. The skill tree is one tab
   stop: arrow keys go to the nearest node that way, Enter or Space clicks it, and the focused node shows its card.
5. **Grey text** at least 4.5:1 on every surface, and no text under 11px.

## Part 2: the gem picker

In the Selected panel, under Enhancements:

    GEM
    [icon] Gem of Burning              Change  Remove
           Dealing fire damage applies burning for X…
    LEVEL  [−] 12 [+]   levels 1–55

- **Change** swaps the fields for a searchable list of the 29 gems, in the same panel. A list below the other
  fields would be far down a long panel. Esc or Cancel goes back.
- **The Selected panel never changes the inventory's scale** (owner, 2026-12-30). It is 560 wide with two
  columns, so a fully enhanced weapon fits; only something longer would scroll. The scale stops at 1.15 on Full HD.
- **A new gem** starts at the replaced gem's level, or else at the character's.
- **The slot is open** when the weapon has every enhancement its rarity allows. The game's text says "fully upgrade";
  only Legendary weapons with 5 of 5 were seen. When it's closed the panel says so and offers to set the enhancements.
- **Lowering enhancements or rarity keeps the gem**, and the panel says the slot is closed. What the game does then is unknown.
- **No slot** (record without field bit 5): the panel says so. Adding one isn't offered until it is tested in-game.
- **Remove** empties the slot. The gem isn't put in the backpack.
- **X in the texts** stands for a number the game works out, mostly from the gem's level (`WeaponPowerCreep`, not decoded).

## Approaches considered for the picker

Inline (picked): the weapon stays in view. A pop-up like Add item: more room, but heavy for 29 entries. A plain
dropdown: smallest, but no room for what a gem does.
