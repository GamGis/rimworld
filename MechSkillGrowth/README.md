# Mechanoid Skill Growth

Standalone RimWorld 1.6 + Biotech mod (`GG.MechSkillGrowth`).

## Player behaviour

- Player-owned work mechanoids gain experience only while their current work toil exposes a real active skill.
- Moving, hauling ingredients and waiting outside a skilled work toil do not grant experience.
- Each skill grows separately from the mechanoid race's normal fixed skill level up to level 20.
- Experience never decays.
- The effective skill is used for crafted quality, bill skill ranges, recipe requirements, construction requirements, sowing requirements, grower availability and the mining alert.
- Select a work mechanoid and use **Skill growth** to inspect its levels and XP.
- The mod settings contain a global experience-rate slider and a level-up notification toggle.
- Mech Work Tab is optional. When present, its tooltip, cell colour and low-skill warning use the relevant grown skill.

## Mech protocols

- Research **mech protocol engineering** after standard mechtech.
- Analyze a player-owned mech for 12 hours to create one reusable protocol chip. The same mech has a five-day analysis cooldown.
- Store chips in powered protocol data banks linked to a protocol assembler. Chips are not consumed.
- Assemble skill aptitude, armor, melee-drive and movement protocols into a one-use core. The assembler has base complexity 6 and each powered processor adds 2.
- Positive protocols increase mech energy use; negative protocols reduce it. Combined energy use is clamped to 50–200%.
- Installing a core replaces the previous protocol profile but preserves all learned skill experience.
- Archite protocols cannot be analyzed. A hostile diabolus, war queen or apocriton can drop one reusable archite protocol chip at 5%, 15% or 40% respectively, checked only on that boss pawn's first death.
- Completing a core consumes one vanilla archite capsule for each selected archite protocol. Protocol chips remain reusable.

## Compatibility

- MaidnoidAdventures yields its overlapping skill patches to this mod. Vivian research and side-story `+2/+3` skill rewards are added on top of learned levels and shown as an MA bonus in the growth window.
- Gege's Skill Level and Work addon is not supported and is declared incompatible.
- MA coexistence is statically implemented but still needs the in-game checks below.

## First in-game check

1. Select a player-owned skilled mech and confirm the **Skill growth** command appears.
2. Record one skill's XP, let the mech perform that work, and verify only that skill advances.
3. Make the mech haul or move and verify XP does not advance during that toil.
4. Save and reload, then verify XP and levels remain.
5. Cross a level boundary and verify the new level affects a bill range or quality roll.
6. If Mech Work Tab is enabled, compare its number, colour and warning with the growth window.
7. With MA enabled, confirm a Vivian dossier or side-story skill reward appears as `MA +N`, changes the effective level, and does not reset learned XP.
8. Analyze a mech, haul the chip into a linked powered data bank, assemble a core, and install it on a compatible mech.
9. Confirm skill aptitude and combat/movement stats change, the shown energy factor matches the assembled profile, and learned XP survives replacing the core and reloading.
