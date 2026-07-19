using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // 마스코트 애교 (nuzzle) 시스템
    // ========================================================================
    //
    // 바닐라 너즐(Nuzzle): 동물이 주인에게 다가가 비비기 → +4 무드 (1일)
    // 마스코트 너즐: 바닐라 효과 + 추가로 "CC_Thought_MascotAegyo" 부여
    //
    // 결과: 일반 동물 너즐 = +4, 마스코트 너즐 = +4 + 3 = +7
    // 마스코트가 더 특별한 애완동물임을 체감할 수 있게.
    // ========================================================================

    /// <summary>
    /// 마스코트가 너즐할 때 추가 애교 무드를 부여하는 Harmony 패치.
    /// Pawn_InteractionsTracker.TryInteractWith의 Postfix로 동작.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_InteractionsTracker),
        nameof(Pawn_InteractionsTracker.TryInteractWith))]
    public static class Patch_Nuzzle_MascotAegyo
    {
        public static void Postfix(
            bool __result,
            Pawn_InteractionsTracker __instance,
            Pawn recipient,
            InteractionDef intDef)
        {
            // 인터랙션 실패면 스킵
            if (!__result) return;

            // Nuzzle 인터랙션만 처리
            if (intDef == null || intDef.defName != "Nuzzle") return;

            // initiator(너즐하는 쪽) = InteractionsTracker 소유자
            Pawn initiator = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (initiator == null) return;

            // 마스코트인지 확인
            if (!CozyMascotRegistry.IsMascot(initiator.def)) return;

            // recipient에게 추가 애교 무드 부여
            if (recipient?.needs?.mood?.thoughts?.memories == null) return;

            ThoughtDef aegyo = DefDatabase<ThoughtDef>.GetNamedSilentFail("CC_Thought_MascotNuzzle");
            if (aegyo == null) return;

            Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(aegyo);
            recipient.needs.mood.thoughts.memories.TryGainMemory(thought, initiator);
        }
    }
}
