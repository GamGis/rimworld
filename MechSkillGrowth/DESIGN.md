# Mechanoid Skill Growth — v0.2 design

## Scope

- Standalone RimWorld 1.6 + Biotech mod. It does not require MaidnoidAdventures or Gege's modification mod.
- Every player-owned mechanoid that can perform a skilled work type may learn that skill.
- Skills progress independently. A mech's `mechFixedSkillLevel` is the starting level for every learnable skill.
- Maximum effective level is 20. Experience never decays.
- Experience is awarded only while the current job toil declares an `activeSkill`; movement and hauling toils do not grant experience.
- Combat skills are not learned unless the mech race exposes a matching work type. v0.1 is a work-skill system.

## State ownership

`Comp_MechSkillProgress` is injected into mechanoid race defs before a game is loaded. Each pawn owns one saved dictionary from `SkillDef` to accumulated experience. No global pawn scan or per-map state is used.

The effective level is:

`clamp(mechFixedSkillLevel + levels earned from accumulated XP, 0, 20)`

Level thresholds reuse `SkillRecord.XpRequiredToLevelUpFrom`, so progression follows the vanilla level curve. The default work learning rate is 0.1 XP per active work tick and can be scaled in mod settings.

## XML extension

Other mods can place this extension on a mechanoid `ThingDef`:

```xml
<modExtensions>
  <li Class="MechSkillGrowth.MechSkillGrowthExtension">
    <skillFactors>
      <li>
        <skill>Mining</skill>
        <factor>1.5</factor>
      </li>
      <li>
        <skill>Crafting</skill>
        <factor>0.75</factor>
      </li>
    </skillFactors>
  </li>
</modExtensions>
```

Unlisted skills use factor `1`. A factor of `0` disables growth for that skill.

## MaidnoidAdventures coexistence

When MA is active it yields ownership of the vanilla skill callsites and Mech Work Tab display to this mod. This mod reads MA's soft `MaidnoidAdventures_MechSkillLevelOffset` stat and adds that global reward bonus after calculating the independently learned skill level. Learned XP remains owned by this mod and is not rewritten when an MA bonus changes.

## Integration boundary

The mod owns its experience data and all replacements of vanilla per-pawn `mechFixedSkillLevel` reads. Optional Mech Work Tab display patches only change the shown number, colour and low-skill warning; the third-party DLL is not modified.

Gege's Skill Level and Work addon is outside v0.1 and is declared incompatible because it owns the same callsites. MA coexistence is implemented but still requires in-game verification before it is claimed complete.

## Protocol system

v0.2 adds a mech-owned protocol profile without attaching the human `GeneTracker` to
mechanoids. `Comp_MechSkillProgress` remains the only owner of per-pawn MSG state and now
saves the installed protocol defs beside the existing skill experience dictionary.

- Installing a protocol core replaces the previous protocol profile. It never deletes or
  rewrites learned experience.
- Skill aptitude protocols add -8, -4, +4, or +8 to one skill after learned level is
  calculated. The final level is still clamped to 0–20.
- Negative protocols reduce mech energy consumption and positive protocols increase it.
  The combined energy-use factor is clamped to 50–200%.
- Protocols sharing an `exclusionTag` cannot be assembled together. A skill protocol also
  cannot be installed on a mech that cannot perform work using that skill.
- General protocols can modify movement, incoming damage, and melee damage. Their effects
  are applied through stat parts, not by rewriting race defs.

## Protocol production loop

1. A protocol analyzer studies one player-owned mech for 12 in-game hours. The analyzed
   mech receives a five-day analysis cooldown and the analyzer creates one protocol chip.
2. Protocol chips are hauled into powered protocol data banks. Chips are reusable and are
   never consumed by assembly.
3. A protocol assembler can select chips from its linked, powered data banks. Its base
   complexity is 6; each linked, powered processor adds 2.
4. A researcher performs the assembly work and creates one protocol core.
5. A player-owned mech installs the core. The core is consumed and its protocol set replaces
   the mech's prior set.

The buildings reuse Biotech building and gene icon paths because Biotech is a hard
dependency. No vanilla texture is copied or modified. The data bank is a normal dedicated
`Building_Storage`, avoiding a second bespoke container/haul implementation and keeping
storage filters, hauling, and save behavior in vanilla ownership.

## Archite protocols

Archite protocols are excluded from the analyzer pool. A hostile diabolus, war queen, or
apocriton rolls once per pawn on its first death to leave a random reusable archite protocol
chip, at 5%, 15%, and 40% respectively. The roll state is stored on the boss pawn so a
resurrected boss cannot roll again. Drops use the same additional-leavings path as vanilla
boss chips and therefore appear by the corpse.

The initial archite pool contains a quantum work core, an efficient reactor, phase armor,
and an inertia-null drive. Each costs one vanilla `ArchiteCapsule` when a core is completed.
The linked data bank stores both chip types and archite capsules. Capsules are checked while
work proceeds and consumed atomically only at completion; cancelling assembly never consumes
them. Protocol chips are never consumed.
