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
