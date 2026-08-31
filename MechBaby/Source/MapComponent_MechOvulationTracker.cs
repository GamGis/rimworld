using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MechBaby
{
    // 맵의 모든 호환 메카를 추적하면서 배란 주기를 관리.
    // 5초마다 한 번씩 체크 (300 tick).
    public class MapComponent_MechOvulationTracker : MapComponent
    {
        private const int CheckInterval = 300;

        // 메카별 마지막 배란 시작 tick (영구 저장)
        private Dictionary<Pawn, int> lastOvulationStartTick = new Dictionary<Pawn, int>();

        // 저장용 임시 리스트
        private List<Pawn> scribePawns;
        private List<int> scribeTicks;

        public MapComponent_MechOvulationTracker(Map map) : base(map) { }

        // 자궁 적출 시 호출 — 추적 정보 삭제
        public void BeginNewCycle(Pawn mech)
        {
            if (mech != null)
            {
                lastOvulationStartTick[mech] = Find.TickManager.TicksGame + GetCycleTicks(mech);
            }
        }

        public void ForgetMech(Pawn mech)
        {
            lastOvulationStartTick.Remove(mech);
        }

        // 자궁 이식 시 호출 — 지금부터 한 주기 시작 (즉시 배란 X)
        public void RegisterFreshInstall(Pawn mech)
        {
            BeginNewCycle(mech);
        }

        // 개발자 기즈모에서 호출 — 주기를 지금으로 당겨 배란 창을 연다.
        //
        // Hediff 를 직접 붙이지 않는 이유: 이 추적기가 배란 상태의 정본이고, 자기 주기와
        // 어긋나는 Hediff 는 다음 검사(5초)에서 걷어낸다. 시작 시각만 옮기면 추적기가
        // 스스로 Hediff 를 붙이므로 정본이 한 군데로 유지된다.
        public void ForceOvulationNow(Pawn mech)
        {
            if (mech == null) return;
            lastOvulationStartTick[mech] = Find.TickManager.TicksGame;
        }

        private static int GetCycleTicks(Pawn mech)
        {
            CompProperties_CanGestate ext = mech?.def?.GetModExtension<CompProperties_CanGestate>();
            WombTierExtension wombExt = MechBabyJobUtility.GetWombTierExtension(mech);
            float cycleDays = wombExt?.ovulationCycleDays ?? ext?.ovulationCycleDays ?? 24f;
            return (int)(cycleDays * 60000f);
        }

        public override void MapComponentTick()
        {
            if (Find.TickManager.TicksGame % CheckInterval != 0) return;

            int now = Find.TickManager.TicksGame;
            HediffDef ovulationDef = MechBabyDefOf.MechBaby_Ovulation;

            // 배란 주기를 껐다면 주기를 돌리지 않는다.
            // 이미 붙어 있던 배란 hediff 는 아래 정리 구간이 자연히 걷어내도록 두지 않고
            // 여기서 직접 제거한다. 켜고 끄기를 오가도 상태가 남지 않아야 한다.
            if (!MechBabyMod.OvulationCycleOn)
            {
                RemoveAllOvulation(ovulationDef);
                return;
            }
            HediffDef pregnantDef = MechBabyDefOf.MechBaby_Gestation;

            foreach (Pawn mech in map.mapPawns.AllPawnsSpawned)
            {
                CompProperties_CanGestate ext = mech.def.GetModExtension<CompProperties_CanGestate>();
                if (ext == null) continue;
                if (mech.Dead || mech.health == null) continue;

                // 인공 자궁이 이식돼 있어야만 배란 진행 (3종 중 하나라도)
                if (!MechBabyValidator.HasWomb(mech))
                {
                    // 자궁 없는데 배란 hediff 남아있으면 제거
                    Hediff stale = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (stale != null) mech.health.RemoveHediff(stale);
                    continue;
                }

                // 자궁 티어별 주기/윈도우 우선 적용
                WombTierExtension wombExt = MechBabyJobUtility.GetWombTierExtension(mech);
                float cycleDays = wombExt?.ovulationCycleDays ?? ext.ovulationCycleDays;
                float windowDays = wombExt?.ovulationWindowDays ?? ext.ovulationWindowDays;

                // 임신 중 또는 출산 준비 중이면 배란 무시
                HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
                bool isPregnant = mech.health.hediffSet.HasHediff(pregnantDef)
                    || (readyDef != null && mech.health.hediffSet.HasHediff(readyDef));
                if (isPregnant)
                {
                    Hediff ovu = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (ovu != null) mech.health.RemoveHediff(ovu);
                    continue;
                }

                // 마지막 배란 정보
                if (!lastOvulationStartTick.TryGetValue(mech, out int lastTick))
                {
                    lastTick = now;
                    lastOvulationStartTick[mech] = lastTick;
                }

                int cycleTicks = (int)(cycleDays * 60000f);
                int windowTicks = (int)(windowDays * 60000f);
                int elapsed = now - lastTick;

                if (elapsed < 0)
                {
                    Hediff pendingOvulation = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (pendingOvulation != null) mech.health.RemoveHediff(pendingOvulation);
                    continue;
                }

                // 주기 완료 → 새 배란 시작
                if (elapsed >= cycleTicks)
                {
                    lastOvulationStartTick[mech] = now;
                    elapsed = 0;
                }

                bool isOvulating = elapsed < windowTicks;
                bool hasOvulationHediff = mech.health.hediffSet.HasHediff(ovulationDef);

                if (isOvulating && !hasOvulationHediff)
                {
                    // 복부에 부착 (자궁과 같은 위치)
                    BodyPartRecord abdomen = MechBaby.JobDriver_InstallWomb.FindGestationSite(mech);
                    Hediff h = HediffMaker.MakeHediff(ovulationDef, mech, abdomen);
                    mech.health.AddHediff(h);

                    // 메카나이터에게 알림
                    Pawn overseer = mech.GetOverseer();
                    if (overseer != null && overseer.IsColonistPlayerControlled)
                    {
                        Messages.Message(
                            "MechBaby_OvulationStarted".Translate(mech.LabelShort),
                            mech, MessageTypeDefOf.NeutralEvent);
                    }
                }
                else if (!isOvulating && hasOvulationHediff)
                {
                    // 추적기상 윈도우 밖이면 hediff 제거 (외부 부여라도 추적기 우선)
                    Hediff h = mech.health.hediffSet.GetFirstHediffOfDef(ovulationDef);
                    if (h != null) mech.health.RemoveHediff(h);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref lastOvulationStartTick, "lastOvulationStartTick",
                LookMode.Reference, LookMode.Value, ref scribePawns, ref scribeTicks);

            if (Scribe.mode == LoadSaveMode.PostLoadInit && lastOvulationStartTick == null)
            {
                lastOvulationStartTick = new Dictionary<Pawn, int>();
            }
        }

        // 설정을 끈 뒤 남아 있는 배란 hediff 를 전부 제거한다.
        private void RemoveAllOvulation(HediffDef ovulationDef)
        {
            if (ovulationDef == null || map?.mapPawns == null)
            {
                return;
            }

            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToList())
            {
                Hediff hediff =
                    pawn?.health?.hediffSet?.GetFirstHediffOfDef(ovulationDef);
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
