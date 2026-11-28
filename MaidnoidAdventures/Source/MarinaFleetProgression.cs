using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    public class MarinaFleetProgressionDef : Def
    {
        public int requiredGravshipLaunches = 3;
        public int maxJointBridgeLaunches = 25;
        public int requiredHostileHumanlikeKills = 30;
        public int privateerPodCooldownTicks = 180000;
        public int stormTuneBonusTicks = 40;
        public int competitionCheckIntervalTicks = 600;
        public List<string> gravshipQuestDefNames = new List<string>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (requiredGravshipLaunches <= 0)
            {
                yield return "requiredGravshipLaunches must be greater than zero.";
            }

            if (requiredHostileHumanlikeKills <= 0)
            {
                yield return "requiredHostileHumanlikeKills must be greater than zero.";
            }

            if (maxJointBridgeLaunches <= 0)
            {
                yield return "maxJointBridgeLaunches must be greater than zero.";
            }

            if (privateerPodCooldownTicks <= 0)
            {
                yield return "privateerPodCooldownTicks must be greater than zero.";
            }

            if (stormTuneBonusTicks < 0)
            {
                yield return "stormTuneBonusTicks cannot be negative.";
            }

            if (competitionCheckIntervalTicks <= 0)
            {
                yield return "competitionCheckIntervalTicks must be greater than zero.";
            }
        }
    }

    /// <summary>
    /// 라벨의 첫 두 글자를 자매 색으로 런타임 채색하는 공용 베이스.
    /// def.label의 색 태그는 표시 단계에서 소실되는 것이 확인되어,
    /// 바닐라 Colorize API로 라벨을 조립하는 방식을 쓴다.
    /// </summary>
    public abstract class Hediff_SisterTwoToneLabel : Hediff
    {
        protected static readonly Color MarinaBlue = new Color(0.45f, 0.75f, 1f);
        protected static readonly Color PhantomsailRed = new Color(1f, 0.45f, 0.5f);

        protected abstract Color FirstColor { get; }
        protected abstract Color SecondColor { get; }

        public override string LabelBase
        {
            get
            {
                string label = base.LabelBase;
                if (label == null || label.Length < 2)
                {
                    return label;
                }

                return label.Substring(0, 1).Colorize(FirstColor)
                    + label.Substring(1, 1).Colorize(SecondColor)
                    + label.Substring(2);
            }
        }
    }

    /// <summary>스톰마리나의 자매 경쟁 강박: '자' 파랑, '매' 빨강.</summary>
    public class Hediff_SisterCompetition : Hediff_SisterTwoToneLabel
    {
        protected override Color FirstColor => MarinaBlue;
        protected override Color SecondColor => PhantomsailRed;
    }

    /// <summary>팬텀세일의 자매 간의 협동: '자' 빨강, '매' 파랑 (깔맞춤 반전).</summary>
    public class Hediff_SisterComposure : Hediff_SisterTwoToneLabel
    {
        protected override Color FirstColor => PhantomsailRed;
        protected override Color SecondColor => MarinaBlue;
    }

    /// <summary>
    /// 공동 운항 횟수는 severity에 저장하고, 실제 조종 보너스는 Def의
    /// statOffsetsBySeverity 곡선으로 계산한다. 단계마다 같은 XML을 반복하지 않는다.
    /// </summary>
    public class Hediff_JointBridgeExperience : Hediff
    {
        public override string LabelInBrackets =>
            "MaidnoidAdventures_JointBridgeExperience_Count".Translate(
                Mathf.RoundToInt(Severity));
    }

    internal static class MarinaFleetProgressUtility
    {
        public const string StormDefName = "Mech_Marina";
        public const string PhantomsailDefName = "Mech_Phantomsail";
        public const string SeirenDefName = "Mech_Seiren";
        public const string StormTuneJobDefName = "Stormmarina_ReduceGravCooldownAtEngine";
        public const string TransportPodAbilityDefName = "CallMarinaPod";

        private const string ProgressionDefName = "MaidnoidAdventures_MarinaFleetProgression";
        private const string StormRewardHediffDefName = "MaidnoidAdventures_StormRouteCertification";
        private const string PhantomsailRewardHediffDefName = "MaidnoidAdventures_PhantomsailPrivateerCommission";
        private const string CompetitionHediffDefName = "MaidnoidAdventures_StormSisterCompetition";
        private const string SisterCareHediffDefName = "MaidnoidAdventures_StormSisterCare";
        private const string ComposureHediffDefName = "MaidnoidAdventures_PhantomsailSisterComposure";
        private const string PhantomsailAuxiliaryConnectionHediffDefName =
            "MaidnoidAdventures_PhantomsailAuxiliaryConnection";
        private const string StormBridgeSynchronizationHediffDefName =
            "MaidnoidAdventures_StormBridgeSynchronization";
        private const string SeirenBridgeSynchronizationHediffDefName =
            "MaidnoidAdventures_SeirenBridgeSynchronization";
        private const string JointBridgeExperienceHediffDefName =
            "MaidnoidAdventures_JointBridgeExperience";
        private const string DecisiveSisterCoreHediffDefName =
            "MaidnoidAdventures_DecisiveSisterCore";
        private const string PrimaryConnectionHediffDefName = "ST05connect";

        private static MarinaFleetProgressionDef progressionDef;
        private static HediffDef stormRewardHediff;
        private static HediffDef phantomsailRewardHediff;
        private static HediffDef competitionHediff;
        private static HediffDef sisterCareHediff;
        private static HediffDef composureHediff;
        private static HediffDef phantomsailAuxiliaryConnectionHediff;
        private static HediffDef stormBridgeSynchronizationHediff;
        private static HediffDef seirenBridgeSynchronizationHediff;
        private static HediffDef jointBridgeExperienceHediff;
        private static HediffDef decisiveSisterCoreHediff;
        private static HediffDef primaryConnectionHediff;
        public static MarinaFleetProgressionDef ProgressionDef => progressionDef
            ?? (progressionDef = DefDatabase<MarinaFleetProgressionDef>.GetNamedSilentFail(ProgressionDefName));

        public static HediffDef StormRewardHediff => stormRewardHediff
            ?? (stormRewardHediff = DefDatabase<HediffDef>.GetNamedSilentFail(StormRewardHediffDefName));

        public static HediffDef PhantomsailRewardHediff => phantomsailRewardHediff
            ?? (phantomsailRewardHediff = DefDatabase<HediffDef>.GetNamedSilentFail(PhantomsailRewardHediffDefName));

        public static HediffDef CompetitionHediff => competitionHediff
            ?? (competitionHediff = DefDatabase<HediffDef>.GetNamedSilentFail(CompetitionHediffDefName));

        public static HediffDef ComposureHediff => composureHediff
            ?? (composureHediff = DefDatabase<HediffDef>.GetNamedSilentFail(ComposureHediffDefName));

        public static HediffDef SisterCareHediff => sisterCareHediff
            ?? (sisterCareHediff = DefDatabase<HediffDef>.GetNamedSilentFail(SisterCareHediffDefName));

        public static HediffDef PhantomsailAuxiliaryConnectionHediff =>
            phantomsailAuxiliaryConnectionHediff
            ?? (phantomsailAuxiliaryConnectionHediff = DefDatabase<HediffDef>.GetNamedSilentFail(
                PhantomsailAuxiliaryConnectionHediffDefName));

        public static HediffDef StormBridgeSynchronizationHediff =>
            stormBridgeSynchronizationHediff
            ?? (stormBridgeSynchronizationHediff = DefDatabase<HediffDef>.GetNamedSilentFail(
                StormBridgeSynchronizationHediffDefName));

        public static HediffDef SeirenBridgeSynchronizationHediff =>
            seirenBridgeSynchronizationHediff
            ?? (seirenBridgeSynchronizationHediff = DefDatabase<HediffDef>.GetNamedSilentFail(
                SeirenBridgeSynchronizationHediffDefName));

        public static HediffDef JointBridgeExperienceHediff =>
            jointBridgeExperienceHediff
            ?? (jointBridgeExperienceHediff = DefDatabase<HediffDef>.GetNamedSilentFail(
                JointBridgeExperienceHediffDefName));

        public static HediffDef DecisiveSisterCoreHediff =>
            decisiveSisterCoreHediff
            ?? (decisiveSisterCoreHediff = DefDatabase<HediffDef>
                .GetNamedSilentFail(DecisiveSisterCoreHediffDefName));

        private static HediffDef PrimaryConnectionHediff => primaryConnectionHediff
            ?? (primaryConnectionHediff = DefDatabase<HediffDef>.GetNamedSilentFail(
                PrimaryConnectionHediffDefName));

        public static MarinaFleetProgressWorldComponent Progress =>
            Find.World?.GetComponent<MarinaFleetProgressWorldComponent>();

        public static void ScheduleFleetConnectionReconcile(int delayTicks = 1)
        {
            Progress?.ScheduleFleetConnectionReconcile(delayTicks);
        }

        public static bool ModuleAvailable => ProgressionDef != null
            && DefDatabase<ThingDef>.GetNamedSilentFail(StormDefName) != null
            && DefDatabase<ThingDef>.GetNamedSilentFail(PhantomsailDefName) != null;

        public static bool IsPlayerFleetPawn(Pawn pawn, string defName)
        {
            return pawn != null
                && !pawn.Dead
                && pawn.Faction == Faction.OfPlayer
                && MaidnoidFormSwitchUtility.MatchesFamily(pawn, defName);
        }

        public static Pawn FindRepresentative(string defName)
        {
            Pawn representative = null;
            IEnumerable<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (!IsPlayerFleetPawn(pawn, defName))
                {
                    continue;
                }

                if (representative == null || pawn.thingIDNumber < representative.thingIDNumber)
                {
                    representative = pawn;
                }
            }

            return representative;
        }

        public static bool HasPlayerFleetPawn(string defName)
        {
            return FindRepresentative(defName) != null;
        }

        public static bool IsRepresentative(Pawn pawn, string defName)
        {
            return pawn != null && FindRepresentative(defName) == pawn;
        }

        public static bool HasHediff(Pawn pawn, HediffDef hediffDef)
        {
            return pawn?.health?.hediffSet != null
                && hediffDef != null
                && pawn.health.hediffSet.HasHediff(hediffDef);
        }

        public static void EnsureHediff(
            Pawn pawn,
            HediffDef hediffDef,
            bool shouldHave,
            float? minimumSeverity = null)
        {
            if (pawn?.health?.hediffSet == null || hediffDef == null)
            {
                return;
            }

            Hediff current = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);

            // 저장 파일에 구식 클래스로 남은 인스턴스는 제거하고 다시 만든다
            // (예: hediffClass가 나중에 커스텀 라벨 클래스로 바뀐 경우).
            if (current != null && hediffDef.hediffClass != null
                && current.GetType() != hediffDef.hediffClass)
            {
                pawn.health.RemoveHediff(current);
                current = null;
            }

            if (shouldHave)
            {
                if (current == null)
                {
                    current = HediffMaker.MakeHediff(hediffDef, pawn);
                    if (minimumSeverity.HasValue)
                    {
                        current.Severity = minimumSeverity.Value;
                    }
                    pawn.health.AddHediff(current);
                }
                else if (minimumSeverity.HasValue && current.Severity < minimumSeverity.Value)
                {
                    current.Severity = minimumSeverity.Value;
                }
                return;
            }

            if (current != null)
            {
                pawn.health.RemoveHediff(current);
            }
        }

        public static void ReconcileRepresentativeHediff(
            string pawnDefName,
            HediffDef hediffDef,
            bool unlocked,
            float? minimumSeverity = null)
        {
            Pawn representative = unlocked ? FindRepresentative(pawnDefName) : null;
            IEnumerable<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (IsPlayerFleetPawn(pawn, pawnDefName))
                {
                    EnsureHediff(pawn, hediffDef, pawn == representative, minimumSeverity);
                }
            }
        }

        // MA-002 결정(2026-07-20): 보상은 대표 1기가 아니라 함대 전체 효과.
        // 연결(주 링크/보조 채널)은 대역폭 설정상 대표 기반을 유지한다.
        public static void ReconcileFleetWideHediff(
            string pawnDefName,
            HediffDef hediffDef,
            bool unlocked,
            float? minimumSeverity = null)
        {
            IEnumerable<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (IsPlayerFleetPawn(pawn, pawnDefName))
                {
                    EnsureHediff(pawn, hediffDef, unlocked, minimumSeverity);
                }
            }
        }

        public static bool HasActivePhantomsailOnMap(Map map)
        {
            return HasActiveFleetPawnOnMap(map, PhantomsailDefName);
        }

        public static bool HasActiveStormmarinaOnMap(Map map)
        {
            return HasActiveFleetPawnOnMap(map, StormDefName);
        }

        private static bool HasActiveFleetPawnOnMap(Map map, string baseDefName)
        {
            if (map?.mapPawns == null)
            {
                return false;
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (IsPlayerFleetPawn(pawn, baseDefName) && !pawn.Downed)
                {
                    return true;
                }
            }

            return false;
        }

        public static void UpdateCompetitionHediff(Pawn storm)
        {
            if (!MaidnoidFormSwitchUtility.MatchesFamily(storm, StormDefName))
            {
                return;
            }

            bool active = storm.Spawned
                && storm.Faction == Faction.OfPlayer
                && !storm.Dead
                && !storm.Downed
                && HasActivePhantomsailOnMap(storm.Map);
            EnsureHediff(storm, CompetitionHediff, active);
        }

        public static void UpdateComposureHediff(Pawn phantomsail)
        {
            if (!MaidnoidFormSwitchUtility.MatchesFamily(
                    phantomsail, PhantomsailDefName))
            {
                return;
            }

            bool active = phantomsail.Spawned
                && phantomsail.Faction == Faction.OfPlayer
                && !phantomsail.Dead
                && !phantomsail.Downed
                && HasActiveStormmarinaOnMap(phantomsail.Map);
            EnsureHediff(phantomsail, ComposureHediff, active);
        }

        // 메이드노이드 본체 모드의 커스텀 수리 드라이버. 바닐라 JobDriver_RepairMech를
        // 상속하지 않지만 타겟 A와 MechRepairSpeed 스탯 공식은 동일하다(디컴파일 확인).
        private const string MaidRepairDriverTypeName = "SteelVivian.JobDriver_SteelVivianRepairMech";
        private static Type maidRepairDriverType;
        private static bool maidRepairDriverResolved;

        private static Type MaidRepairDriverType
        {
            get
            {
                if (!maidRepairDriverResolved)
                {
                    maidRepairDriverResolved = true;
                    maidRepairDriverType = HarmonyLib.AccessTools.TypeByName(MaidRepairDriverTypeName);
                }

                return maidRepairDriverType;
            }
        }

        // 새침한 보살핌: 팬텀세일을 수리하는 동안에만 수리 속도 헤디프를 유지한다.
        // 헤디프의 Disappears 타이머(180틱)가 안전망이라, 갱신이 끊기면 자연 소멸한다.
        public static void UpdateSisterCareHediff(Pawn storm)
        {
            HediffDef careDef = SisterCareHediff;
            if (careDef == null || storm?.health?.hediffSet == null)
            {
                return;
            }

            Verse.AI.JobDriver driver = storm.jobs?.curDriver;
            bool isRepairDriver = driver is JobDriver_RepairMech
                || (driver != null && MaidRepairDriverType?.IsInstanceOfType(driver) == true);
            bool repairingSister = isRepairDriver
                && MaidnoidFormSwitchUtility.MatchesFamily(
                    storm.CurJob?.GetTarget(TargetIndex.A).Pawn,
                    PhantomsailDefName);

            Hediff existing = storm.health.hediffSet.GetFirstHediffOfDef(careDef);
            if (repairingSister)
            {
                if (existing == null)
                {
                    existing = HediffMaker.MakeHediff(careDef, storm);
                    storm.health.AddHediff(existing);
                }

                HediffComp_Disappears disappears = existing.TryGetComp<HediffComp_Disappears>();
                if (disappears != null)
                {
                    disappears.ticksToDisappear = 180;
                }
            }
            else if (existing != null)
            {
                storm.health.RemoveHediff(existing);
            }
        }

        public static void ReconcileCompetitionHediffs()
        {
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (MaidnoidFormSwitchUtility.MatchesFamily(pawn, StormDefName))
                {
                    UpdateCompetitionHediff(pawn);
                }
                else if (MaidnoidFormSwitchUtility.MatchesFamily(
                             pawn, PhantomsailDefName))
                {
                    UpdateComposureHediff(pawn);
                }
            }
        }

        public static void ReconcileFleetConnections()
        {
            Pawn storm = null;
            Pawn phantomsail = null;
            Pawn seiren = null;
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (IsPlayerFleetPawn(pawn, StormDefName)
                    && (storm == null || pawn.thingIDNumber < storm.thingIDNumber))
                {
                    storm = pawn;
                }
                else if (IsPlayerFleetPawn(pawn, PhantomsailDefName)
                    && (phantomsail == null || pawn.thingIDNumber < phantomsail.thingIDNumber))
                {
                    phantomsail = pawn;
                }
                else if (IsPlayerFleetPawn(pawn, SeirenDefName)
                    && (seiren == null || pawn.thingIDNumber < seiren.thingIDNumber))
                {
                    seiren = pawn;
                }
            }

            bool sistersLinked = storm != null && phantomsail != null;
            Pawn primaryRecipient = storm ?? phantomsail;
            bool bridgeLinked = storm != null
                && seiren != null
                && storm.Spawned
                && seiren.Spawned
                && storm.Map == seiren.Map
                && !storm.Downed
                && !seiren.Downed;

            int protocolTier = MaidCorpsProtocolUtility.Progress?.StormProtocolTier ?? 0;
            float synchronizationStage = 1f + Mathf.Clamp(protocolTier, 0, 2);
            MarinaFleetProgressWorldComponent progress = Progress;
            int jointBridgeLaunches = progress?.JointBridgeLaunches ?? 0;
            int jointBridgeCap = ProgressionDef?.maxJointBridgeLaunches ?? 25;
            float jointBridgeStage = Mathf.Clamp(jointBridgeLaunches, 1, jointBridgeCap);
            bool jointExperienceActive = bridgeLinked && jointBridgeLaunches > 0;

            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (IsPlayerFleetPawn(pawn, StormDefName))
                {
                    EnsureHediff(
                        pawn,
                        PrimaryConnectionHediff,
                        pawn == primaryRecipient,
                        0.9f);
                    EnsureHediff(
                        pawn,
                        StormBridgeSynchronizationHediff,
                        bridgeLinked && pawn == storm,
                        synchronizationStage);
                    EnsureHediff(
                        pawn,
                        JointBridgeExperienceHediff,
                        jointExperienceActive && pawn == storm,
                        jointBridgeStage);
                }
                else if (IsPlayerFleetPawn(pawn, PhantomsailDefName))
                {
                    EnsureHediff(
                        pawn,
                        PrimaryConnectionHediff,
                        pawn == primaryRecipient,
                        0.9f);
                    EnsureHediff(
                        pawn,
                        PhantomsailAuxiliaryConnectionHediff,
                        sistersLinked && pawn == phantomsail,
                        1f);
                }
                else if (IsPlayerFleetPawn(pawn, SeirenDefName))
                {
                    EnsureHediff(
                        pawn,
                        SeirenBridgeSynchronizationHediff,
                        bridgeLinked && pawn == seiren,
                        synchronizationStage);
                    EnsureHediff(
                        pawn,
                        JointBridgeExperienceHediff,
                        jointExperienceActive && pawn == seiren,
                        jointBridgeStage);
                }
            }
        }

        public static void ReconcileDecisiveSisterCore(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return;
            }

            bool decisive = pawn.def?.defName == "Mech_MarinaX"
                || pawn.def?.defName == "Mech_PhantomX";
            if (decisive)
            {
                EnsureDecisiveSisterWorkTypes(pawn.def);
            }
            EnsureHediff(
                pawn,
                DecisiveSisterCoreHediff,
                decisive,
                1f);
            if (!decisive)
            {
                return;
            }

            // 구세이브와 전환 직후에 남아 있는 서로 다른 원본 서브코어
            // 헤디프를 하나의 자매 공용 결전 코어로 흡수한다.
            string[] replaced = { "Hediff_Fomular", "Hediff_Hightune" };
            for (int index = 0; index < replaced.Length; index++)
            {
                HediffDef oldDef = DefDatabase<HediffDef>.GetNamedSilentFail(
                    replaced[index]);
                Hediff old = oldDef == null
                    ? null
                    : pawn.health.hediffSet.GetFirstHediffOfDef(oldDef);
                if (old != null)
                {
                    pawn.health.RemoveHediff(old);
                }
            }
        }

        internal static void EnsureDecisiveSisterWorkTypes(ThingDef raceDef)
        {
            if (raceDef?.race == null)
            {
                return;
            }

            string baseDefName;
            if (raceDef.defName == "Mech_MarinaX")
            {
                baseDefName = StormDefName;
            }
            else if (raceDef.defName == "Mech_PhantomX")
            {
                baseDefName = PhantomsailDefName;
            }
            else
            {
                return;
            }

            // 결전형이 새로 얻은 작업은 유지하면서 기본형의 기존 역할을 합친다.
            // 현재 원작 기준으로 마리나 EX에는 채굴, 팬텀 EX에는 낚시가 복원된다.
            // 원작이 기본형 작업 목록을 갱신해도 Def를 다시 하드코딩하지 않고 따라간다.
            ThingDef baseDef = DefDatabase<ThingDef>.GetNamedSilentFail(baseDefName);
            MaidnoidWorkTypeInheritanceUtility.CopyMissingWorkTypes(
                baseDef,
                raceDef);

            // 자매 함장 코어의 공용 수역 탐사 기능은 두 결전형 모두에게 적용한다.
            WorkTypeDef fishing = DefDatabase<WorkTypeDef>
                .GetNamedSilentFail("Fishing");
            if (fishing == null)
            {
                return;
            }

            MaidnoidWorkTypeInheritanceUtility.EnsureWorkType(
                raceDef,
                fishing,
                2);
        }
    }

    [StaticConstructorOnStartup]
    internal static class MarinaFleetProgressCompInjector
    {
        static MarinaFleetProgressCompInjector()
        {
            Inject(MarinaFleetProgressUtility.StormDefName);
            Inject(MarinaFleetProgressUtility.PhantomsailDefName);
            Inject("Mech_MarinaX");
            Inject("Mech_PhantomX");
        }

        private static void Inject(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def?.race == null || !def.race.IsMechanoid)
            {
                return;
            }

            // 작업 탭이나 도감이 첫 EX 스폰보다 먼저 열려도 복원된 역할을 표시한다.
            MarinaFleetProgressUtility.EnsureDecisiveSisterWorkTypes(def);

            if (def.comps == null)
            {
                def.comps = new List<CompProperties>();
            }

            for (int i = 0; i < def.comps.Count; i++)
            {
                if (def.comps[i] is CompProperties_MarinaFleetProgress)
                {
                    return;
                }
            }

            def.comps.Add(new CompProperties_MarinaFleetProgress());
        }
    }

    public class CompProperties_MarinaFleetProgress : CompProperties
    {
        public CompProperties_MarinaFleetProgress()
        {
            compClass = typeof(Comp_MarinaFleetProgress);
        }
    }

    public class Comp_MarinaFleetProgress : ThingComp, IMaidnoidPersonalMissionStatus
    {
        private Pawn Pawn => parent as Pawn;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            MarinaFleetProgressUtility.ReconcileDecisiveSisterCore(Pawn);
            MarinaFleetProgressUtility.UpdateCompetitionHediff(Pawn);
            MarinaFleetProgressUtility.UpdateComposureHediff(Pawn);
            MarinaFleetProgressUtility.Progress?.ReconcileRewards();
            MarinaFleetProgressUtility.ReconcileFleetConnections();
            MarinaFleetProgressUtility.ScheduleFleetConnectionReconcile();
        }

        private const int SisterCareCheckIntervalTicks = 60;

        public override void CompTick()
        {
            base.CompTick();
            Pawn pawn = Pawn;
            if (pawn == null)
            {
                return;
            }

            if (MaidnoidFormSwitchUtility.MatchesFamily(
                    pawn, MarinaFleetProgressUtility.StormDefName)
                && pawn.IsHashIntervalTick(SisterCareCheckIntervalTicks))
            {
                MarinaFleetProgressUtility.UpdateSisterCareHediff(pawn);
                MarinaFleetProgressUtility.Progress
                    ?.ApplyStormTuneBonus(pawn);
            }

            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null
                || !pawn.IsHashIntervalTick(config.competitionCheckIntervalTicks))
            {
                return;
            }

            if (MaidnoidFormSwitchUtility.MatchesFamily(
                    pawn, MarinaFleetProgressUtility.StormDefName))
            {
                MarinaFleetProgressUtility.UpdateCompetitionHediff(pawn);
            }
            else if (MaidnoidFormSwitchUtility.MatchesFamily(
                         pawn, MarinaFleetProgressUtility.PhantomsailDefName))
            {
                MarinaFleetProgressUtility.UpdateComposureHediff(pawn);
            }
        }

        public override string CompInspectStringExtra()
        {
            return GetPersonalMissionStatus();
        }

        public string GetPersonalMissionStatus()
        {
            Pawn pawn = Pawn;
            MarinaFleetProgressWorldComponent progress = MarinaFleetProgressUtility.Progress;
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (pawn == null || progress == null || config == null)
            {
                return null;
            }

            if (MaidnoidFormSwitchUtility.MatchesFamily(
                    pawn, MarinaFleetProgressUtility.StormDefName))
            {
                if (progress.StormRewardUnlocked)
                {
                    // 함대 전체 보상: 모든 기체가 활성 상태를 표시한다.
                    return "MaidnoidAdventures_StormProgress_RewardActive".Translate();
                }

                string questStatus = progress.GravshipQuestCompleted
                    ? "MaidnoidAdventures_FleetProgress_Complete".Translate()
                    : "MaidnoidAdventures_FleetProgress_Incomplete".Translate();
                return "MaidnoidAdventures_StormProgress_Inspect".Translate(
                    progress.GravshipLaunches,
                    config.requiredGravshipLaunches,
                    questStatus);
            }

            if (MaidnoidFormSwitchUtility.MatchesFamily(
                    pawn, MarinaFleetProgressUtility.PhantomsailDefName))
            {
                if (progress.PhantomsailRewardUnlocked)
                {
                    return "MaidnoidAdventures_PhantomsailProgress_RewardActive".Translate();
                }

                return "MaidnoidAdventures_PhantomsailProgress_Inspect".Translate(
                    progress.PhantomsailHostileHumanlikeKills,
                    config.requiredHostileHumanlikeKills);
            }

            return null;
        }

        public string GetCompactPersonalMissionStatus()
        {
            Pawn pawn = Pawn;
            MarinaFleetProgressWorldComponent progress = MarinaFleetProgressUtility.Progress;
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (pawn == null || progress == null || config == null)
            {
                return null;
            }

            if (MaidnoidFormSwitchUtility.MatchesFamily(
                    pawn, MarinaFleetProgressUtility.StormDefName))
            {
                if (progress.StormRewardUnlocked)
                {
                    return "MaidnoidAdventures_StormProgress_RimHUD_Complete".Translate();
                }

                string questStatus = progress.GravshipQuestCompleted
                    ? "MaidnoidAdventures_FleetProgress_Complete".Translate()
                    : "MaidnoidAdventures_FleetProgress_Incomplete".Translate();
                return "MaidnoidAdventures_StormProgress_RimHUD".Translate(
                    progress.GravshipLaunches,
                    config.requiredGravshipLaunches,
                    questStatus);
            }

            if (MaidnoidFormSwitchUtility.MatchesFamily(
                    pawn, MarinaFleetProgressUtility.PhantomsailDefName))
            {
                return progress.PhantomsailRewardUnlocked
                    ? "MaidnoidAdventures_PhantomsailProgress_RimHUD_Complete".Translate()
                    : "MaidnoidAdventures_PhantomsailProgress_RimHUD".Translate(
                        progress.PhantomsailHostileHumanlikeKills,
                        config.requiredHostileHumanlikeKills);
            }

            return null;
        }

    }

    public class MarinaFleetProgressWorldComponent : WorldComponent
    {
        private const int RewardReconcileIntervalTicks = 600;

        private int gravshipLaunches;
        private int jointBridgeLaunches;
        private int phantomsailHostileHumanlikeKills;
        private bool gravshipQuestCompleted;
        private bool stormRewardUnlocked;
        private bool phantomsailRewardUnlocked;
        private bool combinedCompletionLetterSent;
        private bool needsInitialReconcile = true;
        private int scheduledFleetConnectionReconcileTick = -1;

        public int GravshipLaunches => gravshipLaunches;
        public int JointBridgeLaunches => jointBridgeLaunches;
        public int PhantomsailHostileHumanlikeKills => phantomsailHostileHumanlikeKills;
        public bool GravshipQuestCompleted => gravshipQuestCompleted;
        public bool StormRewardUnlocked => stormRewardUnlocked;
        public bool PhantomsailRewardUnlocked => phantomsailRewardUnlocked;

        public MarinaFleetProgressWorldComponent(World world) : base(world)
        {
        }

        public void ScheduleFleetConnectionReconcile(int delayTicks = 1)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            int requestedTick = now + Math.Max(1, delayTicks);
            if (scheduledFleetConnectionReconcileTick < 0
                || requestedTick < scheduledFleetConnectionReconcileTick)
            {
                scheduledFleetConnectionReconcileTick = requestedTick;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref gravshipLaunches, "maidnoidFleetGravshipLaunches", 0);
            Scribe_Values.Look(ref jointBridgeLaunches, "maidnoidFleetJointBridgeLaunches", 0);
            Scribe_Values.Look(ref phantomsailHostileHumanlikeKills, "maidnoidFleetPhantomsailHostileHumanlikeKills", 0);
            Scribe_Values.Look(ref gravshipQuestCompleted, "maidnoidFleetGravshipQuestCompleted", false);
            Scribe_Values.Look(ref stormRewardUnlocked, "maidnoidFleetStormRewardUnlocked", false);
            Scribe_Values.Look(ref phantomsailRewardUnlocked, "maidnoidFleetPhantomsailRewardUnlocked", false);
            Scribe_Values.Look(ref combinedCompletionLetterSent, "maidnoidFleetCombinedCompletionLetterSent", false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ClampProgress();
                needsInitialReconcile = true;
            }
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            if (!MarinaFleetProgressUtility.ModuleAvailable || Find.TickManager == null)
            {
                return;
            }

            if (needsInitialReconcile)
            {
                needsInitialReconcile = false;
                ClampProgress();
                EvaluateRewards(false);
                ReconcileRewards();
                MarinaFleetProgressUtility.ReconcileCompetitionHediffs();
                MarinaFleetProgressUtility.ReconcileFleetConnections();
            }

            int tick = Find.TickManager.TicksGame;
            if (scheduledFleetConnectionReconcileTick >= 0
                && tick >= scheduledFleetConnectionReconcileTick)
            {
                scheduledFleetConnectionReconcileTick = -1;
                MarinaFleetProgressUtility.ReconcileFleetConnections();
            }

            if (tick % RewardReconcileIntervalTicks == 0)
            {
                ReconcileRewards();
                MarinaFleetProgressUtility.ReconcileCompetitionHediffs();
                MarinaFleetProgressUtility.ReconcileFleetConnections();
            }
        }

        public void NotifyGravshipLaunch(Pawn pilot, Pawn copilot)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null)
            {
                return;
            }

            // 공동 운항 숙련은 함장과 부조종사의 역할까지 정확히 맞춘 성공 출항만 센다.
            // 기존 항로 인증과 별개의 장기 기록이므로 인증 완료 뒤에도 계속 누적한다.
            if (MarinaFleetProgressUtility.IsPlayerFleetPawn(
                    pilot,
                    MarinaFleetProgressUtility.StormDefName)
                && MarinaFleetProgressUtility.IsPlayerFleetPawn(
                    copilot,
                    MarinaFleetProgressUtility.SeirenDefName)
                && jointBridgeLaunches < config.maxJointBridgeLaunches)
            {
                jointBridgeLaunches++;
                Messages.Message(
                    "MaidnoidAdventures_JointBridgeProgress_LaunchRecorded".Translate(
                        jointBridgeLaunches,
                        config.maxJointBridgeLaunches,
                        (jointBridgeLaunches * 0.2f).ToStringPercent()),
                    pilot,
                    MessageTypeDefOf.PositiveEvent,
                    false);
                ScheduleFleetConnectionReconcile();
            }

            if (stormRewardUnlocked)
            {
                return;
            }

            if (!MarinaFleetProgressUtility.IsPlayerFleetPawn(pilot, MarinaFleetProgressUtility.StormDefName)
                && !MarinaFleetProgressUtility.IsPlayerFleetPawn(copilot, MarinaFleetProgressUtility.StormDefName))
            {
                return;
            }

            if (gravshipLaunches < config.requiredGravshipLaunches)
            {
                gravshipLaunches++;
                Messages.Message(
                    "MaidnoidAdventures_StormProgress_LaunchRecorded".Translate(
                        gravshipLaunches,
                        config.requiredGravshipLaunches),
                    pilot ?? copilot,
                    MessageTypeDefOf.PositiveEvent,
                    false);
            }

            EvaluateRewards(true);
        }

        public void NotifyGravshipQuestCompleted(string questDefName)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null
                || gravshipQuestCompleted
                || string.IsNullOrEmpty(questDefName)
                || !config.gravshipQuestDefNames.Contains(questDefName)
                || !MarinaFleetProgressUtility.HasPlayerFleetPawn(MarinaFleetProgressUtility.StormDefName))
            {
                return;
            }

            gravshipQuestCompleted = true;
            Pawn storm = MarinaFleetProgressUtility.FindRepresentative(MarinaFleetProgressUtility.StormDefName);
            Messages.Message(
                "MaidnoidAdventures_StormProgress_QuestRecorded".Translate(),
                storm,
                MessageTypeDefOf.PositiveEvent,
                false);
            EvaluateRewards(true);
        }

        public void NotifyPhantomsailHostileHumanlikeKill(Pawn killer)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null
                || phantomsailRewardUnlocked
                || !MarinaFleetProgressUtility.IsPlayerFleetPawn(killer, MarinaFleetProgressUtility.PhantomsailDefName))
            {
                return;
            }

            if (phantomsailHostileHumanlikeKills < config.requiredHostileHumanlikeKills)
            {
                phantomsailHostileHumanlikeKills++;
                if (phantomsailHostileHumanlikeKills % 10 == 0
                    || phantomsailHostileHumanlikeKills == config.requiredHostileHumanlikeKills)
                {
                    Messages.Message(
                        "MaidnoidAdventures_PhantomsailProgress_KillMilestone".Translate(
                            phantomsailHostileHumanlikeKills,
                            config.requiredHostileHumanlikeKills),
                        killer,
                        MessageTypeDefOf.PositiveEvent,
                        false);
                }
            }

            EvaluateRewards(true);
        }

        public void ReconcileRewards()
        {
            MarinaFleetProgressUtility.ReconcileFleetWideHediff(
                MarinaFleetProgressUtility.StormDefName,
                MarinaFleetProgressUtility.StormRewardHediff,
                stormRewardUnlocked);
            MarinaFleetProgressUtility.ReconcileFleetWideHediff(
                MarinaFleetProgressUtility.PhantomsailDefName,
                MarinaFleetProgressUtility.PhantomsailRewardHediff,
                phantomsailRewardUnlocked);
        }

        private void ClampProgress()
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null)
            {
                gravshipLaunches = Math.Max(0, gravshipLaunches);
                jointBridgeLaunches = Math.Max(0, jointBridgeLaunches);
                phantomsailHostileHumanlikeKills = Math.Max(0, phantomsailHostileHumanlikeKills);
                return;
            }

            gravshipLaunches = Math.Max(0, Math.Min(gravshipLaunches, config.requiredGravshipLaunches));
            jointBridgeLaunches = Math.Max(
                0,
                Math.Min(jointBridgeLaunches, config.maxJointBridgeLaunches));
            phantomsailHostileHumanlikeKills = Math.Max(
                0,
                Math.Min(phantomsailHostileHumanlikeKills, config.requiredHostileHumanlikeKills));
        }

        private void EvaluateRewards(bool notify)
        {
            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null)
            {
                return;
            }

            if (!stormRewardUnlocked
                && gravshipLaunches >= config.requiredGravshipLaunches
                && gravshipQuestCompleted)
            {
                stormRewardUnlocked = true;
                ReconcileRewards();
                if (notify)
                {
                    Pawn storm = MarinaFleetProgressUtility.FindRepresentative(MarinaFleetProgressUtility.StormDefName);
                    Find.LetterStack.ReceiveLetter(
                        "MaidnoidAdventures_StormReward_LetterLabel".Translate(),
                        "MaidnoidAdventures_StormReward_LetterText".Translate(storm?.LabelShortCap ?? "Stormmarina"),
                        LetterDefOf.PositiveEvent,
                        storm);
                }
            }

            if (!phantomsailRewardUnlocked
                && phantomsailHostileHumanlikeKills >= config.requiredHostileHumanlikeKills)
            {
                phantomsailRewardUnlocked = true;
                ReconcileRewards();
                if (notify)
                {
                    Pawn phantomsail = MarinaFleetProgressUtility.FindRepresentative(MarinaFleetProgressUtility.PhantomsailDefName);
                    Find.LetterStack.ReceiveLetter(
                        "MaidnoidAdventures_PhantomsailReward_LetterLabel".Translate(),
                        "MaidnoidAdventures_PhantomsailReward_LetterText".Translate(phantomsail?.LabelShortCap ?? "Phantomsail"),
                        LetterDefOf.PositiveEvent,
                        phantomsail);
                }
            }

            if (stormRewardUnlocked && phantomsailRewardUnlocked && !combinedCompletionLetterSent)
            {
                combinedCompletionLetterSent = true;
                if (notify)
                {
                    Find.LetterStack.ReceiveLetter(
                        "MaidnoidAdventures_FleetComplete_LetterLabel".Translate(),
                        "MaidnoidAdventures_FleetComplete_LetterText".Translate(),
                        LetterDefOf.PositiveEvent);
                }
            }

            // 마리나 항법 인증 + 팬텀 돌격대장 인가 각 1단계 (이동 +5%씩, 최대 2단계).
            MaidCorpsProtocolUtility.Progress?.SetStormProtocolTier(
                (stormRewardUnlocked ? 1 : 0) + (phantomsailRewardUnlocked ? 1 : 0));
        }

        internal void ApplyStormTuneBonus(Pawn storm)
        {
            if (!stormRewardUnlocked
                || !MarinaFleetProgressUtility.IsPlayerFleetPawn(
                    storm,
                    MarinaFleetProgressUtility.StormDefName)
                || storm.CurJobDef?.defName
                    != MarinaFleetProgressUtility.StormTuneJobDefName)
            {
                return;
            }

            MarinaFleetProgressionDef config = MarinaFleetProgressUtility.ProgressionDef;
            if (config == null || config.stormTuneBonusTicks <= 0)
            {
                return;
            }

            int currentTick = Find.TickManager.TicksGame;
            Building_GravEngine engine =
                storm.CurJob.GetTarget(TargetIndex.B).Thing
                    as Building_GravEngine;
            if (engine == null || engine.Destroyed
                || engine.cooldownCompleteTick <= currentTick)
            {
                return;
            }

            engine.cooldownCompleteTick = Math.Max(
                currentTick,
                engine.cooldownCompleteTick - config.stormTuneBonusTicks);
        }
    }
}
