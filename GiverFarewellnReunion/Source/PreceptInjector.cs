using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버 재회 의식 Precept 를 플레이어 이데올로기에 주입한다.
    /// 이게 있어야 (특정 meme 없이도) 제단에서 의식을 시작할 수 있다.
    /// 새 게임/로드 시 1회 확인하여 없으면 추가.
    /// </summary>
    public class PreceptInjector : GameComponent
    {
        public PreceptInjector(Game game) { }

        public override void StartedNewGame() => TryInject();
        public override void LoadedGame() => TryInject();

        private static void TryInject()
        {
            Faction player = Faction.OfPlayer;
            if (player?.ideos == null) return;

            // (preceptDefName, behaviorDefName, newBond여부)
            InjectRitual(player, "WB_GiverReunionRitual", "WB_GiverReunionBehavior", false);
            InjectRitual(player, "WB_GiverNewBondRitual", "WB_GiverNewBondBehavior", true);
        }

        private static void InjectRitual(Faction player, string preceptDefName, string behaviorDefName, bool newBond)
        {
            PreceptDef preceptDef = DefDatabase<PreceptDef>.GetNamedSilentFail(preceptDefName);
            if (preceptDef == null) return;
            RitualBehaviorDef behDef = DefDatabase<RitualBehaviorDef>.GetNamedSilentFail(behaviorDefName);

            foreach (Ideo ideo in player.ideos.AllIdeos)
            {
                if (ideo == null) continue;

                try
                {
                    var existing = ideo.PreceptsListForReading.Where(p => p.def == preceptDef).ToList();

                    // 1) 없으면 새로 주입
                    if (existing.Count == 0)
                    {
                        Precept precept = PreceptMaker.MakePrecept(preceptDef);
                        ideo.AddPrecept(precept, init: true);
                        existing = ideo.PreceptsListForReading.Where(p => p.def == preceptDef).ToList();
                    }

                    // 2) 각 의식 precept 처리
                    foreach (Precept p in existing)
                    {
                        if (!(p is Precept_Ritual pr)) continue;

                        // (a) 이데올로기 자동 배경음 끄기 — 우리 음악만 나오게
                        var pim = Traverse.Create(pr).Field("playsIdeoMusic");
                        if (pim.FieldExists()) pim.SetValue(false);
                        else Traverse.Create(pr).Property("playsIdeoMusic").SetValue(false);

                        // (a2) 캐시된 attachable 보상 제거
                        var aoe = Traverse.Create(pr).Field("attachableOutcomeEffect");
                        if (aoe.FieldExists()) aoe.SetValue(null);
                        var gar = Traverse.Create(pr).Field("generatedAttachedReward");
                        if (gar.FieldExists()) gar.SetValue(null);

                        // (b) behavior worker가 정확한 커스텀 타입이 아니면 → 교체
                        System.Type wantType = newBond
                            ? typeof(RitualBehaviorWorker_GiverNewBond)
                            : typeof(RitualBehaviorWorker_GiverReunion);
                        if (pr.behavior != null && pr.behavior.GetType() == wantType) continue; // 이미 최신

                        RitualBehaviorDef d = pr.behavior?.def ?? behDef;
                        if (d == null) continue;

                        RitualBehaviorWorker newWorker = newBond
                            ? (RitualBehaviorWorker)new RitualBehaviorWorker_GiverNewBond(d)
                            : new RitualBehaviorWorker_GiverReunion(d);

                        var trav = Traverse.Create(pr).Field("behavior");
                        if (trav.FieldExists())
                            trav.SetValue(newWorker);
                        else
                            Traverse.Create(pr).Property("behavior").SetValue(newWorker);

                        Log.Message("[GiverFnR] 의식 behavior worker 교체: " + preceptDefName);
                    }
                }
                catch (System.Exception e)
                {
                    Log.Warning($"[GiverFarewellnReunion] 의식 precept 주입/교체 실패({preceptDefName}): {e.Message}");
                }
            }
        }
    }
}
