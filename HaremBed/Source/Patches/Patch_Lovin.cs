using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    /// <summary>
    /// 하렘침대는 같은 물리 슬롯을 여러 폰이 공유하도록 GetCurOccupantAt을 비운다.
    /// 바닐라 CurrentBed도 그 조회를 사용하므로, 실제 소유자가 침대 위에 누워 있으면
    /// 현재 침대 결과만 복구한다. 전역 탐색 없이 폰이 서 있는 한 칸만 확인한다.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_CurrentBed_HaremPile
    {
        public static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(RestUtility), nameof(RestUtility.CurrentBed),
                new[] { typeof(Pawn), typeof(int?).MakeByRefType() });
        }

        public static void Postfix(Pawn p, ref int? sleepingSlot, ref Building_Bed __result)
        {
            if (__result != null) return;

            Building_Bed bed = HaremBedUtil.GetCurrentHaremBed(p);
            if (bed == null) return;

            sleepingSlot = HaremBedUtil.NormalizePhysicalSlot(bed, p.thingIDNumber);
            __result = bed;
        }
    }

    /// <summary>
    /// 핵심 패치: LovePartnerRelationUtility.GetPartnerInMyBed
    /// 
    /// 바닐라 lovin' 흐름:
    /// 1. ThinkNode_ChancePerHour_Lovin.MtbHours → GetPartnerInMyBed()
    ///    → null이면 -1 반환 → 아예 안 돌아감
    /// 2. JobGiver_DoLovin.TryGiveJob → GetPartnerInMyBed()
    ///    → null이면 null 반환
    /// 3. JobDriver_Lovin → 파트너가 같은 침대로 와서 lovin'
    /// 
    /// 우리가 하는 것:
    /// GetPartnerInMyBed가 null 반환 시 → 같은 하렘침대 그룹에서 파트너 찾아 반환.
    /// → 바닐라 흐름 전체가 자연스럽게 작동.
    /// → 파트너가 initiator 침대로 걸어와서 바닐라 lovin'.
    /// → 다른 모드(VE Highmates, RotR 등) 완전 호환.
    /// </summary>
    [HarmonyPatch(typeof(LovePartnerRelationUtility), nameof(LovePartnerRelationUtility.GetPartnerInMyBed))]
    public static class Patch_GetPartnerInMyBed
    {
        public static void Postfix(Pawn pawn, ref Pawn __result)
        {
            // 바닐라가 같은 침대에서 파트너를 찾았으면 그대로
            if (__result != null) return;
            if (pawn == null) return;

            var bed = pawn.CurrentBed();
            if (bed == null) return;

            var group = HaremBedUtil.GetGroup(bed);
            if (group == null) return;

            // 하렘 그룹에 누운 연인 중 유효한 첫 번째 반환.
            // 현재 구조에서는 침대 하나가 그룹 하나이므로 같은 침대도 반드시 검사한다.
            for (int i = 0; i < group.beds.Count; i++)
            {
                var otherBed = group.beds[i];

                foreach (var occupant in otherBed.CurOccupants)
                {
                    if (occupant == null || occupant == pawn) continue;
                    if (!LovePartnerRelationUtility.LovePartnerRelationExists(pawn, occupant))
                        continue;

                    // 바닐라 DoLovin과 동일한 조건 체크
                    if (occupant.Dead || occupant.Downed) continue;
                    if (!occupant.health.capacities.CanBeAwake) continue;

                    __result = occupant;
                    return;
                }
            }
        }
    }

    /// <summary>
    /// 바닐라 JobDriver_Lovin이 상대에게 두 번째 Lovin 잡을 시작한 직후가 한 세션의
    /// 유일한 시작 경계다. 처음 JobGiver가 낸 잡에서는 상대가 아직 Lovin 중이 아니므로
    /// 이 조건을 통과하지 않는다. 여기서 같은 침대의 추가 연인만 참가 잡으로 전환한다.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
    public static class Patch_StartJob_GroupLovin
    {
        public static void Postfix(
            Pawn_JobTracker __instance,
            Job newJob,
            Pawn ___pawn)
        {
            if (newJob?.def != JobDefOf.Lovin
                || ___pawn?.CurJob != newJob)
            {
                return;
            }

            Pawn leader = newJob.targetA.Pawn;
            Building_Bed bed = newJob.targetB.Thing as Building_Bed;
            if (leader == null
                || bed == null
                || !Comp_HaremBed.IsHaremBed(bed)
                || leader.CurJob?.def != JobDefOf.Lovin
                || leader.CurJob.targetA.Pawn != ___pawn
                || leader.CurJob.targetB.Thing != bed)
            {
                return;
            }

            List<Pawn> occupants = bed.CurOccupants.ToList();
            for (int index = 0; index < occupants.Count; index++)
            {
                Pawn candidate = occupants[index];
                if (!CanJoin(candidate, leader, ___pawn, bed))
                {
                    continue;
                }

                Job participantJob = JobMaker.MakeJob(
                    HaremBedDefOf.HaremBed_GroupLovinParticipant,
                    leader,
                    bed,
                    ___pawn);
                candidate.jobs.StartJob(
                    participantJob,
                    JobCondition.InterruptForced,
                    resumeCurJobAfterwards: false,
                    cancelBusyStances: true,
                    continueSleeping: true);

                if (candidate.jobs.curDriver
                    is JobDriver_GroupLovinParticipant driver)
                {
                    driver.InitializeSession(
                        leader.CurJob.loadID,
                        newJob.loadID);
                }
            }
        }

        private static bool CanJoin(
            Pawn candidate,
            Pawn leader,
            Pawn partner,
            Building_Bed bed)
        {
            if (candidate == null
                || candidate == leader
                || candidate == partner
                || candidate.Dead
                || candidate.Downed
                || !candidate.Spawned
                || candidate.Map != bed.Map
                || candidate.InMentalState
                || candidate.Drafted
                || !candidate.GetPosture().InBed()
                || candidate.CurrentBed() != bed
                || !candidate.health.capacities.CanBeAwake
                || Find.TickManager.TicksGame
                    < candidate.mindState.canLovinTick
                || candidate.CurJob?.def == JobDefOf.Lovin
                || candidate.CurJob?.def
                    == HaremBedDefOf.HaremBed_GroupLovinParticipant)
            {
                return false;
            }

            return LovePartnerRelationUtility.LovePartnerRelationExists(
                    candidate,
                    leader)
                || LovePartnerRelationUtility.LovePartnerRelationExists(
                    candidate,
                    partner);
        }
    }

    /// <summary>
    /// 추가 참가자의 바닐라 보상과 선택 모드 부가 효과를 한곳에서 처리한다.
    /// 원래 두 사람은 JobDriver_Lovin이 그대로 처리하므로 이 경로를 타지 않는다.
    /// </summary>
    public static class GroupLovinUtil
    {
        private static bool _rotrChecked;
        private static bool _rotrAvailable;
        private static MethodInfo _gainRomanceNeed;
        private static FieldInfo _romanceGainFromLovin;

        private static readonly SimpleCurve LovinIntervalHoursFromAgeCurve =
            new SimpleCurve
            {
                new CurvePoint(16f, 1.5f),
                new CurvePoint(22f, 1.5f),
                new CurvePoint(30f, 4f),
                new CurvePoint(50f, 12f),
                new CurvePoint(75f, 36f)
            };

        public static void AwardParticipant(Pawn participant, Pawn partner)
        {
            if (participant == null || partner == null)
            {
                return;
            }

            Thought_Memory memory = (Thought_Memory)ThoughtMaker.MakeThought(
                ThoughtDefOf.GotSomeLovin);
            if (HasLoveEnhancer(participant) || HasLoveEnhancer(partner))
            {
                memory.moodPowerFactor = 1.5f;
            }

            participant.needs?.mood?.thoughts?.memories
                ?.TryGainMemory(memory, partner);
            Find.HistoryEventsManager.RecordEvent(
                new HistoryEvent(
                    HistoryEventDefOf.GotLovin,
                    participant.Named(HistoryEventArgsNames.Doer)));
            HistoryEventDef relationEvent = participant.relations?
                .DirectRelationExists(PawnRelationDefOf.Spouse, partner) == true
                ? HistoryEventDefOf.GotLovin_Spouse
                : HistoryEventDefOf.GotLovin_NonSpouse;
            Find.HistoryEventsManager.RecordEvent(
                new HistoryEvent(
                    relationEvent,
                    participant.Named(HistoryEventArgsNames.Doer)));
            participant.mindState.canLovinTick =
                Find.TickManager.TicksGame
                + GenerateRandomMinTicksToNextLovin(participant);

            if (participant.Spawned && participant.Map != null)
            {
                FleckMaker.ThrowMetaIcon(
                    participant.Position,
                    participant.Map,
                    FleckDefOf.Heart);
            }

            TryGainRomanceNeed(participant, partner);
        }

        private static bool HasLoveEnhancer(Pawn pawn)
        {
            return pawn?.health?.hediffSet?.hediffs?.Any(
                hediff => hediff.def == HediffDefOf.LoveEnhancer) == true;
        }

        // 바닐라 1.6 JobDriver_Lovin의 재사용 대기 계산을 그대로 따른다.
        // 다만 임신과 심령 유대는 원래 두 사람의 바닐라 잡만 처리한다.
        private static int GenerateRandomMinTicksToNextLovin(Pawn pawn)
        {
            if (DebugSettings.alwaysDoLovin)
            {
                return 100;
            }

            float hours = LovinIntervalHoursFromAgeCurve.Evaluate(
                pawn.ageTracker.AgeBiologicalYearsFloat);
            if (ModsConfig.BiotechActive && pawn.genes != null)
            {
                foreach (Gene gene in pawn.genes.GenesListForReading)
                {
                    hours *= gene.def.lovinMTBFactor;
                }
            }

            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                HediffComp_GiveLovinMTBFactor factor =
                    hediff.TryGetComp<HediffComp_GiveLovinMTBFactor>();
                if (factor != null)
                {
                    hours *= factor.Props.lovinMTBFactor;
                }
            }

            hours = Rand.Gaussian(hours, 0.3f);
            if (hours < 0.5f)
            {
                hours = 0.5f;
            }

            return (int)(hours * 2500f);
        }

        private static void TryGainRomanceNeed(Pawn pawn, Pawn partner)
        {
            if (!_rotrChecked)
            {
                _rotrChecked = true;
                try
                {
                    var rotrAsm = FindAssembly("RomanceOnTheRim");
                    if (rotrAsm == null) { _rotrAvailable = false; return; }

                    var utilType = rotrAsm.GetType("RomanceOnTheRim.RomanceUtility");
                    if (utilType != null)
                    {
                        _gainRomanceNeed = utilType.GetMethod("GainRomanceNeed",
                            BindingFlags.Public | BindingFlags.Static,
                            null, new Type[] { typeof(Pawn), typeof(Pawn) }, null);
                        if (_gainRomanceNeed == null)
                            _gainRomanceNeed = utilType.GetMethod("GainRomanceNeed",
                                BindingFlags.Public | BindingFlags.Static);
                    }

                    if (_gainRomanceNeed == null)
                    {
                        var settingsType = rotrAsm.GetType("RomanceOnTheRim.RomanceOnTheRimModSettings");
                        if (settingsType != null)
                            _romanceGainFromLovin = settingsType.GetField("RomanceGainFromLovin",
                                BindingFlags.Public | BindingFlags.Static);
                    }

                    _rotrAvailable = (_gainRomanceNeed != null || _romanceGainFromLovin != null);
                    if (_rotrAvailable)
                        Log.Message("[HaremBed] RomanceOnTheRim detected — group lovin' will fill romance need.");
                }
                catch (Exception e)
                {
                    Log.Warning("[HaremBed] RomanceOnTheRim integration failed: " + e.Message);
                    _rotrAvailable = false;
                }
            }

            if (!_rotrAvailable) return;

            try
            {
                if (_gainRomanceNeed != null)
                {
                    var pc = _gainRomanceNeed.GetParameters().Length;
                    if (pc == 2) _gainRomanceNeed.Invoke(null, new object[] { pawn, partner });
                    else if (pc == 1) _gainRomanceNeed.Invoke(null, new object[] { pawn });
                    return;
                }
                if (_romanceGainFromLovin != null)
                {
                    float gain = (float)_romanceGainFromLovin.GetValue(null);
                    var needDef = DefDatabase<NeedDef>.GetNamedSilentFail("RomanceOnTheRim_Need_Romance");
                    if (needDef != null)
                    {
                        var need = pawn.needs?.TryGetNeed(needDef);
                        if (need != null) need.CurLevel += gain;
                    }
                }
            }
            catch { }
        }

        private static Assembly FindAssembly(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetName().Name == name) return asm;
            return null;
        }
    }
}
