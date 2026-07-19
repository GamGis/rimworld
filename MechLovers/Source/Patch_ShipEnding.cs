using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MechLovers
{
    // 자체 우주선 엔딩(ShipCountdown) 발진 시, 우주선 근처에 있는 메카 연인을
    // 탑승자와 함께 떠나보낸다. (크라이오 캡슐엔 메카가 못 들어가 빠지는 문제 보완)
    [StaticConstructorOnStartup]
    public static class Patch_ShipEnding
    {
        private const float BoardRadius = 10f;

        static Patch_ShipEnding()
        {
            var m = AccessTools.Method(typeof(ShipCountdown), "CountdownEnded");
            if (m == null) return;
            new Harmony("GG.mechLovers.shipEnding").Patch(m,
                prefix: new HarmonyMethod(typeof(Patch_ShipEnding), nameof(Prefix)));
        }

        // 원본이 캡슐/건물을 파괴하기 전에 실행 → 우주선·메카 위치 파악 가능
        public static void Prefix()
        {
            try { SendMechLovers(); }
            catch (Exception e) { Log.Warning("[MechLovers] ship ending companion failed: " + e); }
        }

        private static void SendMechLovers()
        {
            Building shipRoot = AccessTools.Field(typeof(ShipCountdown), "shipRoot").GetValue(null) as Building;
            if (shipRoot == null || shipRoot.Map == null) return; // 커스텀 발진 문자열 엔딩 등은 제외
            Map map = shipRoot.Map;

            List<Building> ship = ShipUtility.ShipBuildingsAttachedTo(shipRoot).ToList();
            if (ship.NullOrEmpty()) return;

            // 캡슐에 탑승해 떠나는 인간들
            List<Pawn> launchedHumans = new List<Pawn>();
            foreach (Building b in ship)
            {
                Building_CryptosleepCasket casket = b as Building_CryptosleepCasket;
                if (casket != null && casket.HasAnyContents)
                {
                    Pawn p = casket.ContainedThing as Pawn;
                    if (p != null) launchedHumans.Add(p);
                }
            }
            if (launchedHumans.Count == 0) return;

            // 탑승 인간의 메카 연인 중, 플레이어 소속 + 같은 맵 + 우주선 근처
            PawnRelationDef rel = MechLoversDefOf.MechLovers_MechLover;
            HashSet<Pawn> toSend = new HashSet<Pawn>();
            foreach (Pawn human in launchedHumans)
            {
                if (human?.relations == null) continue;
                List<DirectPawnRelation> rels = human.relations.DirectRelations;
                for (int i = 0; i < rels.Count; i++)
                {
                    if (rels[i].def != rel) continue;
                    Pawn mech = rels[i].otherPawn;
                    if (mech == null || mech.Dead || !mech.Spawned || mech.Map != map) continue;
                    if (mech.Faction == null || !mech.Faction.IsPlayer) continue;
                    if (NearShip(mech, ship)) toSend.Add(mech);
                }
            }
            if (toSend.Count == 0) return;

            foreach (Pawn mech in toSend)
            {
                try
                {
                    if (mech.Spawned) mech.DeSpawn(DestroyMode.Vanish);
                    if (!mech.Destroyed)
                        Find.WorldPawns.PassToWorld(mech, PawnDiscardDecideMode.Discard);
                }
                catch { }
            }

            Find.LetterStack.ReceiveLetter(
                "MechLovers_ShipEnding_Label".Translate(),
                "MechLovers_ShipEnding_Text".Translate(toSend.Count),
                LetterDefOf.PositiveEvent);
        }

        private static bool NearShip(Pawn mech, List<Building> ship)
        {
            IntVec3 pos = mech.Position;
            for (int i = 0; i < ship.Count; i++)
            {
                Building b = ship[i];
                if (b != null && b.Spawned && pos.InHorDistOf(b.Position, BoardRadius))
                    return true;
            }
            return false;
        }
    }
}
