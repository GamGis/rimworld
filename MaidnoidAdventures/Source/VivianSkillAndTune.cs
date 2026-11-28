using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 메카노이드 유효 스킬 레벨 지원.
    /// Gege의 Mechanoid Modifications 모드가 로드되어 있으면 그쪽 스탯
    /// (MechAdditionalSkillLevel)을 그대로 사용해 이중 패치를 피하고,
    /// 없으면 자체 스탯 + 자체 트랜스파일러로 같은 효과를 낸다.
    /// </summary>
    public static class MechSkillLevelUtility
    {
        public const string ForeignStatDefName = "MechAdditionalSkillLevel";
        public const string OwnStatDefName = "MaidnoidAdventures_MechSkillLevelOffset";

        private static StatDef activeStat;
        private static bool resolved;

        public static bool UsingForeignStat { get; private set; }

        public static StatDef ActiveStat
        {
            get
            {
                if (!resolved)
                {
                    resolved = true;
                    StatDef foreign = DefDatabase<StatDef>.GetNamedSilentFail(ForeignStatDefName);
                    if (foreign != null)
                    {
                        activeStat = foreign;
                        UsingForeignStat = true;
                    }
                    else
                    {
                        activeStat = DefDatabase<StatDef>.GetNamedSilentFail(OwnStatDefName);
                    }
                }

                return activeStat;
            }
        }

        // 자체 트랜스파일러가 원본의 RaceProps.mechFixedSkillLevel 읽기를 이 호출로 치환한다.
        public static int EffectiveLevel(Pawn pawn)
        {
            if (pawn?.RaceProps == null)
            {
                return 0;
            }

            int level = pawn.RaceProps.mechFixedSkillLevel;
            StatDef stat = ActiveStat;
            if (stat != null)
            {
                level += Mathf.RoundToInt(pawn.GetStatValue(stat));
            }

            return Mathf.Clamp(level, 0, 20);
        }
    }

    internal static class MechSkillPatches
    {
        private const string StandaloneGrowthPackageId = "GG.MechSkillGrowth";

        private static readonly MethodInfo RacePropsGetter =
            AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.RaceProps));

        private static readonly FieldInfo MechFixedSkillLevelField =
            AccessTools.Field(typeof(RaceProperties), nameof(RaceProperties.mechFixedSkillLevel));

        public static void TryInstall(Harmony harmony)
        {
            // 독립 성장 모드가 기술별 판정과 Mech Work Tab 표시를 소유한다.
            // MA는 자기 보상 스탯만 제공하고 같은 바닐라 호출부를 다시 패치하지 않는다.
            if (ModsConfig.IsActive(StandaloneGrowthPackageId))
            {
                Log.Message(
                    "[MaidnoidAdventures] Mechanoid Skill Growth is active; "
                    + "MA mech-skill callsite patches were yielded to it.");
                return;
            }

            bool foreignLevelPatched = false;

            // Gege 모드가 있으면 그쪽 패치가 이미 스탯을 반영한다. 같은 바닐라
            // 호출부를 다시 패치하지 않고, Gege의 단일 계산 진입점에 0~20 상한만
            // 적용한다.
            if (DefDatabase<StatDef>.GetNamedSilentFail(MechSkillLevelUtility.ForeignStatDefName) != null)
            {
                Type handlerType = AccessTools.TypeByName(
                    "MechanoidModificationsLW.SkillsHandler");
                MethodInfo levelMethod = handlerType == null
                    ? null
                    : AccessTools.Method(
                        handlerType,
                        "Level",
                        new[] { typeof(Pawn) });
                if (levelMethod == null)
                {
                    Log.Warning(
                        "[MaidnoidAdventures] MechAdditionalSkillLevel exists "
                        + "but its Level(Pawn) calculation entry point was not found. "
                        + "Using the local vanilla-callsite fallback.");
                }
                else
                {
                    harmony.Patch(
                        levelMethod,
                        postfix: new HarmonyMethod(
                            typeof(MechSkillPatches),
                            nameof(ClampForeignLevel)));
                    foreignLevelPatched = true;
                }
            }

            if (!foreignLevelPatched)
            {
                // 바닐라에서 폰 단위로 mechFixedSkillLevel을 읽는 게임플레이 지점 전부
                // (전체 어셈블리 디컴파일로 전수 확인).
                MethodBase[] targets =
                {
                    AccessTools.Method(
                        typeof(QualityUtility),
                        nameof(QualityUtility.GenerateQualityCreatedByPawn),
                        new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) }),
                    AccessTools.Method(typeof(Bill), nameof(Bill.PawnAllowedToStartAnew)),
                    AccessTools.Method(typeof(SkillRequirement), nameof(SkillRequirement.PawnSatisfies)),
                    AccessTools.Method(typeof(MechanitorUtility), nameof(MechanitorUtility.AnyPlayerMechCanDoWork)),
                    AccessTools.Method(typeof(Alert_NeedMiner), nameof(Alert_NeedMiner.GetReport)),
                    AccessTools.Method(
                        typeof(GenConstruct),
                        nameof(GenConstruct.CanConstruct),
                        new[] { typeof(Thing), typeof(Pawn), typeof(bool), typeof(bool), typeof(JobDef) }),
                    AccessTools.Method(typeof(WorkGiver_GrowerSow), nameof(WorkGiver_GrowerSow.JobOnCell)),
                    AccessTools.Method(
                        typeof(CaravanTendUtility),
                        "IsValidDoctorFor"),
                };

                HarmonyMethod transpiler = new HarmonyMethod(
                    typeof(MechSkillPatches), nameof(ReplaceMechSkillRead));
                foreach (MethodBase target in targets)
                {
                    if (target == null)
                    {
                        continue;
                    }

                    try
                    {
                        harmony.Patch(target, transpiler: transpiler);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(
                            $"[MaidnoidAdventures] Failed to patch mech skill read in {target?.DeclaringType?.Name}.{target?.Name}: {ex.Message}");
                    }
                }
            }

            TryInstallMechWorkTabCompatibility(harmony);
        }

        private static void TryInstallMechWorkTabCompatibility(Harmony harmony)
        {
            Type widgetType = AccessTools.TypeByName("SM_MechTab.WidgetMechWork");
            if (widgetType == null)
            {
                return;
            }

            // Mech Work Tab은 바닐라 계산을 호출하지 않고 고정 스킬값을 세 곳에서
            // 직접 읽는다. 숫자 툴팁뿐 아니라 칸 색과 저숙련 경고도 같은 개체별
            // 유효 레벨을 보도록 세 자리 모두 좁게 치환한다.
            MethodBase[] targets =
            {
                AccessTools.Method(
                    widgetType,
                    "TipForPawnWorker",
                    new[] { typeof(Pawn), typeof(WorkTypeDef), typeof(bool) }),
                AccessTools.Method(
                    widgetType,
                    "DrawMechWorkBoxBackground",
                    new[] { typeof(Rect), typeof(Pawn), typeof(WorkTypeDef) }),
                AccessTools.Method(
                    widgetType,
                    "DrawMechWorkBoxFor",
                    new[] { typeof(float), typeof(float), typeof(Pawn), typeof(WorkTypeDef), typeof(bool) })
            };

            HarmonyMethod transpiler = new HarmonyMethod(
                typeof(MechSkillPatches), nameof(ReplaceMechSkillRead));
            foreach (MethodBase target in targets)
            {
                if (target == null)
                {
                    Log.Warning(
                        "[MaidnoidAdventures] Mech Work Tab was found, but one of its skill display methods was missing. Remaining compatibility patches will still be attempted.");
                    continue;
                }

                try
                {
                    harmony.Patch(target, transpiler: transpiler);
                }
                catch (Exception ex)
                {
                    Log.Warning(
                        $"[MaidnoidAdventures] Failed to patch Mech Work Tab skill display in {target.Name}: {ex.Message}");
                }
            }
        }

        private static void ClampForeignLevel(ref int __result)
        {
            __result = Mathf.Clamp(__result, 0, 20);
        }

        public static IEnumerable<CodeInstruction> ReplaceMechSkillRead(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original)
        {
            var codes = new List<CodeInstruction>(instructions);
            var result = new List<CodeInstruction>(codes.Count);
            int replaced = 0;

            for (int i = 0; i < codes.Count; i++)
            {
                if (i + 1 < codes.Count
                    && codes[i].Calls(RacePropsGetter)
                    && codes[i + 1].LoadsField(MechFixedSkillLevelField))
                {
                    CodeInstruction call = CodeInstruction.Call(
                        typeof(MechSkillLevelUtility), nameof(MechSkillLevelUtility.EffectiveLevel));
                    call.labels.AddRange(codes[i].labels);
                    call.blocks.AddRange(codes[i].blocks);
                    result.Add(call);
                    i++;
                    replaced++;
                    continue;
                }

                result.Add(codes[i]);
            }

            if (replaced == 0)
            {
                Log.Warning(
                    $"[MaidnoidAdventures] Expected a mechFixedSkillLevel read in {original}, found none. Vanilla behavior left intact.");
            }

            return result;
        }
    }

    /// <summary>
    /// 비비안 연구 협력망 50권 보상: 동시 조율 슬롯 2 → 3 확장.
    /// 원본 CompSteelVivianTuningTracker는 슬롯 2개가 하드코딩되어 있으므로,
    /// 3번째 슬롯은 이 comp가 병행 저장하고 원본 로직을 리플렉션+패치로 보완한다.
    /// 원본 모드가 없으면 아무것도 설치되지 않는다.
    /// </summary>
    public class CompProperties_VivianThirdTuneSlot : CompProperties
    {
        public CompProperties_VivianThirdTuneSlot()
        {
            compClass = typeof(Comp_VivianThirdTuneSlot);
        }
    }

    public class Comp_VivianThirdTuneSlot : ThingComp
    {
        private const int TicksPerDay = 60000;
        public const string ViviantuneHediffDefName = "Hediff_Viviantune";

        private int tunedTargetThingId3 = -1;
        private int nextDailyTick = -1;
        private int cachedId3 = -1;
        private string cachedLabel3;

        public int TunedTargetThingId3
        {
            get => tunedTargetThingId3;
            set
            {
                tunedTargetThingId3 = value;
                cachedId3 = -1;
                cachedLabel3 = null;
            }
        }

        public bool RewardUnlocked =>
            (parent as Pawn)?.TryGetComp<Comp_VivianResearchProgress>()?.FullyCollaborating == true;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref tunedTargetThingId3, "maidnoidTunedTargetThingId3", -1);
            Scribe_Values.Look(ref nextDailyTick, "maidnoidThirdTuneNextDailyTick", -1);
        }

        public override void CompTickRare()
        {
            base.CompTickRare();
            int now = Find.TickManager.TicksGame;
            if (nextDailyTick < 0)
            {
                nextDailyTick = now + TicksPerDay;
                return;
            }

            if (now < nextDailyTick)
            {
                return;
            }

            nextDailyTick = now + TicksPerDay;
            if (tunedTargetThingId3 <= 0)
            {
                return;
            }

            Pawn target = FindPlayerPawnByThingId(tunedTargetThingId3);
            if (target?.health == null)
            {
                TunedTargetThingId3 = -1;
                return;
            }

            HediffDef tuneDef = DefDatabase<HediffDef>.GetNamedSilentFail(ViviantuneHediffDefName);
            if (tuneDef == null)
            {
                return;
            }

            Hediff hediff = target.health.hediffSet.GetFirstHediffOfDef(tuneDef);
            if (hediff == null)
            {
                hediff = HediffMaker.MakeHediff(tuneDef, target);
                hediff.Severity = 0.01f;
                target.health.AddHediff(hediff);
            }

            VivianThirdTuneSlotPatches.RefillTuneDuration(hediff);
        }

        public void RemoveViviantuneFromCurrentTarget(HediffDef tuneDef)
        {
            if (tunedTargetThingId3 <= 0)
            {
                return;
            }

            tuneDef = tuneDef ?? DefDatabase<HediffDef>.GetNamedSilentFail(ViviantuneHediffDefName);
            Pawn target = FindPlayerPawnByThingId(tunedTargetThingId3);
            Hediff hediff = tuneDef == null
                ? null
                : target?.health?.hediffSet?.GetFirstHediffOfDef(tuneDef);
            if (hediff != null)
            {
                target.health.RemoveHediff(hediff);
            }
        }

        public static Pawn FindPlayerPawnByThingId(int thingId)
        {
            if (thingId <= 0)
            {
                return null;
            }

            List<Map> maps = Find.Maps;
            if (maps != null)
            {
                for (int i = 0; i < maps.Count; i++)
                {
                    List<Pawn> pawns = maps[i]?.mapPawns?.AllPawns;
                    if (pawns == null)
                    {
                        continue;
                    }

                    for (int j = 0; j < pawns.Count; j++)
                    {
                        Pawn pawn = pawns[j];
                        if (pawn != null
                            && pawn.thingIDNumber == thingId
                            && pawn.Faction == Faction.OfPlayer)
                        {
                            return pawn;
                        }
                    }
                }
            }

            List<Pawn> worldPawns = Find.WorldPawns?.AllPawnsAlive;
            if (worldPawns != null)
            {
                for (int k = 0; k < worldPawns.Count; k++)
                {
                    Pawn pawn = worldPawns[k];
                    if (pawn != null
                        && pawn.thingIDNumber == thingId
                        && pawn.Faction == Faction.OfPlayer)
                    {
                        return pawn;
                    }
                }
            }

            return null;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (Find.Selector == null
                || Find.Selector.NumSelected != 1
                || (!RewardUnlocked && tunedTargetThingId3 <= 0))
            {
                yield break;
            }

            // 원본 조율 기즈모(1, 2번 슬롯)와 같은 번역 키를 슬롯 번호 3으로 재사용한다.
            Pawn target = FindPlayerPawnByThingId(tunedTargetThingId3);
            Command_Action command = new Command_Action();
            if (target != null)
            {
                command.defaultLabel = "Viviantune_TargetGizmo_Label".Translate(3, target.LabelShort);
                command.defaultDesc = "Viviantune_TargetGizmo_Desc".Translate(3);
                command.icon = PortraitsCache.Get(
                    target, new Vector2(128f, 128f), Rot4.South, default, 1f, true, true, true, true, null, null, false, null);
                command.action = delegate
                {
                    if (target.Spawned)
                    {
                        CameraJumper.TryJumpAndSelect(target);
                    }
                    else
                    {
                        Find.Selector.ClearSelection();
                        Find.Selector.Select(target);
                        Messages.Message(
                            "Viviantune_TargetGizmo_NotSpawnedMessage".Translate(target.LabelShort),
                            MessageTypeDefOf.NeutralEvent,
                            false);
                    }
                };
            }
            else
            {
                command.defaultLabel = "Viviantune_TargetGizmo_NoneLabel".Translate(3);
                command.defaultDesc = "Viviantune_TargetGizmo_NoneDesc".Translate(3);
                command.Disabled = true;
            }

            yield return command;
        }

        // 인스펙트 표시는 원본 추적기의 "Tuned: ..." 줄에 이어 붙인다
        // (VivianThirdTuneSlotPatches.InspectStringPostfix). 이 comp는 줄을 만들지 않는다.
        public string CurrentTargetLabel
        {
            get
            {
                if (tunedTargetThingId3 <= 0)
                {
                    return null;
                }

                if (cachedId3 != tunedTargetThingId3)
                {
                    cachedId3 = tunedTargetThingId3;
                    cachedLabel3 = FindPlayerPawnByThingId(tunedTargetThingId3)?.LabelShort;
                }

                return cachedLabel3;
            }
        }
    }

    internal static class VivianThirdTuneSlotPatches
    {
        private const string TrackerTypeName = "proj.vivian.CompSteelVivianTuningTracker";
        private const string JobDriverTypeName = "proj.vivian.JobDriver_CastViviantuneTouch";
        private const string DurationCompTypeName = "proj.vivian.HediffComp_ViviantuneDuration";

        private static FieldInfo tunedTargetThingId1Field;
        private static FieldInfo tunedTargetThingId2Field;
        private static Type durationCompType;
        private static MethodInfo refillMethod;

        public static void TryInstall(Harmony harmony)
        {
            Type trackerType = AccessTools.TypeByName(TrackerTypeName);
            Type jobDriverType = AccessTools.TypeByName(JobDriverTypeName);
            if (trackerType == null || jobDriverType == null)
            {
                return;
            }

            tunedTargetThingId1Field = AccessTools.Field(trackerType, "tunedTargetThingId1");
            tunedTargetThingId2Field = AccessTools.Field(trackerType, "tunedTargetThingId2");
            durationCompType = AccessTools.TypeByName(DurationCompTypeName);
            refillMethod = durationCompType == null
                ? null
                : AccessTools.Method(durationCompType, "RefillToFull");

            MethodInfo onSuccessfulTune = AccessTools.Method(trackerType, "OnSuccessfulTune");
            MethodInfo isRemembered = AccessTools.Method(trackerType, "IsRemembered");
            MethodInfo removeFromTracker = AccessTools.Method(jobDriverType, "RemoveTargetFromCasterTracker");
            MethodInfo inspectString = AccessTools.Method(trackerType, "CompInspectStringExtra");
            if (onSuccessfulTune == null
                || isRemembered == null
                || removeFromTracker == null
                || tunedTargetThingId1Field == null
                || tunedTargetThingId2Field == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SteelVivian tuning tracker layout changed; third tune slot disabled.");
                return;
            }

            harmony.Patch(
                onSuccessfulTune,
                prefix: new HarmonyMethod(
                    typeof(VivianThirdTuneSlotPatches), nameof(OnSuccessfulTunePrefix)));
            harmony.Patch(
                isRemembered,
                postfix: new HarmonyMethod(
                    typeof(VivianThirdTuneSlotPatches), nameof(IsRememberedPostfix)));
            harmony.Patch(
                removeFromTracker,
                postfix: new HarmonyMethod(
                    typeof(VivianThirdTuneSlotPatches), nameof(RemoveTargetFromCasterTrackerPostfix)));
            if (inspectString != null)
            {
                harmony.Patch(
                    inspectString,
                    postfix: new HarmonyMethod(
                        typeof(VivianThirdTuneSlotPatches), nameof(InspectStringPostfix)));
            }

            InjectComp();
        }

        private static void InjectComp()
        {
            ThingDef vivianDef = DefDatabase<ThingDef>.GetNamedSilentFail("Mech_Steelvivian");
            if (vivianDef == null)
            {
                return;
            }

            if (vivianDef.comps == null)
            {
                vivianDef.comps = new List<CompProperties>();
            }

            int trackerIndex = -1;
            for (int i = 0; i < vivianDef.comps.Count; i++)
            {
                CompProperties props = vivianDef.comps[i];
                if (props is CompProperties_VivianThirdTuneSlot)
                {
                    return;
                }

                if (props?.compClass?.FullName == TrackerTypeName)
                {
                    trackerIndex = i;
                }
            }

            // 원본 조율 추적기 comp 바로 뒤에 끼워 넣어 기즈모가
            // "튜닝 대상 2"와 다음 comp(플레어 카운터 등) 사이에 표시되게 한다.
            if (trackerIndex >= 0)
            {
                vivianDef.comps.Insert(trackerIndex + 1, new CompProperties_VivianThirdTuneSlot());
            }
            else
            {
                vivianDef.comps.Add(new CompProperties_VivianThirdTuneSlot());
            }
        }

        public static void RefillTuneDuration(Hediff hediff)
        {
            if (refillMethod == null || !(hediff is HediffWithComps withComps) || withComps.comps == null)
            {
                return;
            }

            for (int i = 0; i < withComps.comps.Count; i++)
            {
                HediffComp comp = withComps.comps[i];
                if (comp != null && comp.GetType() == durationCompType)
                {
                    refillMethod.Invoke(comp, null);
                    return;
                }
            }
        }

        // 원본 슬롯 2개가 모두 찼고 협력망이 완성(50권)된 비비안이면
        // 새 조율 대상을 3번 슬롯이 대신 맡고 원본의 교체 로직을 건너뛴다.
        public static bool OnSuccessfulTunePrefix(
            ThingComp __instance,
            Pawn newTarget,
            HediffDef viviantuneDef)
        {
            Comp_VivianThirdTuneSlot thirdSlot =
                (__instance?.parent as Pawn)?.TryGetComp<Comp_VivianThirdTuneSlot>();
            if (thirdSlot == null || newTarget == null)
            {
                return true;
            }

            int thingId = newTarget.thingIDNumber;
            if (thingId <= 0)
            {
                return true;
            }

            if (thirdSlot.TunedTargetThingId3 == thingId)
            {
                return false;
            }

            int id1 = (int)tunedTargetThingId1Field.GetValue(__instance);
            int id2 = (int)tunedTargetThingId2Field.GetValue(__instance);
            if (id1 <= 0 || id2 <= 0 || !thirdSlot.RewardUnlocked)
            {
                return true;
            }

            // 세 슬롯이 모두 찬 상태의 새 조율은 3번 슬롯을 교체한다 (1, 2번은 유지).
            thirdSlot.RemoveViviantuneFromCurrentTarget(viviantuneDef);
            thirdSlot.TunedTargetThingId3 = thingId;
            return false;
        }

        // 원본의 기억 검사에 3번 슬롯을 포함시켜 재조율 확인/해제 흐름이 작동하게 한다.
        public static void IsRememberedPostfix(ThingComp __instance, int thingId, ref bool __result)
        {
            if (__result || thingId <= 0)
            {
                return;
            }

            Comp_VivianThirdTuneSlot thirdSlot =
                (__instance?.parent as Pawn)?.TryGetComp<Comp_VivianThirdTuneSlot>();
            if (thirdSlot != null && thirdSlot.TunedTargetThingId3 == thingId)
            {
                __result = true;
            }
        }

        // 3번 슬롯 대상을 원본의 "Tuned: ..." 인스펙트 줄에 이어 붙인다.
        public static void InspectStringPostfix(ThingComp __instance, ref string __result)
        {
            Comp_VivianThirdTuneSlot thirdSlot =
                (__instance?.parent as Pawn)?.TryGetComp<Comp_VivianThirdTuneSlot>();
            string label3 = thirdSlot?.CurrentTargetLabel;
            if (label3.NullOrEmpty())
            {
                return;
            }

            __result = __result.NullOrEmpty()
                ? "Tuned: " + label3
                : __result + ", " + label3;
        }

        // 조율 해제가 3번 슬롯 대상이었다면 이쪽 기록도 지운다.
        public static void RemoveTargetFromCasterTrackerPostfix(Verse.AI.JobDriver __instance, Pawn target)
        {
            if (target == null)
            {
                return;
            }

            Comp_VivianThirdTuneSlot thirdSlot = __instance?.pawn?.TryGetComp<Comp_VivianThirdTuneSlot>();
            if (thirdSlot != null && thirdSlot.TunedTargetThingId3 == target.thingIDNumber)
            {
                thirdSlot.TunedTargetThingId3 = -1;
            }
        }
    }
}
