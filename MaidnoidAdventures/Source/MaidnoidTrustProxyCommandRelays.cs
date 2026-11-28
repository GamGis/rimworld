using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 신뢰 회선 중계기. 감독자와 쌓은 호감도의 깊이만큼 수신 회선의 단계를
    /// 올린다. 전속 회선망이 활성 전속의 수를 세는 것과 달리 여기서는 한 인격과
    /// 쌓은 관계 하나만 읽으므로, 기존 호감도 조회를 그대로 쓰고 새 전역 순회를
    /// 만들지 않는다.
    /// </summary>
    internal static class MaidnoidTrustLineRelay
    {
        internal const string ImplantDefName =
            "MaidnoidAdventures_TrustLineCommandRelayImplant";
        private const string LinkDefName =
            "MaidnoidAdventures_TrustLineCommandLink";

        private const int Tier1Affinity = 30;
        private const int Tier2Affinity = 70;
        private const int Tier3Affinity = 100;

        /// <summary>
        /// 조정기의 폰 순회 안에서 메카 하나마다 호출한다.
        /// <paramref name="hasRelay"/>는 현재 감독자가 이 중계기를 이식했는지다.
        /// </summary>
        internal static void ApplyTo(Pawn mech, Pawn overseer, bool hasRelay)
        {
            HediffDef linkDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(LinkDefName);
            if (linkDef == null)
            {
                return;
            }

            int severity = hasRelay ? SeverityFor(mech, overseer) : 0;
            MaidnoidCommandRelayNetwork.EnsureLink(
                mech,
                linkDef,
                severity > 0,
                severity);
        }

        private static int SeverityFor(Pawn mech, Pawn overseer)
        {
            // 시나리오에서는 오리지널 등록부가 정본이다. 일반 플레이에는
            // 오리지널 등록부가 없으므로 자동 번호명이 아닌 고유 이름을 가진
            // 기체만 관계의 당사자로 인정한다.
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            bool isRelationshipUnit = campaign?.IsScenario == true
                ? campaign.IsOriginal(mech)
                : mech?.Name?.Numerical == false;
            if (!isRelationshipUnit)
            {
                return 0;
            }

            if (!MaidnoidAffinityProfiles.TryGet(
                    mech,
                    out MaidnoidAffinityProfile profile))
            {
                return 0;
            }

            int affinity = MaidnoidAffinityUtility.Progress
                ?.GetAffinity(profile, overseer) ?? 0;
            if (affinity >= Tier3Affinity)
            {
                return 3;
            }

            if (affinity >= Tier2Affinity)
            {
                return 2;
            }

            return affinity >= Tier1Affinity ? 1 : 0;
        }
    }

    /// <summary>
    /// 대리 지휘 중계기. 감독자가 쓰러지면 감독 메카 하나가 그를 침대로 옮기고
    /// 나머지는 쓰러진 감독자 주변을 지킨다. 감독권과 대역폭, 메크링크 관계는 옮기지
    /// 않는다. 원본 관계를 그대로 두고 임시 상태 헤디프와 강제 작업만 쓴다.
    /// </summary>
    internal static class MaidnoidProxyCommandRelay
    {
        internal const string ImplantDefName =
            "MaidnoidAdventures_ProxyCommandRelayImplant";
        private const string LinkDefName =
            "MaidnoidAdventures_ProxyCommandLink";
        private const string GuardDefName =
            "MaidnoidAdventures_ProxyCommandGuard";
        private const string CooldownDefName =
            "MaidnoidAdventures_ProxyCommandCooldown";
        private const string AirRescuePendingDefName =
            "MaidnoidAdventures_ProxyAirRescuePending";
        private const string ShepherdiRescueAbilityDefName = "ShepherdiO1";

        private const float GuardRadius = 10f;
        private const int GuardWanderCells = 4;
        private const int GuardJobDuration = 7500;

        private static readonly List<Candidate> Candidates =
            new List<Candidate>();
        private static readonly HashSet<Pawn> TriggeredOverseers =
            new HashSet<Pawn>();
        private static bool rescueJobFailedOnce;
        private static bool airRescueJobFailedOnce;

        /// <summary>
        /// 조정기의 폰 순회 안에서 메카 하나마다 호출한다. 실제 발동은 순회가
        /// 끝난 뒤 <see cref="FinishPass"/>에서 감독자 단위로 처리한다.
        /// </summary>
        internal static void ApplyTo(Pawn mech, Pawn overseer, bool hasRelay)
        {
            HediffDef linkDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(LinkDefName);
            HediffDef guardDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(GuardDefName);
            if (linkDef == null || guardDef == null)
            {
                return;
            }

            MaidnoidCommandRelayNetwork.EnsureLink(mech, linkDef, hasRelay);

            bool airRescuePending = HasAirRescuePending(overseer);
            bool controllerIsDown = hasRelay
                && (IsDownedController(overseer)
                    || (airRescuePending
                        && overseer != null
                        && !overseer.Dead
                        && overseer.Downed));
            if (!controllerIsDown)
            {
                RemoveAirRescuePending(overseer);

                // 감독자가 깨어났거나 사망·이탈했으면 즉시 해제한다.
                Hediff guard =
                    mech.health.hediffSet.GetFirstHediffOfDef(guardDef);
                if (guard != null)
                {
                    mech.health.RemoveHediff(guard);
                }

                CancelGuardJob(mech, overseer);

                return;
            }

            if (!mech.health.hediffSet.HasHediff(guardDef))
            {
                // 3시간 상태가 끝났지만 감독자는 아직 쓰러져 있을 수 있다.
                // 이때 대기 작업만 남지 않도록 함께 정리한다.
                CancelGuardJob(mech, overseer);
            }

            if (mech.Dead
                || mech.Downed
                || mech.MapHeld != overseer.MapHeld
                || !mech.Spawned)
            {
                return;
            }

            Candidates.Add(new Candidate(mech, overseer));
        }

        /// <summary>조정기의 폰 순회가 끝난 뒤 한 번 호출한다.</summary>
        internal static void FinishPass()
        {
            if (Candidates.Count == 0)
            {
                return;
            }

            HediffDef guardDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(GuardDefName);
            HediffDef cooldownDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(CooldownDefName);
            HediffDef airRescuePendingDef = DefDatabase<HediffDef>
                .GetNamedSilentFail(AirRescuePendingDefName);
            if (guardDef == null
                || cooldownDef == null
                || airRescuePendingDef == null)
            {
                Candidates.Clear();
                return;
            }

            TriggeredOverseers.Clear();
            FinishPendingAirRescues(airRescuePendingDef);
            for (int index = 0; index < Candidates.Count; index++)
            {
                Pawn overseer = Candidates[index].Overseer;
                if (TriggeredOverseers.Contains(overseer)
                    || overseer.health?.hediffSet == null
                    || overseer.health.hediffSet.HasHediff(cooldownDef))
                {
                    continue;
                }

                // 재사용 대기를 먼저 걸어 같은 다운에서 다시 발동하지 않게 한다.
                overseer.health.AddHediff(
                    HediffMaker.MakeHediff(cooldownDef, overseer));
                TriggeredOverseers.Add(overseer);
                if (TryAssignShepherdiAirRescue(overseer))
                {
                    overseer.health.AddHediff(
                        HediffMaker.MakeHediff(
                            airRescuePendingDef,
                            overseer));
                }
                else
                {
                    AssignRescuer(overseer);
                }
            }

            for (int index = 0; index < Candidates.Count; index++)
            {
                Candidate candidate = Candidates[index];
                Pawn mech = candidate.Mech;
                if (TriggeredOverseers.Contains(candidate.Overseer)
                    && !mech.health.hediffSet.HasHediff(guardDef))
                {
                    mech.health.AddHediff(
                        HediffMaker.MakeHediff(guardDef, mech));
                }

                if (mech.health.hediffSet.HasHediff(guardDef))
                {
                    HoldPosition(mech, candidate.Overseer);
                }
            }

            Candidates.Clear();
            TriggeredOverseers.Clear();
        }

        private static bool IsDownedController(Pawn overseer)
        {
            return overseer != null
                && !overseer.Dead
                && overseer.Downed
                && overseer.Spawned;
        }

        /// <summary>
        /// 쓰러진 감독자에게 가장 가까운 기체 하나에게 구조 작업을 지정한다.
        /// 메카가 이 작업을 받지 못하는 환경이면 호위만 남고 조용히 넘어간다.
        /// </summary>
        private static bool AssignRescuer(Pawn overseer)
        {
            if (overseer?.InBed() == true)
            {
                return true;
            }

            var options = new List<RescueOption>();
            for (int index = 0; index < Candidates.Count; index++)
            {
                Candidate candidate = Candidates[index];
                if (candidate.Overseer != overseer
                    || candidate.Mech.jobs == null
                    || candidate.Mech.Drafted
                    || candidate.Mech.carryTracker?.CarriedThing != null
                    || IsCombatOrRescueJob(candidate.Mech.CurJob))
                {
                    continue;
                }

                Pawn mech = candidate.Mech;
                if (!mech.CanReserveAndReach(
                        overseer,
                        PathEndMode.ClosestTouch,
                        Danger.Deadly))
                {
                    continue;
                }

                Building_Bed bed = RestUtility.FindBedFor(
                    overseer,
                    mech,
                    false,
                    false,
                    overseer.GuestStatus);
                if (bed == null)
                {
                    continue;
                }

                options.Add(new RescueOption(
                    mech,
                    bed,
                    mech.Position.DistanceToSquared(overseer.Position)));
            }

            options.Sort((left, right) =>
                left.DistanceSquared.CompareTo(right.DistanceSquared));
            for (int index = 0; index < options.Count; index++)
            {
                RescueOption option = options[index];
                try
                {
                    Job job = JobMaker.MakeJob(
                        JobDefOf.Rescue,
                        overseer,
                        option.Bed);
                    job.count = 1;
                    if (option.Mech.jobs.TryTakeOrderedJob(job, JobTag.Misc))
                    {
                        return true;
                    }
                }
                catch (Exception exception)
                {
                    if (!rescueJobFailedOnce)
                    {
                        rescueJobFailedOnce = true;
                        Log.Warning(
                            "[MaidnoidAdventures] 대리 지휘 중계기가 구조 작업을 "
                            + "지정하지 못했습니다. 다음 기체를 확인합니다: "
                            + exception.GetBaseException().Message);
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 셰퍼디의 원본 「작전: 구조」가 준비되어 있으면 일반 운반보다 먼저
        /// 사용한다. AbilityDef 이름과 바닐라 Ability API만 참조하므로 아주르트레일
        /// 모드가 없는 환경에서는 조용히 일반 구조로 돌아간다.
        /// </summary>
        private static bool TryAssignShepherdiAirRescue(Pawn overseer)
        {
            AbilityDef rescueDef = DefDatabase<AbilityDef>
                .GetNamedSilentFail(ShepherdiRescueAbilityDefName);
            if (rescueDef == null || overseer?.Spawned != true)
            {
                return false;
            }

            for (int index = 0; index < Candidates.Count; index++)
            {
                Candidate candidate = Candidates[index];
                Pawn mech = candidate.Mech;
                if (candidate.Overseer != overseer
                    || mech?.abilities == null
                    || mech.jobs == null
                    || mech.Dead
                    || mech.Downed
                    || mech.carryTracker?.CarriedThing != null)
                {
                    continue;
                }

                try
                {
                    Ability ability = mech.abilities.GetAbility(
                        rescueDef,
                        includeTemporary: true);
                    if (ability == null
                        || !ability.CanQueueCast
                        || !ability.verb.ValidateTarget(overseer, false))
                    {
                        continue;
                    }

                    Job job = ability.GetJob(
                        overseer,
                        LocalTargetInfo.Invalid);
                    if (mech.jobs.TryTakeOrderedJob(job, JobTag.Misc))
                    {
                        return true;
                    }
                }
                catch (Exception exception)
                {
                    if (!airRescueJobFailedOnce)
                    {
                        airRescueJobFailedOnce = true;
                        Log.Warning(
                            "[MaidnoidAdventures] 대리 지휘 중계기가 셰퍼디의 "
                            + "작전: 구조를 지정하지 못했습니다. 일반 구조로 "
                            + "전환합니다: "
                            + exception.GetBaseException().Message);
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 작전: 구조는 목표를 출발 지점이나 귀환 표지로 데려오지만 침대에 눕히지는
        /// 않는다. 비행 중에는 숨겨 둔 표식을 유지하고, 귀환 뒤 일반 구조 작업을
        /// 한 번 이어서 침대까지 마무리한다.
        /// </summary>
        private static void FinishPendingAirRescues(HediffDef pendingDef)
        {
            TriggeredOverseers.Clear();
            for (int index = 0; index < Candidates.Count; index++)
            {
                Pawn overseer = Candidates[index].Overseer;
                if (overseer?.health?.hediffSet == null
                    || TriggeredOverseers.Contains(overseer)
                    || !overseer.health.hediffSet.HasHediff(pendingDef))
                {
                    continue;
                }

                TriggeredOverseers.Add(overseer);
                if (overseer.Dead || !overseer.Downed || overseer.InBed())
                {
                    RemoveAirRescuePending(overseer, pendingDef);
                    continue;
                }

                if (overseer.Spawned && AssignRescuer(overseer))
                {
                    RemoveAirRescuePending(overseer, pendingDef);
                }
            }

            TriggeredOverseers.Clear();
        }

        private static bool HasAirRescuePending(Pawn overseer)
        {
            HediffDef pendingDef = DefDatabase<HediffDef>
                .GetNamedSilentFail(AirRescuePendingDefName);
            return pendingDef != null
                && overseer?.health?.hediffSet?.HasHediff(pendingDef) == true;
        }

        private static void RemoveAirRescuePending(
            Pawn overseer,
            HediffDef pendingDef = null)
        {
            pendingDef ??= DefDatabase<HediffDef>
                .GetNamedSilentFail(AirRescuePendingDefName);
            if (pendingDef == null || overseer?.health?.hediffSet == null)
            {
                return;
            }

            Hediff pending = overseer.health.hediffSet
                .GetFirstHediffOfDef(pendingDef);
            if (pending != null)
            {
                overseer.health.RemoveHediff(pending);
            }
        }

        /// <summary>
        /// 호위. 교전 중이거나 감독자를 운반 중인 기체는 건드리지 않고, 반경을
        /// 벗어난 기체만 쓰러진 감독자 근처로 되돌린다.
        /// </summary>
        private static void HoldPosition(Pawn mech, Pawn overseer)
        {
            if (mech.jobs == null
                || mech.Drafted
                || mech.Downed
                || mech.Map == null
                || mech.Map != overseer.Map)
            {
                return;
            }

            if (mech.carryTracker?.CarriedThing != null)
            {
                return;
            }

            Job current = mech.CurJob;
            if (IsCombatOrRescueJob(current))
            {
                return;
            }

            bool inside = mech.Position.InHorDistOf(
                overseer.Position,
                GuardRadius);
            if (IsGuardJob(current, overseer))
            {
                if (inside && current.def == JobDefOf.Wait_Combat)
                {
                    return;
                }

                if (!inside
                    && current.def == JobDefOf.Goto
                    && current.targetA.IsValid
                    && current.targetA.Cell.InHorDistOf(
                        overseer.Position,
                        GuardRadius))
                {
                    return;
                }
            }

            if (inside)
            {
                Job wait = JobMaker.MakeJob(JobDefOf.Wait_Combat);
                wait.expiryInterval = GuardJobDuration;
                wait.canUseRangedWeapon = true;
                wait.SetTarget(TargetIndex.C, overseer);
                mech.jobs.StartJob(
                    wait,
                    JobCondition.InterruptForced);
                return;
            }

            IntVec3 cell = CellFinder.RandomClosewalkCellNear(
                overseer.Position,
                overseer.Map,
                GuardWanderCells);
            if (!cell.IsValid)
            {
                return;
            }

            Job goTo = JobMaker.MakeJob(JobDefOf.Goto, cell);
            goTo.SetTarget(TargetIndex.C, overseer);
            mech.jobs.StartJob(
                goTo,
                JobCondition.InterruptForced);
        }

        private static bool IsCombatOrRescueJob(Job job)
        {
            return job != null
                && (job.def == JobDefOf.AttackStatic
                    || job.def == JobDefOf.AttackMelee
                    || job.def == JobDefOf.Rescue
                    || job.ability?.def?.defName
                        == ShepherdiRescueAbilityDefName);
        }

        private static bool IsGuardJob(Job job, Pawn overseer)
        {
            if (job == null
                || (job.def != JobDefOf.Wait_Combat
                    && job.def != JobDefOf.Goto))
            {
                return false;
            }

            Pawn target = job.targetC.Thing as Pawn;
            if (target == null)
            {
                return false;
            }

            if (overseer != null)
            {
                return target == overseer;
            }

            HediffDef cooldownDef = DefDatabase<HediffDef>
                .GetNamedSilentFail(CooldownDefName);
            return cooldownDef != null
                && target.health?.hediffSet?.HasHediff(cooldownDef) == true;
        }

        private static void CancelGuardJob(Pawn mech, Pawn overseer)
        {
            if (mech?.jobs != null && IsGuardJob(mech.CurJob, overseer))
            {
                mech.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        private readonly struct Candidate
        {
            internal readonly Pawn Mech;
            internal readonly Pawn Overseer;

            internal Candidate(Pawn mech, Pawn overseer)
            {
                Mech = mech;
                Overseer = overseer;
            }
        }

        private readonly struct RescueOption
        {
            internal readonly Pawn Mech;
            internal readonly Building_Bed Bed;
            internal readonly float DistanceSquared;

            internal RescueOption(
                Pawn mech,
                Building_Bed bed,
                float distanceSquared)
            {
                Mech = mech;
                Bed = bed;
                DistanceSquared = distanceSquared;
            }
        }
    }
}
