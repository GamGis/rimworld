using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    // 고백 쿨다운 저장 + 연인 버프(유대 Hediff) 주기적 동기화
    public class MechLovers_GameComponent : GameComponent
    {
        private const int HeartCheckInterval = 600;
        private const int HeartPairCooldownTicks = 60000;

        // "{workerID}_{mechID}" → 만료 틱
        private Dictionary<string, int> cooldowns = new Dictionary<string, int>();
        private Dictionary<string, int> heartCooldowns = new Dictionary<string, int>();
        private bool cerebrexCommunionUnlocked;

        public MechLovers_GameComponent(Game game) { }

        private static string Key(Pawn worker, Pawn mech)
            => worker.thingIDNumber + "_" + mech.thingIDNumber;

        private static string PairKey(Pawn first, Pawn second)
        {
            int a = first.thingIDNumber;
            int b = second.thingIDNumber;
            return a < b ? a + "_" + b : b + "_" + a;
        }

        public bool IsOnCooldown(Pawn worker, Pawn mech, out int remainingTicks)
        {
            remainingTicks = 0;
            if (worker == null || mech == null) return false;
            if (cooldowns.TryGetValue(Key(worker, mech), out int expiry))
            {
                int now = Find.TickManager.TicksGame;
                if (expiry > now) { remainingTicks = expiry - now; return true; }
            }
            return false;
        }

        public void SetCooldown(Pawn worker, Pawn mech, int ticks)
        {
            if (worker == null || mech == null) return;
            cooldowns[Key(worker, mech)] = Find.TickManager.TicksGame + ticks;
        }

        public void EnableCerebrexCommunion()
        {
            cerebrexCommunionUnlocked = true;
            CerebrexReaction.ApplyCommunionToCurrentPartners();
        }

        public void TryApplyCerebrexCommunion(Pawn mech)
        {
            if (!cerebrexCommunionUnlocked)
            {
                return;
            }

            CerebrexReaction.ApplyCommunion(mech);
        }

        public override void GameComponentTick()
        {
            // 결혼식 보조: 메카 약혼자는 메카 ThinkTree에 자발적 Lord 참가 노드가 없어
            // 바닐라 결혼식 Lord에 스스로 들어가지 못한다.
            // Job을 강제로 꽂는 대신, 활성 결혼식 Lord에 메카 약혼자를 직접 등록한다.
            MechWeddingLordJoiner.Tick();

            if (MechLoversMod.MechSocialOn
                && Find.TickManager.TicksGame % HeartCheckInterval == 0)
            {
                TryThrowLoverHearts();
                MechInitiatedSocial.Tick(HeartCheckInterval);
            }

            // ~1000틱마다 연인 버프 동기화 (고백/이별/사망/로드 전부 커버)
            if (Find.TickManager.TicksGame % 1000 != 0) return;
            SyncBonds();

            // 코어를 흡수한 뒤 새로 맺어진 관계나 외부 모드가 추가한 관계도 보정한다.
            // 기존 동기화 주기에만 실행하므로 별도 성능 비용은 거의 없다.
            if (cerebrexCommunionUnlocked)
            {
                CerebrexReaction.ApplyCommunionToCurrentPartners();
            }
        }

        private void TryThrowLoverHearts()
        {
            List<Map> maps = Find.Maps;
            int now = Find.TickManager.TicksGame;

            for (int m = 0; m < maps.Count; m++)
            {
                List<Pawn> pawns = maps[m].mapPawns.PawnsInFaction(Faction.OfPlayer);
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn human = pawns[i];
                    if (human == null || human.Dead || !human.Spawned || !human.RaceProps.Humanlike
                        || human.Drafted || human.relations == null)
                    {
                        continue;
                    }

                    List<DirectPawnRelation> relations = human.relations.DirectRelations;
                    for (int r = 0; r < relations.Count; r++)
                    {
                        DirectPawnRelation relation = relations[r];
                        if (relation.def != MechLoversDefOf.MechLovers_MechLover) continue;

                        Pawn mech = relation.otherPawn;
                        if (mech == null || mech.Dead || !mech.Spawned || mech.Map != human.Map
                            || !mech.RaceProps.IsMechanoid || mech.Drafted)
                        {
                            continue;
                        }

                        if (!human.Position.InHorDistOf(mech.Position, 2.2f)
                            || (!human.pather.Moving && !mech.pather.Moving))
                        {
                            continue;
                        }

                        string key = PairKey(human, mech);
                        if (heartCooldowns.TryGetValue(key, out int expiry) && expiry > now)
                        {
                            continue;
                        }

                        if (!Rand.Chance(0.20f)) continue;

                        FleckMaker.ThrowMetaIcon(human.Position, human.Map, FleckDefOf.Heart);
                        FleckMaker.ThrowMetaIcon(mech.Position, mech.Map, FleckDefOf.Heart);
                        heartCooldowns[key] = now + HeartPairCooldownTicks;
                    }
                }
            }
        }

        private void SyncBonds()
        {
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                List<Pawn> pawns = maps[m].mapPawns.PawnsInFaction(Faction.OfPlayer);
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn p = pawns[i];
                    if (p == null || p.Dead || !p.Spawned || p.health == null) continue;

                    if (p.RaceProps.IsMechanoid)
                    {
                        bool hasLover = MechLoversUtil.CountLovers(p) > 0;
                        SyncHediff(p, MechLoversDefOf.MechLovers_LoverBond_Mech, hasLover, 1);
                    }
                    else if (p.RaceProps.Humanlike)
                    {
                        int n = MechLoversUtil.CountLovers(p); // 메카 연인 수 (최대 3)
                        // 성격 보너스(응석 등) 가산 → severity = 연인 수 + bandwidthBonus 합
                        int sev = n + MechLoversUtil.BandwidthBonusSum(p);
                        SyncHediff(p, MechLoversDefOf.MechLovers_LoverBond_Mechanitor, n > 0, sev);
                    }
                }
            }
        }

        private static void SyncHediff(Pawn p, HediffDef def, bool shouldHave, int severity)
        {
            if (def == null) return;
            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (shouldHave)
            {
                if (h == null)
                {
                    p.health.AddHediff(def);
                    h = p.health.hediffSet.GetFirstHediffOfDef(def);
                }
                if (h != null)
                {
                    int max = (int)def.maxSeverity;
                    int sev = severity < 1 ? 1 : (severity > max ? max : severity);
                    h.Severity = sev;
                }
            }
            else if (h != null)
            {
                p.health.RemoveHediff(h);
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref cooldowns, "mechLoversCooldowns", LookMode.Value, LookMode.Value);
            if (cooldowns == null) cooldowns = new Dictionary<string, int>();
            Scribe_Collections.Look(ref heartCooldowns, "mechLoversHeartCooldowns", LookMode.Value, LookMode.Value);
            if (heartCooldowns == null) heartCooldowns = new Dictionary<string, int>();
            Scribe_Values.Look(ref cerebrexCommunionUnlocked, "cerebrexCommunionUnlocked", false);
        }
    }
}
