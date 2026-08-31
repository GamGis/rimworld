using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// permanentEnemyToEveryoneExcept는 실제 우호도 변경은 막지만,
    /// 바닐라의 보상 후보 속성은 permanentEnemy만 확인한다.
    /// 두 MA 적대 세력만 그 보상 후보에서 제외한다.
    /// </summary>
    internal static class MaidnoidHostileFactionGoodwill
    {
        private const string UnicaDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string ShenlongDefName =
            "MaidnoidAdventures_NeoShenlong";

        public static void TryInstall(Harmony harmony)
        {
            MethodInfo target = AccessTools.PropertyGetter(
                typeof(Faction),
                nameof(Faction.CanEverGiveGoodwillRewards));
            MethodInfo postfix = AccessTools.Method(
                typeof(MaidnoidHostileFactionGoodwill),
                nameof(CanEverGiveGoodwillRewardsPostfix));
            MethodInfo giveRewards = AccessTools.Method(
                typeof(QuestGen_Rewards),
                nameof(QuestGen_Rewards.GiveRewards));
            MethodInfo giveRewardsPrefix = AccessTools.Method(
                typeof(MaidnoidHostileFactionGoodwill),
                nameof(GiveRewardsPrefix));
            if (target == null
                || postfix == null
                || giveRewards == null
                || giveRewardsPrefix == null)
            {
                return;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            harmony.Patch(
                giveRewards,
                prefix: new HarmonyMethod(giveRewardsPrefix));
        }

        public static void CanEverGiveGoodwillRewardsPostfix(
            Faction __instance,
            ref bool __result)
        {
            string defName = __instance?.def?.defName;
            if (defName == UnicaDefName || defName == ShenlongDefName)
            {
                __result = false;
            }
        }

        public static void GiveRewardsPrefix(
            ref RewardsGeneratorParams parms,
            Pawn asker)
        {
            Faction giver = parms.giverFaction ?? asker?.Faction;
            if (IsLegacyEnemy(giver))
            {
                parms.giverFaction = giver;
                parms.allowGoodwill = false;
            }
        }

        private static bool IsLegacyEnemy(Faction faction)
        {
            string defName = faction?.def?.defName;
            return defName == UnicaDefName || defName == ShenlongDefName;
        }
    }
}
