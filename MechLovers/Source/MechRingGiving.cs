using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // ============================================================
    // 반지 끼워주기
    //
    // [왜 따로 있나]
    //   반지는 원래 고백이 성사될 때 반지함을 들고 있었다면 함께 끼워졌다.
    //   그러다 보니 일반 고백으로 연인이 된 관계는 반지를 낄 방법이 영영 없었고,
    //   결혼도 할 수 없었다.
    //
    //   반지를 건네는 일은 고백에 딸려오는 부산물이 아니라
    //   그 자체로 하나의 단계여야 한다.
    //
    // [관계의 순서]
    //   연인 → 반지 증정 → 청혼 → 약혼 → 결혼식 → 부부
    // ============================================================

    public static class MechRingUtil
    {
        // 콜로니의 반지함 def 들 (DefOf 에 없으므로 이름으로 조회)
        private static List<ThingDef> ringBoxCache;

        public static List<ThingDef> RingBoxDefs()
        {
            if (ringBoxCache != null) return ringBoxCache;

            ringBoxCache = new List<ThingDef>();
            foreach (string n in new[] { "WeddingRingBox_Silver", "WeddingRingBox_Gold", "WeddingRingBox_Jade" })
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(n);
                if (d != null) ringBoxCache.Add(d);
            }
            return ringBoxCache;
        }

        // 이 사람이 닿을 수 있는 반지함을 찾는다
        public static Thing FindRingBox(Pawn human)
        {
            if (human?.Map == null) return null;

            foreach (ThingDef def in RingBoxDefs())
            {
                List<Thing> list = human.Map.listerThings.ThingsOfDef(def);
                for (int i = 0; i < list.Count; i++)
                {
                    Thing t = list[i];
                    if (t == null || t.Destroyed) continue;
                    if (t.IsForbidden(human)) continue;
                    if (!human.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Deadly)) continue;
                    return t;
                }
            }
            return null;
        }

        // 양쪽 다 반지를 끼고 있는가
        public static bool BothWearRings(Pawn human, Pawn mech)
        {
            return HasHediff(human, MechLoversDefOf.MechLovers_WeddingRing)
                && HasHediff(mech, MechLoversDefOf.MechLovers_WeddingRing_Mech);
        }

        public static bool HasHediff(Pawn p, HediffDef def)
        {
            if (p?.health?.hediffSet == null || def == null) return false;
            return p.health.hediffSet.HasHediff(def);
        }

        // 반지를 건넬 수 있는가
        public static AcceptanceReport CanGiveRing(Pawn human, Pawn mech)
        {
            if (human == null || mech == null) return false;
            if (!human.RaceProps.Humanlike || human.RaceProps.IsMechanoid) return false;
            if (!mech.RaceProps.IsMechanoid) return false;
            if (mech.Faction == null || !mech.Faction.IsPlayer) return false;
            if (mech.Dead || mech.Destroyed) return false;

            // 연인에게만 건넨다
            if (!MechSocialOpinionUtil.HasMechLoverRelation(human, mech))
                return new AcceptanceReport("MechLovers_Ring_NotLovers".Translate());

            if (BothWearRings(human, mech))
                return new AcceptanceReport("MechLovers_Ring_AlreadyWorn".Translate());

            if (FindRingBox(human) == null)
                return new AcceptanceReport("MechLovers_Ring_NoBox".Translate());

            return true;
        }

        // 실제로 끼워준다
        public static void GiveRings(Pawn human, Pawn mech, Thing ringBox)
        {
            bool humanRing = MechLoversProposeUtil.ApplyRing(human, MechLoversDefOf.MechLovers_WeddingRing);
            bool mechRing = MechLoversProposeUtil.ApplyRing(mech, MechLoversDefOf.MechLovers_WeddingRing_Mech);

            // 반지가 실제로 끼워졌을 때만 반지함을 쓴다. 못 끼웠는데 반지만 사라지던 문제 방지.
            if (!humanRing || !mechRing) return;

            ringBox?.SplitOff(1)?.Destroy(DestroyMode.Vanish);

            Messages.Message(
                "MechLovers_Ring_Given".Translate(human.LabelShort, mech.LabelShort),
                new LookTargets(human, mech),
                MessageTypeDefOf.PositiveEvent, false);
        }
    }

    // ---------- 우클릭: 반지 끼워주기 ----------
    public class FloatMenuOptionProvider_MechGiveRing : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker == null || clickedPawn == null) yield break;
            if (!clickedPawn.RaceProps.IsMechanoid) yield break;
            if (clickedPawn.Faction != Faction.OfPlayer) yield break;
            if (!worker.RaceProps.Humanlike || worker.RaceProps.IsMechanoid) yield break;

            // 연인이 아니면 메뉴 자체를 띄우지 않는다
            if (!MechSocialOpinionUtil.HasMechLoverRelation(worker, clickedPawn)) yield break;

            AcceptanceReport report = MechRingUtil.CanGiveRing(worker, clickedPawn);
            string label = "MechLovers_Ring_Give".Translate(clickedPawn.LabelShort);

            if (!report.Accepted)
            {
                yield return new FloatMenuOption(label + " (" + report.Reason + ")", null);
                yield break;
            }

            yield return new FloatMenuOption(label, delegate
            {
                Thing box = MechRingUtil.FindRingBox(worker);
                if (box == null) return;

                Job job = JobMaker.MakeJob(MechRingDefOf.MechLovers_GiveRing, box, clickedPawn);
                job.count = 1;
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }
    }

    [DefOf]
    public static class MechRingDefOf
    {
        public static JobDef MechLovers_GiveRing;

        static MechRingDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(MechRingDefOf)); }
    }

    // ---------- 반지 끼워주기 작업 ----------
    //   A = 반지함, B = 메카
    public class JobDriver_GiveRing : JobDriver
    {
        private const int GiveTicks = 240;

        private Thing RingBox => job.GetTarget(TargetIndex.A).Thing;
        private Pawn Mech => job.GetTarget(TargetIndex.B).Thing as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            // 반지함만 예약한다.
            //
            //   메카까지 예약하면, 그 메카가 다른 일(수리·충전·작업)에 이미
            //   예약되어 있을 때 예약이 실패하고 잡이 시작조차 되지 않는다.
            //   기존 청혼 잡도 반지함만 예약한다.
            return pawn.Reserve(RingBox, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            // TargetIndex.A(반지함)는 StartCarryThing 이후 pawn이 들고 다니면서 despawn 상태가 된다.
            // 따라서 A에 대한 전역 FailOnDespawnedNullOrForbidden을 걸면,
            // 반지함을 집는 순간 바로 job이 실패한다.
            // 반지함 despawn/forbidden 검사는 집기 전 이동 toil에만 붙인다.
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(() => Mech == null || Mech.Dead);

            // 반지함을 집는다.
            //   StartCarryThing 의 기본값을 그대로 쓰면 job.count 와 스택 수가
            //   맞지 않을 때 조용히 실패한다. 기존 청혼 잡과 동일하게 명시한다.
            //     putRemainderInQueue / subtractNumTakenFromJobCount /
            //     failIfStackCountLessThanJobCount  → 전부 false
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, false, false, false);

            // 메카에게 간다.
            // 반지함을 못 들었으면 이후 진행하지 않는다.
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch)
                .FailOn(() => pawn.carryTracker.CarriedThing == null || pawn.carryTracker.CarriedThing.Destroyed);

            // 반지를 끼워준다
            Toil give = Toils_General.Wait(GiveTicks, TargetIndex.B);
            give.WithProgressBarToilDelay(TargetIndex.B);
            give.handlingFacing = true;
            give.tickAction = delegate
            {
                if (Mech != null)
                {
                    pawn.rotationTracker.FaceTarget(Mech);
                    Mech.rotationTracker.FaceTarget(pawn);
                }
                if (pawn.IsHashIntervalTick(40))
                {
                    FleckMaker.ThrowMetaIcon(pawn.Position, pawn.Map, FleckDefOf.Heart);
                }
            };
            yield return give;

            Toil finish = new Toil();
            finish.initAction = delegate
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (Mech == null) { EndJobWith(JobCondition.Errored); return; }
                if (carried == null || carried.Destroyed) { EndJobWith(JobCondition.Incompletable); return; }

                MechRingUtil.GiveRings(pawn, Mech, carried);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
