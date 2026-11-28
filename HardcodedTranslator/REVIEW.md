# HardcodedTranslator native review — 2026-10-26

1.7.4985 rev1269, original Main array cloned into fresh isolated profiles. Original workshop assets/DLLs remain read-only. No normal ModsConfig change.

## Confirmed bug and correction

`HardcodedDictionary.LoadFile` used `^(?:pattern)$`. The $ anchor accepts the position before a final LF. Native run `72be9c3a79db4863abf62f643b8fc2f2` proved that `由 QA 이름 换装\n` lost its newline under a supposedly whole-string rule. First changed anchors to `\A(?:pattern)\z`. The same assertion now passes; intended captures/exact/fragments are unchanged.

## Passed runs

- Korean core `23f9bfd6dd104b9ab05ab5a572360e26`: 40 checks including boundaries, 1 native save/load.
- English/no-dictionary `da2f9d54b0ea4db396a4525dc785a3de`: 36 checks, 1 save/load, zero product Harmony hooks.
- Original source mods `15f0343988a24e9e94b8575a967aa087`: 52 checks, 1 save/load. Fresh profile adds verified `eddie.milianchancellor` (3805398647) and `toushin.harbingerbeast` (3822732534) only. Source DLL paths/hashes are recorded in report.

Actual 8 product hook targets installed. Native OnGUI Label/LabelEllipses/ButtonTextWorker/ButtonTextSubtle calls observed after product prefixes, native CalcSize/CalcHeight measure translated text, native Message and static/lazy ActiveTip tested. Korean/English/unmapped Chinese/null/empty unchanged. Regex captures and mixed Keyed/fragments passed. Native original Regent commands render Korean through Command.GizmoOnGUI while their stored labels remain Chinese. Actual sync command produces translated unmet-mechanitor message. Native Harbinger component rejects its unlearned ability; actual returned reason sent through the same Messages overload used by its UI is translated; original inspect fragments translated. Harbinger ability-window mouse click itself was not exercised.

The shipped log reports **2 files / 43 exact + 3 regex + 3 fragment = 49 rules** (not 50). Prototype report's Harbinger 27 is actually 26 XML entries. No translation entries were removed by this review.

## Build/deployment

Official build-deploy succeeded for 1.6 and 1.7. XML 4 files parse successfully. Both playable DLL hashes match workspace:
- 1.6: 62362432A347B75EA3A58F38078E53EEAC8CE775B96E94D3C7EF85C60EBB2D6A
- 1.7: BA8F1FDC382AAE19C023B2614A17FCDBB3497C3CB51FFD50B76A9C462806B1F8

A follow-up adds a 25ms regex bound and disables only a timed-out rule once, under the existing dictionary lock. Native run `a1c8d7cb8c384e058d2f435a84735da8` passed 56 checks/1 save-load including the original mods again. The actual private XML loader received an invalid regex plus a catastrophic nested-quantifier rule from a file in this run directory only. Invalid syntax skipped; pathological match returned original text in measured 17.4ms, removed that rule once and preserved other translations/cache. The finite bound applies to all shipped patterns. No 1.6 runtime, screenshot-based clipping, every custom GUI.Label path, long-term FPS or hot language switching claim. Exact matching also deliberately does not translate a source sentence embedded in a larger unrelated/rich-text string; use an explicit fragment/pattern rule for that case.

## Manual follow-up

Check actual visual wrapping/tooltips at usual UI scale and perceived FPS during a long modded session. User art and game originals unchanged. Native QA code: TranslatorScenario.cs; common existing lifecycle owner gains optional Draw hook, no competing update owner. Reproduce: tools/run-local-qa.ps1 -Suite translator [-TranslatorSources] -Run; or -Suite translator-empty -Run.