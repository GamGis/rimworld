# Cross-Review Queue

Use this file for proposals that need a second agent's technical review before they are treated as implementation work. `CHANGES.log` records completed work; this file records hypotheses, evidence, and review verdicts.

## Rules

1. A proposal is not a fact. Do not edit or deploy from a proposal until its claims have been checked against source, XML, logs, or a relevant DLL.
2. The proposer must state the exact target, expected behavior, evidence, risk, and test plan.
3. The reviewer must independently inspect the evidence. Mark each key claim as `Confirmed`, `Partial`, `Rejected`, or `Needs in-game test`.
4. Keep implementation separate from review. If a proposal is accepted and implemented, add the factual result to `CHANGES.log` and mark this item `Implemented` here.
5. Preserve rejected proposals as short records. They prevent the same plausible-but-wrong fix from returning later.

## Status Labels

- `Draft`: idea only; no evidence yet.
- `Reviewing`: evidence is being checked.
- `Accepted`: technically supported; ready to implement.
- `Rejected`: evidence contradicts the proposal.
- `Implemented`: code was changed; link the matching `CHANGES.log` entry.
- `Needs in-game test`: code is built but behavior is not yet verified in RimWorld.

---

## MA-001 - Stormmarina and Phantomsail joint ST-05 connection

**Status:** Implemented (in-game verified 2026-07-19; see matching `CHANGES.log` entry)

**Goal:** When Stormmarina and Phantomsail are jointly recruited, preserve one primary ST-05 bandwidth link on Stormmarina and grant Phantomsail a separate non-bandwidth auxiliary channel. A lone Stormmarina or Phantomsail should retain the primary link.

**Observed symptom:** Joint recruitment produced 7/6 bandwidth and one uncontrolled mech. Neither expected connection hediff was visible immediately after recruitment.

**Confirmed evidence:**

- Original Stormmarina `About.xml` package ID is `silversol.marina`; the add-on's `MayRequire` gate matches it.
- `자매 경쟁 강박` appeared in-game, confirming the Marina-specific add-on Defs are loaded.
- Original `Marina.WorldComp_MarinaOnce.EnsureMarinaHasConnectHediff(Pawn)` was decompiled. It only creates and adds `ST05connect`; it does not assign an overseer, change faction, or otherwise create control wiring.
- The affected pawns reported `통제권: 꼬마 (대역폭 부족)`, so the observed failure is a missing bandwidth discount, not a missing overseer assignment.

**Current implementation:**

- `MarinaFleetProgressUtility.ReconcileFleetConnections()` chooses one primary recipient and removes the primary link from every other Stormmarina/Phantomsail.
- New links are given an explicit usable severity (`0.9` for the original primary link, `1.0` for Phantomsail's auxiliary link).
- Recruitment and pawn spawn request a next-tick reconciliation; a 600-tick fallback remains for recovery after load or delayed spawn.

**Review question:** Does any original Stormmarina component remove or overwrite the custom auxiliary link, or does its asynchronous recruitment path delay faction assignment beyond the scheduled reconciliation?

**Required in-game test:**

1. Restart RimWorld and load the current save with both units present.
2. Allow at least 10 in-game seconds after load.
3. Verify Stormmarina has `연결: ST-05` and Phantomsail has `연결: ST-05 사략 보조 채널`.
4. Verify bandwidth changes from 7/6 to a non-overloaded value and both units remain controlled.

**In-game test result (2026-07-19, user screenshots):**

- Stormmarina shows `연결 : ST-05 (동기화)` and `자매 경쟁 강박`; controller is 꼬마.
- Phantomsail shows `연결: ST-05 사략 보조 채널`; controller is 꼬마.
- Bandwidth changed from 7/6 to 4/6; both units are controlled. Verdict: Confirmed.

**Do not apply without re-review:** A proposal to replace the original `EnsureMarinaHasConnectHediff` prefix with a postfix because it allegedly assigns overseers. The original method was verified to add only the connection hediff, so that rationale is rejected.

---

## MR-001 - Monotone-composition mood shows without the species-diversity precept

**Status:** Implemented (2026-07-20; in-game verified same day — mood no longer appears without the precept)

**Goal:** `SpeciesDiversity_Thought_SpeciesUnity` mood stages must appear only when the pawn's ideology actually has the `SpeciesDiversity_Precept_SpeciesUnity` precept.

**Affected mods/files:**

- `MoreRaces/Source/Precept.cs` (`ThoughtWorker_Precept_SpeciesUnity`)
- Deployed XML lives only in `Mods/MoreRaces/1.6/Defs/Thoughts.xml`, `Precepts.xml` (workspace `Source/MoreRaces` has no `1.6` tree — sync gap noted below)

**Observed behavior or request:** The `단조로운 구성` mood appears even when the ideology has no species-diversity precept (WORK_QUEUE MR-001).

**Proposed change:**

1. Delete the `CurrentStateInternal` override in `ThoughtWorker_Precept_SpeciesUnity` and move the species-count staging logic into `ShouldHaveThought`, keeping the existing colonist/slave/prisoner and `p.Map == null || !p.Spawned` guards. The redundant manual `HasPrecept` lookup can then be dropped because the vanilla base gate covers it.
2. While touching this method, add the queued `(Map, Ideo)` species-count cache with a short tick-stamp (e.g. 250 ticks) so each evaluation does not rescan `FreeColonistsSpawned` per pawn.

**Evidence supplied by proposer:**

- `MoreRaces/Source/Precept.cs:49-95`: the class overrides BOTH `ShouldHaveThought` (which contains the `HasPrecept` check) and `CurrentStateInternal` (which contains the stage logic but no precept check).
- Decompiled `RimWorld.ThoughtWorker_Precept` from the game's `Assembly-CSharp.dll` (ilspycmd 10.1.1): vanilla `CurrentStateInternal` is the ONLY caller of `ShouldHaveThought`, and it gates on `ideo.cachedPossibleSituationalThoughts.Contains(def)` (populated from active precepts' `PreceptComp_SituationalThought`) plus an NPC-faction check before calling `ShouldHaveThought`.
- Because the mod replaces `CurrentStateInternal`, the precept gate and the NPC gate never run, and the mod's own `ShouldHaveThought` is dead code. The thought is therefore evaluated for every pawn with any ideology — exactly the observed symptom.
- `Precepts.xml` correctly links the thought via `PreceptComp_SituationalThought`, so once the override is removed the vanilla gate works with no XML change.

**Risks / compatibility concerns:**

- Save-safe: situational thoughts are recomputed continuously; no scribed state changes.
- Colonists in ideologies WITH the precept keep the same stages/values; pawns without it lose the mood, which is the intended fix.
- Cache must be invalidated by tick-stamp only (no event wiring needed at 250-tick staleness); key must include the ideology because different ideos on one map count different member sets.

**Required verification:**

- Build: MoreRaces (SpeciesDiversity.dll) Release build, 0 errors.
- XML: no XML change expected; re-validate `Thoughts.xml`/`Precepts.xml` untouched.
- In-game: (a) ideology without the precept shows no `단조로운 구성`; (b) ideology with the precept still shows correct stage for 1 / 2-3 / 4+ species; (c) mood updates after recruiting a new species within ~250 ticks.

**Reviewer findings:**

- Claim: vanilla `ThoughtWorker_Precept.CurrentStateInternal` performs the precept gate and is the sole caller of `ShouldHaveThought`.
- Verdict: Confirmed (direct decompilation of the installed game's `Assembly-CSharp.dll`, quoted above; not inferred).
- Evidence: decompiled body shows `GetFirstPreceptAllowingSituationalThought` NPC gate and `cachedPossibleSituationalThoughts.Contains(def)` check before `ShouldHaveThought(p)`.

**Decision:** Ready to implement (pending Codex counter-review if desired). Separate follow-up: `Source/MoreRaces` lacks the mod's `1.6` XML/About tree — copy the deployed XML back into the source workspace when implementing so source stays the editable origin per AGENTS.md.

---

## CC-001 - CozyAura mascot mask cache

**Status:** Implemented (2026-07-20; in-game verified same day — aura mood displayed normally, +14)

**Goal:** Stop rescanning the colony animal list for every colonist when computing the shared per-map mascot mask.

**Affected mods/files:** `CozyCompanions/Source/CozyMascotRegistry.cs` (`GetMascotMaskOnMap`)

**Evidence supplied by proposer:**

- `GetMascotMaskOnMap` is called from three places in `ThoughtWorker_CozyAura` (state, label, description), each evaluated per colonist.
- Decompiled `Verse.MapPawns.SpawnedColonyAnimals` (installed game DLL, ilspycmd): the property clears and rebuilds its result list from `SpawnedPawnsInFaction` on EVERY access — no vanilla caching — so each call was O(player-faction pawns).

**Change:** Added a static per-map cache inside `GetMascotMaskOnMap` keyed by `map.uniqueID` with a 250-tick stamp (`now < entry.tick` treated as stale to survive save switches). All three call sites benefit; scan logic and mood behavior (per-mascot stages, stacking) unchanged.

**Risks:** Mask updates (new mascot tamed, mascot downed/dead) can lag up to 250 ticks (~4 in-game seconds) — acceptable for a mood aura. No scribed state; save-safe.

**Required verification:** In-game: aura mood stages unchanged with 1 / several mascots; label and description still list correct names; mood appears/disappears within a few seconds of mascot arrival/death.

---

## QOL-001 - Mapwide psychic harmonizer review against reference mods

**Status:** Implemented (review finding: feature was already implemented and active; in-game verified 2026-07-20 — harmonizer mood applied across the map)

**Goal:** Psychic harmonizer mood applies to all valid pawns on the same map (WORK_QUEUE QOL-001).

**Reviewer findings (2026-07-20):**

- Claim: the harmonizer patch is missing or inactive, since the user observed near-only mood effect.
- Verdict: Rejected for the current build. The deployed `MapwidePsychicArtifacts.dll` (hash 62B36527..., built 2026-07-19 00:09) is byte-identical to the source-tree DLL and contains all four patch classes. Player.log from the 2026-07-19 evening session shows the mod loaded, no transpiler mismatch warnings (our transpilers log a warning when they fail to find the range check), and no Harmony exceptions. The symptom most likely predates the 2026-07-19 deployment.
- Reference mod comparison: `OceanicOxen.MapWideRangeHarmonizer` (workshop 3367195720, decompiled) transpiles the same two targets (`HediffComp_PsychicHarmonizer.AffectPawns`, `Thought_PsychicHarmonizer`) by deleting fixed-length IL blocks around the `range` field load. Our implementation replaces only the `range` field read with +infinity and warns on mismatch — same effect, strictly safer. `HyouSol.PsychicEmanatorChanges` (workshop 3718099460) is XML-only comps removal; our `PsychicEmanator_Improvements.xml` already covers it plus `specialDisplayRadius` removal (the queue's separate range-ring UX item is therefore already done).
- Vanilla targets decompiled from the installed game DLL: both `AffectPawns` and `Thought_PsychicHarmonizer.ShouldDiscard` read `Props.range` via a plain field load, which our transpiler matches.

**Cleanup done under this review (no DLL rebuild needed):**

- `About.xml`: added `steamWorkshopUrl`/`downloadUrl` to the Harmony dependency (fixes the Player.log metadata warning); synced to the deployed copy.
- Deployed mod's stale `Source` folder was missing `PsychicHarmonizerPatches.cs`/`PsychicEmanatorPatches.cs`; synced all source files from the workspace.

**Required verification:**

- In-game: pawn far across the map (well beyond 38 tiles) from a harmonizer wearer gains and keeps the harmonizer mood; emanator soothe applies map-wide; no range ring on the emanator; no warnings in the log.

---

## REL-001 - Codex pre-release review (2026-07-21) - claim-by-claim verdicts

**Status:** Reviewing (verified by Claude against source; per-item disposition below)

Codex reviewed all six released mods for workshop update readiness. Claude independently re-verified each claim:

1. **GG Royalty guard** - `Confirmed` and **Implemented** same day. `GG_AnimaSeedPlanting.xml`'s three conditionals had nomatch->Add ops targeting `Plant_TreeAnima/plant`, which does not exist without Royalty -> patch error. All three ops are now wrapped in an outer PatchOperationConditional on the tree's existence (PatchOperationSequence in match, nothing in nomatch). XML valid, deployed.
2. **ML dual ship-ending implementations** - `Confirmed`. `Patch_ShipEnding.cs` auto-sends mech lovers within 10 cells of the ship at CountdownEnded; `Patch_MechLoverEndings.cs` provides explicit casket/shuttle boarding. Coexistence means an unboarded nearby lover still auto-departs. Disposition: during ML release prep, delete the old auto-send patch and keep explicit boarding (matches the existing WORK_QUEUE ML-001 plan to merge after boarding tests).
3. **CC global PawnGenerator block** - `Confirmed`. `Patch_PawnGenerator_BlockWildMascots.Prefix` returns false without setting `__result` -> callers receive null Pawn (NRE risk in other mods/events). Disposition: fix during CC release prep - remove the global prefix (wander-in + incident-candidate blocks already exist) or narrow to kind-selection sites; if kept, set `__result` safely is NOT possible (must return a pawn), so removal/narrowing is the fix.
4. **Missing translations** - `Confirmed`. CC: exactly 11 Cozy_* keys used in C# have no English Keyed entry. ML: `MechLovers_Setting_MechSocial`(+`_Tip`) exist only in code, missing in BOTH languages. Disposition: add during respective release prep.
5. **Workspace sync gaps** - `Confirmed` and **Resolved** same day: `.claude/` added to .gitignore; MoreRaces SpeciesDiversity PNG/DDS copied into the workspace; MA workspace<->Mods drift resolved - the two deployed-side text refinements (persona wording polish, MarinaChoice speaker prefix removal) were adopted INTO the workspace as canonical, replaced persona variants added to LegacyPersonaTexts, then MA content mirrored workspace->Mods (0 hash mismatches; also restores 2 Korean DefInjected files missing from the deployed copy).
6. **Debug-config deployed DLLs (GG/MM/PA) + per-mod output paths** - `Plausible` (Codex decompile; not re-verified). Disposition: queued - standard build+deploy script.
7. **MM duplicate fishing patches** - `Plausible` (both files exist; depth not re-verified). Disposition: queued for next MechanoidMilk release.

**Decision:** Items 1 and 5 closed. Items 2-4 folded into the release-prep checklists in WORK_QUEUE (REL section). Items 6-7 queued.

---

## Template - Copy Below For A New Proposal

## ID - Short title

**Status:** Draft

**Goal:**

**Affected mods/files:**

**Observed behavior or request:**

**Proposed change:**

**Evidence supplied by proposer:**

-

**Risks / compatibility concerns:**

-

**Required verification:**

- Build:
- XML:
- In-game:

**Reviewer findings:**

- Claim:
- Verdict: Confirmed / Partial / Rejected / Needs in-game test
- Evidence:

**Decision:**

---

## GG-002 - 중력선 정원 타일 경계 페이드 복원

**Status:** Implemented by Claude, awaiting GPT verification + in-game test

**Goal:** 중력선 substructure 위 GG 정원 지형(흙/얕은물/비옥토양/온천)의 경계를 자연 지형처럼 부드럽게 잇는다. (창작마당 댓글: "칼로 자른듯 날카롭게" 나옴)

**Affected mods/files:**
- GravshipGarden/Source/Patch_GravshipTerrainEdgeFade.cs (신규)

**Observed behavior or request:** 물/흙 타일을 붙여 깔아도 자연 지형처럼 부드러운 테두리가 아니라 하드 엣지로 잘림.

**Proposed change:** 렌더 메서드 Verse.SectionLayer_Terrain.Regenerate 실행 구간에만 TerrainGrid.FoundationAt(IntVec3)이 null을 반환하게 하여, 경계 페이드 조건을 통과시킨다. 스레드로컬 플래그(Prefix set / Finalizer reset)로 스코프 한정.

**Evidence supplied by proposer:**
- 디컴파일 SectionLayer_Terrain.cs L86 경계 조건에 `FoundationAt(item)==null && FoundationAt(c)==null` 존재 → Foundation 위 지형은 페이드 submesh 미생성.
- 같은 파일 전체에서 FoundationAt 호출은 L86 한 곳뿐(grep 확인) → 렌더 스코프 동안 null 처리해도 부작용 최소.
- 바닐라 Soil/SoilRich edgeType=FadeRough, WaterShallow=Water(자연 블렌딩 대상). GG는 별도 TerrainDef를 만들지 않고 바닐라를 패치만 하므로 edgeType 정상.
- GG 지형은 substructure 보존 위해 layerable 필수(GG_GravshipSoil.xml 주석) → 조건 우회 불가, 렌더 레벨 해법만 가능.

**Risks / compatibility concerns:**
- 렌더 핫패스(섹션 재생성)에서 FoundationAt에 스레드로컬 bool 체크 추가 — 호출당 극소 비용, 페이드 submesh 증가분이 실제 비용.
- Regenerate 내 다른 렌더 서브콜이 FoundationAt(IntVec3)을 쓰면 함께 null 처리됨 — 파일 내 유일 호출이라 현재는 없음. 상위 스택에서 SectionLayer_Terrain.Regenerate가 호출하는 GetMaterialFor/AllowRenderingFor 등이 FoundationAt을 안 쓰는지 GPT 재확인 요망.
- Finalizer는 __exception 반환으로 예외 전파 유지(삼키지 않음).
- edgeType=Hard 건설 바닥은 원래 조건에서 제외되어 영향 없음(목재/석재 타일 불변).

**Required verification:**
- Build: 완료(해시 8B5344C4A288CFC1, 컴파일 클린).
- XML: 해당 없음(C# 전용).
- In-game: (1) 중력선 위 흙-물 인접 경계가 자연스럽게 섞이는지 (2) 중력선 밖 일반 지형/건설 바닥 렌더 변화 없는지 (3) 성능(TPS/프레임) 저하 없는지 (4) 저장/로드 후 정상.

**Reviewer findings (GPT):**
- Verdict: Confirmed (범위 축소 조건부).
- Evidence: Regenerate 내 FoundationAt 사용은 경계 조건 1곳뿐, GetMaterialFor/AllowRenderingFor 추가 호출 없음, TerrainAt(c)는 FoundationAt 미호출(재귀 없음), ThreadStatic+Finalizer 정리 정상·예외 미삼킴, TPS 영향 미미(메시 재생성 시에만).
- 개선 요구: 범위가 넓음 → 렌더 중 "우리 지형" 셀일 때만 null 처리하도록 필터 추가(TerrainAt(c) → Patch_GravshipSoilUnderGrid.OurTerrains).

**Applied (Claude, 2026-07-21):** GPT 권장 Prefix로 교체 — InRegenerate + __instance.TerrainAt(c)가 OurTerrains(Soil/SoilRich/WaterShallow/HotSpring)에 속할 때만 __result=null. 재빌드/배포(해시 7B4D60CEC139E56C).

**Decision (2026-07-21, 인게임 확인 후):** A 유지. 내부 블렌딩(물↔흙↔비옥토↔온천)은 자연스러워짐 — 실제 개선이라 유지. 정원 외곽(정원↔금속 갑판)은 Substructure(renderPrecedence=399, edgeType=Hard) vs 흙(340) 때문에 엔진 규칙상 페이드 불가로 확정 — FoundationAt 우회와 무관. GG-002는 "내부 경계 개선 완료 / 외곽 마감 미해결(부분 완료)". 외곽은 precedence 해킹 대신 '정원 테두리/프레임' 디자인으로 후속(GG-003, LATER). GPT 최종 추천도 동일(당장 되돌리지 않기, 완료 아닌 부분 완료로 관리).

---

## ML-HB-001 - 충전 침대·하렘 침대 인게임 대응 교차 검토 (2026-08-08)

**판정:** 폐기물 제거와 하렘 침대 틱 캐시는 유지. 충전 침대에는 확인된 기능 문제 2건이 남아 있다.

1. **폐기물 대응:** 최초 `CompProperties_ThingContainer` 추가는 즉시 발생한 null 원인은 막았지만,
   기존 침대가 저장된 세이브에는 comp 노드가 없어 `innerContainer`가 null이 되는 마이그레이션 문제를
   만들었다. 후속 변경에서 폐기물 comp 쌍을 모두 제거했고 현재 XML·배포 DLL도 그 상태다. 붙여 넣은
   최초 보고의 `폐기물이 가득 참` 인스펙트 안내는 현재판에는 적용되지 않는다.
2. **하렘 침대 캐시:** 하렘 침대에만 제한되고 `DeSpawn`에서 항목을 제거하며, 작업공간과 배포 DLL 해시도
   일치한다. 동일 틱 안에서도 폰이 눕거나 일어날 수 있어 최대 한 틱 낡은 목록을 반환할 수 있다는
   정확성 한계는 있으나, 현재 사용처의 연인 탐색·효과 확산에서는 치명적이지 않다. 성능 수정은 유지한다.
3. **충전 침대 슬롯 충돌(확인):** `FreeSlotFor`가 `OwnersForReading`을 보지 않고 첫 빈 물리 슬롯을
   반환한다. 바닐라는 소유자의 슬롯을 배정 목록 인덱스로 고정한다. 따라서 메카가 깨어 있는 소유자의
   슬롯을 먼저 차지하거나, 두 사람이 소유한 침대에 세 번째 예약자로 들어가 정착민 취침을 막을 수 있다.
4. **충전 속도·UI(확인):** 커스텀 충전은 눕는 자세를 위해 `currentCharger`를 설정하지 않는다.
   그 결과 `Need_MechEnergy.FallPerDay`가 계속 적용되어 하루 50 회복 코드의 실효치는 기본 활성 소모
   10을 뺀 약 40이다. `GUIChangeArrow`도 커스텀 충전을 알지 못한다.
5. **`StopDead` 설명(부분):** 바닐라와 같은 호출을 추가한 것은 안전하지만 `PawnUtility.GetPosture`는
   경로 상태를 보지 않고 `jobs.posture`와 `IsCharging`만 본다. 따라서 이것이 서 있던 원인이었다는
   설명은 확인되지 않았다. 인게임 자세 결과는 별도 검증이 필요하다.

**다음 수정 기준:** 메카는 현재 누운 자기 슬롯은 유지하되 새 슬롯은 미배정 슬롯에서만 고른다.
충전 보정과 UI 표시는 `currentCharger`를 건드리지 않는 단일 헬퍼/패치로 묶어 자세 판정과 경쟁하지 않게 한다.

---

## MA-004 - 지휘 임플란트·퇴각·1장 6편 첫 인게임 교차 검토 (2026-08-08)

**판정:** 연결 생성 자체는 확인됐지만 생성 오류와 퇴각 전환 결함이 있었다. 원인 4건을 확인해 수정·배포했다.

1. **임플란트 부위 오류(확인):** 바닐라 `StartingHediff`에는 부위 필드가 없고
   `HealthUtility.AddStartingHediffs`는 `pawn.health.AddHediff(def)`만 호출한다. 따라서
   `ImplantHediffBase`를 그대로 시작 헤디프로 넣으면 `Hediff_Implant.PostAdd`가 null Part를 보고한다.
   전용 `Hediff_Implant` 하위 클래스가 base `PostAdd` 전에 뇌를 지정하도록 고쳤다.
2. **퇴각 지연(확인):** 기존 `LordJob_ExitMapBest`는 `LordToil_ExitMap`의
   `interruptCurrentJob`를 false로 생성한다. 새 Lord에 들어가도 진행 중 공격 잡은 끝나지 않았다.
   전용 Lord가 이 옵션을 true로 사용하며, 60틱 검사에 맞춘 1~2초 경직 종료와 동시에 퇴각 duty를 적용한다.
3. **이름 표시(확인):** 전체 이름을 `NameSingle`에 넣어 `ToStringShort`도 전체 이름이 됐다.
   `NameTriple(first, nick, last)`로 분리해 지도에서는 `하운드`, 정보창에서는 전체 이름을 사용한다.
4. **생포 후 진행 정지 위험(확인):** 1-6의 `WaveDefeated`가 `IsPrisonerOfColony`를 제외하지 않았다.
   포로가 의식을 회복하면 적으로 계속 추적될 수 있어 1-7 발행이 막힌다. 포로를 격퇴 판정에 포함했다.

**저장 호환:** 기존 통짜 이름은 해당 PawnKind와 알려진 정확한 문자열이 함께 맞을 때만 변환한다.
null 부위 임플란트가 로드 중 제거된 기존 간부는 PawnKind의 `startingHediffs` 계약을 확인한 뒤 뇌에 복구한다.
진행 중인 1-6은 다음 틱 판정에서 포로를 제거하므로 다시 발행할 필요가 없다.

**재검증:** 반장 다운 직후 1~2초 경직, 즉시 공격 중단, 실제 지도 이탈과 짧은 이름 `하운드`를 확인한다.

**인게임 확인(2026-08-08):** 생포한 반장을 사용한 1-7에서 `회수대 반장 심문 결과` 편지와 생포 전용
본문이 정상 출력됐다. 생포 마일스톤부터 후속 퀘스트 완료까지의 경로는 확인 완료다. 다음 세션에는
수정판 반장 사망 직후 지휘 메이드노이드의 경직·즉시 퇴각과 1-7 잔해 분석 분기를 확인한다.

**추가 인게임 결함(2026-08-08):** 유니카 이름 풀이 성·이름 각 8개라 짧은 이름 후보가 고갈되어 한 습격에
`하린` 3명, 완전히 같은 `베르크 하린` 2명이 생성됐다. `NameResolvedFrom`이 `UsedThisGame`을 검사하지만
150회 실패 뒤 마지막 중복을 반환하는 바닐라 경로를 확인했다. 두 적대 문화의 성·이름을 각 32개로 늘렸다.
또한 하운드는 `fixedGender` 누락으로 여성 생성이 가능했으므로 남성으로 고정했다.

라이언하트 코어가 봉인된 중앙 유적에 들어간 직접 원인은 `TryDeliverRecoveredCore`의
`GenPlace.TryPlaceThing(core, targetMap.Center, ..., ThingPlaceMode.Near)`였다. 접근성 검사가 없었다.
반장/시체/플레이어 폰 순으로 기준점을 고르고, 기존 퀘스트 코어는 플레이어 폰이 OnCell로 도달할 수 없을 때
저장 플래그를 사용해 한 번만 재배치하도록 수정했다.

---

## ML-HB-002 - ASEL 안전 가드·하렘 침대 2차 성능 검토 (2026-08-08)

**판정:** Claude의 ASEL 원인 분석과 MechLovers 가드는 맞다. 하렘 침대 1차 캐시는 안전하지만
프로파일러에 남은 비용을 다루지 못해 2차 수정이 필요했다.

1. `PawnComponentsUtility`의 관계 추적기 생성 조건과 `TryInteractRandomly`의 워커 가중치 계산 경로를
   대조했다. 공용 `IsSocialMech`의 `p.relations == null` 가드는 시작/수신 양쪽 후보를 함께 닫으며,
   외부 모드를 패치하지 않는 방향이 맞다.
2. 충전 침대 슬롯 보존과 전용 `BodyAngle` 패치는 바닐라 1.6 구현과 일치한다. 각도 패치는
   `Building_ChargingBed`에 실제로 누운 메카만 대상으로 하므로 다른 침대와 다운 상태를 침범하지 않는다.
3. 5명 기준 `JobDriver_JoinHaremBed` 76.7us/호출, 19.95%가 남았다. `CanUseBedNow` 안의
   `AnyUnoccupiedSleepingSlot`이 점유 캐시와 별도로 전 칸을 매 인원·매 틱 스캔하고, 전체 침대
   유효성 검사도 매 틱 반복되는 것을 확인했다. 점유 캐시를 단일 소유자로 합치고 전체 검사를
   처음 60틱 간격으로 제한한 뒤 사용자 결정에 따라 게임 내 6시간(15,000틱)으로 늘렸다.
   소멸·금지·하렘 해제는 기존 실패 조건이 즉시 처리한다.
4. 두 모드 Release 빌드와 XML 파싱, 로컬 배포·해시 일치를 확인했다. 실제 TPS 수치와 충전 침대
   방향은 다음 인게임에서 재확인한다.
