using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// SS 상선 연출: 전용 함명 룰팩과 실버테크풍 도착 레터.
    /// 함명은 TradeShip 생성자 postfix로 바꿔 어떤 생성 경로든 적용되고,
    /// 도착 레터는 궤도 상선 인시던트 prefix가 SS 상선일 때만 대체한다.
    /// </summary>
    internal static class SSMerchantFlavor
    {
        public const string TraderDefName = "MaidnoidAdventures_Orbital_SSMerchant";
        public const string NamerDefName = "MaidnoidAdventures_NamerSSMerchant";

        private static TraderKindDef traderDef;
        private static RulePackDef namerDef;

        public static TraderKindDef TraderDef => traderDef
            ?? (traderDef = DefDatabase<TraderKindDef>.GetNamedSilentFail(TraderDefName));

        public static RulePackDef NamerDef => namerDef
            ?? (namerDef = DefDatabase<RulePackDef>.GetNamedSilentFail(NamerDefName));

        public static void TryInstall(Harmony harmony)
        {
            ConstructorInfo shipCtor = AccessTools.Constructor(
                typeof(TradeShip), new[] { typeof(TraderKindDef), typeof(Faction) });
            MethodInfo tryExecute = AccessTools.Method(
                typeof(IncidentWorker_OrbitalTraderArrival), "TryExecuteWorker");
            if (shipCtor == null || tryExecute == null)
            {
                Log.Warning("[MaidnoidAdventures] Orbital trader hooks not found; SS merchant flavor disabled.");
                return;
            }

            harmony.Patch(
                shipCtor,
                postfix: new HarmonyMethod(typeof(SSMerchantFlavor), nameof(TradeShipCtorPostfix)));
            harmony.Patch(
                tryExecute,
                prefix: new HarmonyMethod(typeof(SSMerchantFlavor), nameof(TryExecuteWorkerPrefix)));
        }

        public static void TradeShipCtorPostfix(TradeShip __instance, TraderKindDef def)
        {
            if (def == null || def != TraderDef || NamerDef == null)
            {
                return;
            }

            List<string> extantNames = new List<string>();
            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                extantNames.AddRange(
                    maps[i].passingShipManager.passingShips.Select(ship => ship.name));
            }

            __instance.name = NameGenerator.GenerateName(NamerDef, extantNames);
        }

        // SS 상선이 뽑혔을 때만 바닐라 레터 대신 실버테크풍 레터를 보낸다.
        // 다른 상선이 뽑히면 parms.traderKind만 채워 원본 로직에 넘긴다.
        public static bool TryExecuteWorkerPrefix(
            IncidentWorker_OrbitalTraderArrival __instance,
            IncidentParms parms,
            ref bool __result)
        {
            TraderKindDef ours = TraderDef;
            if (ours == null)
            {
                return true;
            }

            Map map = (Map)parms.target;
            TraderKindDef chosen = parms.traderKind;
            if (chosen == null)
            {
                MethodInfo canSpawn = AccessTools.Method(
                    typeof(IncidentWorker_OrbitalTraderArrival), "CanSpawn");
                if (canSpawn == null)
                {
                    return true;
                }

                if (!DefDatabase<TraderKindDef>.AllDefs
                    .Where(x => (bool)canSpawn.Invoke(__instance, new object[] { map, x }))
                    .TryRandomElementByWeight(t => t.CalculatedCommonality, out chosen))
                {
                    __result = false;
                    return false;
                }

                parms.traderKind = chosen;
            }

            if (chosen != ours)
            {
                return true;
            }

            TradeShip tradeShip = new TradeShip(chosen);
            tradeShip.WasAnnounced = false;
            bool hasPoweredConsole = map.listerBuildings.allBuildingsColonist.Any(
                b => b.def.IsCommsConsole
                    && (b.GetComp<CompPowerTrader>() == null || b.GetComp<CompPowerTrader>().PowerOn));
            if (hasPoweredConsole)
            {
                Find.LetterStack.ReceiveLetter(
                    tradeShip.def.LabelCap,
                    "MaidnoidAdventures_SSMerchantArrival".Translate(tradeShip.name),
                    LetterDefOf.PositiveEvent);
                tradeShip.WasAnnounced = true;
            }

            map.passingShipManager.AddShip(tradeShip);
            tradeShip.GenerateThings();
            __result = true;
            return false;
        }
    }
}
