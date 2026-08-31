# RimWorld Mod Workspace Guide

This directory is the shared source workspace for Codex and Claude Code. Read this file before inspecting, editing, building, or reviewing any mod.

## Documents

- `AGENTS.md` (this file): rules to follow. Read before any change.
- `RIMWORLD_NOTES.md`: engine traps confirmed by decompiling the game. Read the relevant
  section before building something in an area you have not touched before.
- `WORK_QUEUE.md`: what is planned, in progress, and decided. Design records live here.
- `MAdocuments/`: MaidnoidAdventures lore and scenario design.
- `archive/CHANGES.log`: what was actually built, in order. Reference only, when you need
  the history of one specific change. Not meant to be read front to back.
- `archive/CROSS_REVIEW.md`: past cross-agent review rounds.

## Source Of Truth

- `Source/<ModName>/` is the editable source tree and the ONLY origin. Each mod folder holds everything: `Source/` (C#), plus the full mod content (`1.6/`, `About/`, `Textures/`, `Sounds/`). This whole tree is the git repo; edit here, commit here.
- `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods\<ModName>/` is the local play-test copy and a deployment target only. It holds mod content ONLY — never a `Source/` (C#) subfolder. Never invent edits here; always edit in the workspace and copy out.
- Layout rule (decided 2026-07-20): workspace `Source/<ModName>/` = source-of-truth (code + content); deployed `Mods/<ModName>/` = content only, no C#. Edits flow one way: workspace → Mods.
- `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Data/` and `RimWorldWin64_Data/Managed/Assembly-CSharp.dll` are read-only references.
- `C:\Program Files (x86)\Steam\steamapps\workshop\content\294100/` contains third-party workshop mods. It is read-only reference material. Never alter it.
- Before copying a built DLL into a playable mod folder, confirm RimWorld is closed.

## Collaboration Protocol

1. Read the relevant code, XML, About metadata, and existing work before proposing or editing a change.
2. Read `RIMWORLD_NOTES.md` before touching an unfamiliar engine area. It records the traps we already paid for, each one confirmed against the decompiled game.
3. Append a factual entry to `archive/CHANGES.log` after meaningful work; do not rewrite history. That file is the implementation record, consulted when you need the history of a specific change rather than read start to finish.
4. Preserve existing user changes. Never use destructive Git commands or overwrite unrelated files.
5. Use small, scoped edits. Prefer an existing helper, component, or Def pattern over a parallel implementation.
6. Treat unverified claims from any AI as hypotheses. Confirm them against source, XML, game logs, or the relevant DLL before acting.
7. When handing work between agents, record: changed files, build result, deployment status, in-game checks performed, and remaining uncertainty.

## RimWorld Modding Rules

- Keep gameplay state save-safe: use `Scribe_*` for persistent fields and supply sensible defaults for old saves.
- Harmony patches must fail safely when an optional type, method, field, Def, DLC, or companion mod is absent. Guard reflection targets and leave unrelated gameplay running.
- Keep one owner for shared state. Do not create competing tick loops or multiple patches that fight over the same hediff, relation, job, or connection.
- Prefer event-driven updates, hash intervals, or bounded periodic reconciliation over per-tick global pawn scans. Cache map-wide calculations when every pawn on a map would receive the same result.
- Do not use reward hacking: rewards must be tied to clear gameplay progress, have a narrow scope, and fit the source character or mod's established balance.
- Verify external package IDs from the source mod's `About.xml`; do not infer them from folder names or display names.
- Keep source and deployed DLL synchronized. After a C# change, build the affected project and replace only that mod's matching DLL/source files.
- Prefer `build-deploy.ps1` at the workspace root for this. It builds Release (output paths differ per mod, so it locates the produced DLL), copies it into the workspace `<Mod>/1.6/Assemblies/`, refuses to touch the game folder while RimWorld is running, deploys, and verifies SHA256. Usage: `.\build-deploy.ps1 GravshipGarden` (one or more mods), no argument for all, `-NoDeploy` to build only.

## XML, Localization, And Metadata

- Parse changed XML after editing. Confirm `defName`, `Class`, `MayRequire`, and referenced Def names against actual source data.
- This workspace uses Korean as the default Def text unless a mod already establishes a different convention. Keep English in `Languages/English` and avoid misleading English-only base text.
- Move user-visible C# strings to Keyed translations when practical. Do not leave new Korean literals embedded in shared logic.
- Korean particle syntax must use `(이)가`, `(은)는`, `(을)를`, `(와)과`, `(아)야`, `(이)어`, `(으)로` where RimWorld grammar resolution is intended.
- Korean manuscripts and player-facing text must write exact time quantities with Arabic numerals attached to the unit: `5초`, `5분`, `10분`, `1시간`. Do not spell them out as `다섯 초`, `오 분`, or `십 분`.
- Keep `About.xml` dependencies, load order, workshop description, and actual DLC/mod requirements aligned.

## Verification Standard

For a code change, report at least:

1. Build result for the affected mod.
2. XML validation result for changed XML.
3. Deployment status and matching DLL hash when a playable copy was updated.
4. A short, concrete in-game test checklist.

For a review, lead with real bugs or risks, cite the exact file and line where possible, and distinguish confirmed facts from inference.

## Current Workspace Notes

- MechLovers, MechBaby, CozyCompanions, and MaidnoidAdventures have active cross-mod work. Check their current `Source` and `archive/CHANGES.log` entry before editing.
- MaidnoidAdventures uses optional Silversol mods. Character-specific integrations must remain soft dependencies and preserve the original workshop mods unchanged.
- Before writing MaidnoidAdventures lore, dialogue, rewards, or quests, check `MAdocuments/SILVERSOL_SOURCE_LORE.md`; it indexes the five original mods' Korean ThingDef lore plus related recipes, abilities, hediffs, and Keyed dialogue.
- Before writing dialogue for a MaidnoidAdventures character, also check `MaidnoidAdventures/1.6/Languages/Korean/Keyed/MaidnoidPersonas.xml`. When that character has a persona entry, it is the authoritative voice guide; technical expertise may change what they discuss, but must not erase their established cadence, formality, or habits.
- MoreRaces and CozyAura cache work are queued. Do not start them incidentally while changing another mod.
- Silversol maidnoid workshop folders (read-only reference, `C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\<id>`): 3565656194 maidnoid base `silversol.consti`, 3666728559 Stormmarina `silversol.marina`, 3630900013 Steelvivian `silversol.steelvivian`, 3578749821 SortieLion `silversol.sortie`, 3582470804 Azurtrail `silversol.Azur`.
- QOL-001 reference workshop folders (read-only): 3367195720 Map-Wide Range Psychic Harmonizer `OceanicOxen.MapWideRangeHarmonizer`, 3718099460 Psychic Emanator - Improvements `HyouSol.PsychicEmanatorChanges`.
- Mech skill reference (read-only, has C# source in src/): 3266163248 Mechanoid Modifications Addon - Skill Level and Work `Gege.mechanoidmodificationsLevelAndWork` — defines the `MechAdditionalSkillLevel` stat used for the planned Vivian 10/10 reward (see WORK_QUEUE MA-002).
