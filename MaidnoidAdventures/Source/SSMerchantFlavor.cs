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
    /// 함명은 TradeShip 생성자 postfix로 어떤 생성 경로든 적용된다.
    /// 레터는 모든 상선 도착 경로(바닐라 인시던트, 궤도 무역 기둥 등 서드파티 호출)가
    /// 반드시 거치는 PassingShipManager.AddShip postfix에서, 방금 전송된
    /// 바닐라 형식 레터를 걷어내고 전용 레터로 교체한다.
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
            MethodInfo addShip = AccessTools.Method(
                typeof(PassingShipManager), nameof(PassingShipManager.AddShip));
            if (shipCtor == null || addShip == null)
            {
                Log.Warning("[MaidnoidAdventures] Orbital trader hooks not found; SS merchant flavor disabled.");
                return;
            }

            harmony.Patch(
                shipCtor,
                postfix: new HarmonyMethod(typeof(SSMerchantFlavor), nameof(TradeShipCtorPostfix)));
            harmony.Patch(
                addShip,
                postfix: new HarmonyMethod(typeof(SSMerchantFlavor), nameof(AddShipPostfix)));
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

        public static void AddShipPostfix(PassingShipManager __instance, PassingShip vis)
        {
            TradeShip tradeShip = vis as TradeShip;
            if (tradeShip == null || tradeShip.def != TraderDef)
            {
                return;
            }

            bool removedVanillaLetter = TryRemoveVanillaArrivalLetter(tradeShip);

            // 바닐라와 같은 조건 유지: 전원 들어온 통신 콘솔이 있어야 알림을 보낸다.
            Map map = __instance.map;
            bool hasPoweredConsole = map != null && map.listerBuildings.allBuildingsColonist.Any(
                b => b.def.IsCommsConsole
                    && (b.GetComp<CompPowerTrader>() == null || b.GetComp<CompPowerTrader>().PowerOn));
            if (!hasPoweredConsole && !removedVanillaLetter)
            {
                return;
            }

            Find.LetterStack.ReceiveLetter(
                tradeShip.def.LabelCap,
                "MaidnoidAdventures_SSMerchantArrival".Translate(tradeShip.name),
                LetterDefOf.PositiveEvent);
            tradeShip.WasAnnounced = true;
        }

        // 방금 다른 코드가 보낸 이 상선의 도착 레터(함명이 본문에 포함된 것)를 제거한다.
        private static bool TryRemoveVanillaArrivalLetter(TradeShip tradeShip)
        {
            if (tradeShip.name.NullOrEmpty() || Find.LetterStack == null)
            {
                return false;
            }

            List<Letter> letters = Find.LetterStack.LettersListForReading;
            for (int i = letters.Count - 1; i >= 0; i--)
            {
                ChoiceLetter letter = letters[i] as ChoiceLetter;
                if (letter == null)
                {
                    continue;
                }

                string text = letter.Text.ToString();
                if (!text.NullOrEmpty() && text.Contains(tradeShip.name))
                {
                    Find.LetterStack.RemoveLetter(letter);
                    return true;
                }
            }

            return false;
        }
    }
}
