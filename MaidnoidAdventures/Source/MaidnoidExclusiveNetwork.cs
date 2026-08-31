using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // ============================================================
    //  전속 회선망
    //
    //  전속 기록은 IdentityKey 하나당 하나다. 일반 모드에서 같은 인격의 외형 둘이
    //  동시에 존재할 수 있으므로, 물리 기체 수가 아니라 IdentityKey 를 중복 제거해
    //  통제관의 활성 전속 수를 계산한다. 같은 인격의 활성 기체들은 모두 동일한
    //  회선 단계를 받되 통제관 쪽 대역폭에는 한 명으로만 반영된다.
    //
    //  2500틱마다 모든 맵·카라반·이동 수송기의 살아 있는 폰만 한 번 훑는다.
    //  이때 현재 활성 대상뿐 아니라 이전 헤디프 보유자도 함께 조정하여 감독자 해제,
    //  전속 변경, 세력 변경 뒤에 보너스가 남지 않게 한다.
    //
    //  기체별 단계는 10에서 멈춘다. 다만 활성 기체 수와 기체별 보정이 함께 늘므로
    //  정착지 전체의 합산 이득은 10명 전까지 선형보다 빠르게 커진다. 이것은
    //  "전속이 많을수록 회선망 전체가 좋아진다"는 사용자 결정에 따른 의도된 구조다.
    // ============================================================
    internal static class MaidnoidExclusiveNetwork
    {
        private const int RecheckInterval = 2500;

        private static readonly HashSet<Pawn> SeenPawns =
            new HashSet<Pawn>();
        private static readonly HashSet<Pawn> ActiveMaidnoidBodies =
            new HashSet<Pawn>();
        private static readonly Dictionary<int, Pawn> PawnsByThingId =
            new Dictionary<int, Pawn>();
        private static readonly Dictionary<Pawn, Pawn> ControllerByMaidnoid =
            new Dictionary<Pawn, Pawn>();
        private static readonly Dictionary<Pawn, HashSet<string>>
            ActiveIdentitiesByController =
                new Dictionary<Pawn, HashSet<string>>();

        internal static HediffDef ControllerHediff =>
            DefDatabase<HediffDef>.GetNamedSilentFail(
                "MaidnoidAdventures_ExclusiveNetworkController");

        internal static HediffDef MaidnoidHediff =>
            DefDatabase<HediffDef>.GetNamedSilentFail(
                "MaidnoidAdventures_ExclusiveNetworkMaidnoid");

        internal static void Refresh(bool force = false)
        {
            TickManager ticks = Find.TickManager;
            if (ticks == null
                || (!force && ticks.TicksGame % RecheckInterval != 0))
            {
                return;
            }

            HediffDef controllerDef = ControllerHediff;
            HediffDef maidnoidDef = MaidnoidHediff;
            if (controllerDef == null && maidnoidDef == null)
            {
                return;
            }

            MaidnoidAffinityWorldComponent progress =
                MaidnoidAffinityUtility.Progress;
            if (progress == null)
            {
                return;
            }

            SeenPawns.Clear();
            ActiveMaidnoidBodies.Clear();
            PawnsByThingId.Clear();
            ControllerByMaidnoid.Clear();
            ActiveIdentitiesByController.Clear();

            List<Pawn> candidates =
                PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
            for (int i = 0; i < candidates.Count; i++)
            {
                Pawn pawn = candidates[i];
                if (pawn == null
                    || pawn.Dead
                    || pawn.Destroyed
                    || pawn.Discarded
                    || pawn.health == null
                    || !SeenPawns.Add(pawn))
                {
                    continue;
                }

                PawnsByThingId[pawn.thingIDNumber] = pawn;
            }

            Faction player = Faction.OfPlayer;
            foreach (Pawn maidnoid in SeenPawns)
            {
                if (maidnoid.Faction != player
                    || maidnoid.RaceProps?.IsMechanoid != true
                    || !MaidnoidAffinityProfiles.TryGet(
                        maidnoid,
                        out MaidnoidAffinityProfile profile))
                {
                    continue;
                }

                MaidnoidExclusiveBondRecord bond =
                    progress.GetExclusiveBond(profile);
                if (bond == null
                    || !PawnsByThingId.TryGetValue(
                        bond.ColonistThingId,
                        out Pawn controller)
                    || controller.Faction != player
                    || progress.GetExclusiveStatus(
                        profile,
                        maidnoid,
                        controller) != MaidnoidExclusiveStatus.Active)
                {
                    continue;
                }

                if (!ActiveIdentitiesByController.TryGetValue(
                    controller,
                    out HashSet<string> identities))
                {
                    identities = new HashSet<string>();
                    ActiveIdentitiesByController.Add(controller, identities);
                }

                identities.Add(profile.IdentityKey);
                ActiveMaidnoidBodies.Add(maidnoid);
                ControllerByMaidnoid[maidnoid] = controller;
            }

            foreach (Pawn pawn in SeenPawns)
            {
                int controllerBonds =
                    ActiveIdentitiesByController.TryGetValue(
                        pawn,
                        out HashSet<string> identities)
                        ? identities.Count
                        : 0;
                SyncStage(
                    pawn,
                    controllerDef,
                    ControllerStage(controllerBonds));

                int maidnoidBonds = 0;
                if (ActiveMaidnoidBodies.Contains(pawn)
                    && ControllerByMaidnoid.TryGetValue(
                        pawn,
                        out Pawn controller)
                    && ActiveIdentitiesByController.TryGetValue(
                        controller,
                        out HashSet<string> controllerIdentities))
                {
                    maidnoidBonds = controllerIdentities.Count;
                }

                SyncStage(
                    pawn,
                    maidnoidDef,
                    MaidnoidStage(maidnoidBonds));
            }
        }

        private static int MaidnoidStage(int bonds)
        {
            if (bonds <= 0) return 0;
            return bonds > 10 ? 10 : bonds;
        }

        private static int ControllerStage(int bonds)
        {
            if (bonds >= 12) return 3;
            if (bonds >= 7) return 2;
            if (bonds >= 3) return 1;
            return 0;
        }

        private static void SyncStage(Pawn pawn, HediffDef def, int stage)
        {
            if (pawn?.health == null || def == null) return;

            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (stage <= 0)
            {
                if (existing != null)
                {
                    pawn.health.RemoveHediff(existing);
                }
                return;
            }

            if (existing == null)
            {
                Hediff added = HediffMaker.MakeHediff(def, pawn);
                added.Severity = stage;
                pawn.health.AddHediff(added);
                return;
            }

            if ((int)existing.Severity != stage)
            {
                existing.Severity = stage;
            }
        }
    }

    /// <summary>
    /// 전 맵을 한 번만 조정하도록 GameComponent 하나가 회선망 상태를 소유한다.
    /// </summary>
    public sealed class GameComponent_MaidnoidExclusiveNetwork : GameComponent
    {
        public GameComponent_MaidnoidExclusiveNetwork(Game game)
        {
        }

        public override void StartedNewGame()
        {
            MaidnoidExclusiveNetwork.Refresh(force: true);
        }

        public override void LoadedGame()
        {
            MaidnoidExclusiveNetwork.Refresh(force: true);
        }

        public override void GameComponentTick()
        {
            MaidnoidExclusiveNetwork.Refresh();
        }
    }
}
