using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Keeps recall-mission echoes from feeding the Magna Fortress score.
    /// </summary>
    ///
    /// [무엇을 막는가]
    ///   원작 `Steelmorgan.dll` 은 아래처럼 적대 메카노이드 처치를 전역으로 잡는다.
    ///
    ///     [HarmonyPatch(typeof(Pawn), "Kill")]
    ///     public static void Postfix(Pawn __instance)
    ///     {
    ///         if (__instance.RaceProps.IsMechanoid && !__instance.IsColonyMech
    ///             && (__instance.Faction == null
    ///                 || __instance.Faction.HostileTo(Faction.OfPlayer)))
    ///             ...MorganGameComponent.AddMechScore(__instance);
    ///     }
    ///
    ///   조건이 "적대 메카노이드" 하나뿐이므로 회상 맵의 환영도 전부 걸린다.
    ///   고스트 마그나만의 문제가 아니라 환영 셴롱 기체 전부가 점수를 올린다.
    ///
    /// [왜 MechScores 에 0 을 넣지 않는가]
    ///   그 사전은 defName 으로만 조회한다. `Mech_Magna` 에 0 을 넣으면
    ///   **진짜 적대 마그나를 잡아도 0** 이 되어 원작 동작을 훼손한다.
    ///   표식 헤디프로 거르면 우리 환영만 정확히 빠진다.
    ///
    /// [왜 막는 것이 옳은가]
    ///   우리 원칙은 "MA 는 점수를 직접 지급·소모하지 않고 원작 킬 점수만 그대로 둔다" 이다.
    ///   환영은 우리가 만들어 낸 대상이므로, 그것으로 점수가 오르면 우리가 지급한 것과 같다.
    ///   억제해야 "그대로 둔다" 가 성립한다.
    ///
    /// [원작이 없거나 경로가 바뀌면]
    ///   조용히 아무 일도 하지 않는다. 그때는 점수가 오를 뿐 크래시하지 않는다.
    internal static class Patch_MorganScoreEchoSuppress
    {
        private const string ComponentTypeName =
            "proj.morgan.MorganGameComponent";
        private const string MethodName = "AddMechScore";

        public static void TryInstall(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            Type component = GenTypes.GetTypeInAnyAssembly(ComponentTypeName);
            if (component == null)
            {
                // 마그나 포트리스를 안 쓰는 사용자다. 정상이다.
                return;
            }

            MethodInfo target;
            try
            {
                target = component.GetMethod(
                    MethodName,
                    BindingFlags.Public | BindingFlags.Instance,
                    null,
                    new[] { typeof(Pawn) },
                    null);
            }
            catch (Exception)
            {
                target = null;
            }

            if (target == null)
            {
                Log.Message(
                    "[MaidnoidAdventures] 마그나 포트리스는 있으나 "
                    + ComponentTypeName + "." + MethodName
                    + " 경로가 달라 회상 환영 처치가 원작 점수에 반영될 수 있다.");
                return;
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(
                    AccessTools.Method(
                        typeof(Patch_MorganScoreEchoSuppress),
                        nameof(AddMechScorePrefix))));
        }

        private static bool AddMechScorePrefix(Pawn pawn)
        {
            return !MaidnoidRecallEcho.IsEcho(pawn);
        }
    }
}
