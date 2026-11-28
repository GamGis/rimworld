using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechLovers
{
    /// <summary>
    /// Shared safe helpers for mechanoid social-card opinion support.
    /// Never calls vanilla social ThoughtWorkers with a mechanoid as the other pawn.
    /// </summary>
    public static class MechSocialOpinionUtil
    {
        public static bool IsMechPair(Pawn a, Pawn b)
        {
            if (a == null || b == null || a == b) return false;
            if (a.RaceProps == null || b.RaceProps == null) return false;
            return a.RaceProps.IsMechanoid || b.RaceProps.IsMechanoid;
        }

        public static bool HasMechLoverRelation(Pawn a, Pawn b)
        {
            return HasDirectRelationEither(MechLoversDefOf.MechLovers_MechLover, a, b);
        }

        public static bool HasAnyMechRomanceRelation(Pawn a, Pawn b)
        {
            return HasDirectRelationEither(MechLoversDefOf.MechLovers_MechLover, a, b)
                   || HasDirectRelationEither(PawnRelationDefOf.Fiance, a, b)
                   || HasDirectRelationEither(PawnRelationDefOf.Spouse, a, b)
                   || HasDirectRelationEither(MechLoversDefOf.MechLovers_MechSpouse, a, b);
        }

        public static bool HasDirectRelationEither(PawnRelationDef def, Pawn a, Pawn b)
        {
            if (def == null || a?.relations == null || b?.relations == null) return false;
            return a.relations.DirectRelationExists(def, b) || b.relations.DirectRelationExists(def, a);
        }

        public static bool ShouldHandleOpinionPair(Pawn viewer, Pawn target)
        {
            if (!IsMechPair(viewer, target)) return false;
            if (viewer.Dead || target.Dead) return false;

            // Do not make wild/hostile unrelated mechanoids participate in the social-card patch.
            // The mod's relationships are intended for player-owned mechanoid bonds.
            Pawn mech = viewer.RaceProps.IsMechanoid ? viewer : target;
            if (mech.Faction == null || !mech.Faction.IsPlayer) return false;

            return HasAnyMechRomanceRelation(viewer, target) || IsColonistViewingMech(viewer, target);
        }

        // Before any romance, only the colonist's view of a player mech grows from chats.
        // The mech's own opinion stays at vanilla 0 on purpose: RandomSelectionWeight and
        // RomanceEligiblePair stop vanilla romance at the target's opinion, and past those gates
        // they read recipient.story, which mechs do not have.
        private static bool IsColonistViewingMech(Pawn viewer, Pawn target)
        {
            if (!MechLoversMod.MechSocialOn) return false;
            if (viewer.RaceProps.IsMechanoid || !viewer.RaceProps.Humanlike) return false;

            // A humanlike mech already gets the full vanilla opinion.
            if (target.RaceProps.Humanlike) return false;

            return viewer.Faction != null && viewer.Faction.IsPlayer;
        }

        public static int ComputeSafeOpinion(Pawn viewer, Pawn target)
        {
            if (viewer == null || target == null || viewer == target) return 0;

            float opinion = 0f;

            // Direct relation offsets are safe for mechanoids.
            AddDirectRelationOffsets(viewer, target, ref opinion);

            // Safe social memories only. Do not call TotalOpinionOffset(target), because that
            // also runs situational ThoughtWorkers and some vanilla workers throw on mechanoids.
            AddMemoryOpinionOffsets(viewer, target, ref opinion);

            // ML-only pair compatibility. This intentionally does not touch vanilla CompatibilityWith.
            opinion += MechLoversCompatibilityUtil.GetOpinionOffset(viewer, target);

            // If both are normal non-mech humanlikes, vanilla already handles them.
            // For mech pairs we intentionally do NOT call TotalOpinionOffset(target),
            // because vanilla social thought workers can throw on mechanoid targets.

            ApplyOpinionFactors(viewer, ref opinion);

            if (GenHostility.HostileTo(viewer, target) && opinion > 0f)
            {
                opinion = 0f;
            }

            return Mathf.Clamp(Mathf.RoundToInt(opinion), -100, 100);
        }

        private static void AddDirectRelationOffsets(Pawn viewer, Pawn target, ref float opinion)
        {
            AddFromTracker(viewer, target, ref opinion);

            // Some custom relations are stored only on one side. For MechLovers' symmetric bond,
            // read the reverse side too so mech -> human and human -> mech display consistently.
            AddFromTracker(target, viewer, ref opinion);
        }

        private static void AddFromTracker(Pawn owner, Pawn other, ref float opinion)
        {
            List<DirectPawnRelation> rels = owner?.relations?.DirectRelations;
            if (rels == null) return;

            for (int i = 0; i < rels.Count; i++)
            {
                DirectPawnRelation relation = rels[i];
                if (relation?.def == null || relation.otherPawn != other) continue;
                opinion += relation.def.opinionOffset;
            }
        }

        private static readonly Dictionary<Type, MethodInfo> MemoryOpinionOffsetMethodCache = new Dictionary<Type, MethodInfo>();
        private static readonly Dictionary<Type, FieldInfo> MemoryOtherPawnFieldCache = new Dictionary<Type, FieldInfo>();

        private static void AddMemoryOpinionOffsets(Pawn viewer, Pawn target, ref float opinion)
        {
            List<Thought_Memory> memories = viewer?.needs?.mood?.thoughts?.memories?.Memories;
            if (memories == null) return;

            for (int i = 0; i < memories.Count; i++)
            {
                Thought_Memory memory = memories[i];
                if (memory == null) continue;
                if (GetMemoryOtherPawn(memory) != target) continue;

                opinion += GetMemoryOpinionOffset(memory);
            }
        }

        private static Pawn GetMemoryOtherPawn(Thought_Memory memory)
        {
            if (memory == null) return null;

            Type type = memory.GetType();
            FieldInfo field;
            if (!MemoryOtherPawnFieldCache.TryGetValue(type, out field))
            {
                field = AccessTools.Field(type, "otherPawn") ?? AccessTools.Field(typeof(Thought_Memory), "otherPawn");
                MemoryOtherPawnFieldCache[type] = field;
            }

            try
            {
                return field?.GetValue(memory) as Pawn;
            }
            catch
            {
                return null;
            }
        }

        private static float GetMemoryOpinionOffset(Thought_Memory memory)
        {
            if (memory == null) return 0f;

            Type type = memory.GetType();
            MethodInfo method;
            if (!MemoryOpinionOffsetMethodCache.TryGetValue(type, out method))
            {
                method = AccessTools.Method(type, "OpinionOffset", Type.EmptyTypes);
                MemoryOpinionOffsetMethodCache[type] = method;
            }

            if (method == null) return 0f;

            try
            {
                object value = method.Invoke(memory, null);
                if (value is int intValue) return intValue;
                if (value is float floatValue) return floatValue;
            }
            catch { }

            return 0f;
        }

        private static void ApplyOpinionFactors(Pawn pawn, ref float opinion)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null) return;

            for (int i = 0; i < hediffs.Count; i++)
            {
                HediffStage stage = hediffs[i]?.CurStage;
                if (stage != null)
                {
                    opinion *= stage.opinionOfOthersFactor;
                }
            }
        }
    }


    /// <summary>
    /// MechLovers-only compatibility score.
    /// Do not patch or reuse vanilla Pawn_RelationsTracker.CompatibilityWith for mechanoids;
    /// vanilla romance code may treat non-zero compatibility as permission to run human romance logic.
    /// </summary>
    public static class MechLoversCompatibilityUtil
    {
        public static int GetCompatibilityPercent(Pawn a, Pawn b)
        {
            Pawn human;
            Pawn mech;
            if (!TrySplitHumanAndMech(a, b, out human, out mech)) return 0;

            float score = StablePairBaseScore(human, mech); // pair-specific randomness, 30~70

            // Overseer / close-control relationship. This makes a mechanitor's own mech feel more naturally bonded.
            try
            {
                if (mech.GetOverseer() == human)
                    score += 10f;
            }
            catch { }

            // Existing relationship stages. These are ML-only and do not touch vanilla romance compatibility.
            if (MechSocialOpinionUtil.HasDirectRelationEither(MechLoversDefOf.MechLovers_MechSpouse, human, mech) ||
                MechSocialOpinionUtil.HasDirectRelationEither(PawnRelationDefOf.Spouse, human, mech))
                score += 25f;
            else if (MechSocialOpinionUtil.HasDirectRelationEither(PawnRelationDefOf.Fiance, human, mech))
                score += 20f;
            else if (MechSocialOpinionUtil.HasMechLoverRelation(human, mech))
                score += 15f;

            if (HasHediff(human, MechLoversDefOf.MechLovers_WeddingRing) ||
                HasHediff(mech, MechLoversDefOf.MechLovers_WeddingRing_Mech))
                score += 5f;

            ApplyPersonalityTraitCompatibility(human, mech, ref score);

            return Mathf.Clamp(Mathf.RoundToInt(score), 0, 100);
        }

        public static float GetOpinionOffset(Pawn viewer, Pawn target)
        {
            Pawn human;
            Pawn mech;
            if (!TrySplitHumanAndMech(viewer, target, out human, out mech)) return 0f;

            int compatibility = GetCompatibilityPercent(human, mech);

            // Convert 0~100 compatibility into a small opinion modifier.
            // 50 = neutral, each 10 points = +/-3 opinion, clamped to +/-15.
            return Mathf.Clamp((compatibility - 50f) * 0.3f, -15f, 15f);
        }

        public static PersonalityDef GetMechPersonality(Pawn a, Pawn b)
        {
            Pawn human;
            Pawn mech;
            if (!TrySplitHumanAndMech(a, b, out human, out mech)) return null;
            try
            {
                return mech.TryGetComp<Comp_MechPersonality>()?.Personality;
            }
            catch
            {
                return null;
            }
        }

        public static Pawn GetMech(Pawn a, Pawn b)
        {
            Pawn human;
            Pawn mech;
            return TrySplitHumanAndMech(a, b, out human, out mech) ? mech : null;
        }

        public static Pawn GetHuman(Pawn a, Pawn b)
        {
            Pawn human;
            Pawn mech;
            return TrySplitHumanAndMech(a, b, out human, out mech) ? human : null;
        }

        private static bool TrySplitHumanAndMech(Pawn a, Pawn b, out Pawn human, out Pawn mech)
        {
            human = null;
            mech = null;
            if (a == null || b == null || a == b) return false;
            if (a.RaceProps == null || b.RaceProps == null) return false;

            if (a.RaceProps.Humanlike && b.RaceProps.IsMechanoid)
            {
                human = a;
                mech = b;
                return true;
            }

            if (b.RaceProps.Humanlike && a.RaceProps.IsMechanoid)
            {
                human = b;
                mech = a;
                return true;
            }

            return false;
        }

        private static float StablePairBaseScore(Pawn human, Pawn mech)
        {
            int a = human.thingIDNumber;
            int b = mech.thingIDNumber;
            if (a > b)
            {
                int t = a;
                a = b;
                b = t;
            }

            uint hash = 2166136261u;
            hash = (hash ^ (uint)a) * 16777619u;
            hash = (hash ^ (uint)b) * 16777619u;
            hash = (hash ^ 0x4D4C434Du) * 16777619u; // ML compatibility salt

            float normalized = (hash & 0xFFFFFF) / 16777215f;
            return 30f + normalized * 40f; // 30~70. Strong modifiers can still push it lower/higher.
        }

        private static void ApplyPersonalityTraitCompatibility(Pawn human, Pawn mech, ref float score)
        {
            PersonalityDef personality = GetMechPersonality(human, mech);
            if (personality == null || human?.story?.traits == null) return;

            string defName = personality.defName;

            if (defName == "MechLovers_Personality_Loyal")
            {
                if (HasTrait(human, "Kind")) score += 6f;
                if (HasTrait(human, "Psychopath")) score -= 4f;
            }
            else if (defName == "MechLovers_Personality_Prim")
            {
                if (HasTrait(human, "Abrasive")) score += 6f;
                if (HasTrait(human, "Kind")) score -= 3f;
            }
            else if (defName == "MechLovers_Personality_Clingy")
            {
                if (HasTrait(human, "Kind")) score += 8f;
                if (HasTrait(human, "Psychopath")) score -= 6f;
            }
            else if (defName == "MechLovers_Personality_Elegant")
            {
                if (HasTrait(human, "Jealous")) score += 4f;
                if (HasTrait(human, "Abrasive")) score -= 4f;
            }
            else if (defName == "MechLovers_Personality_Kind")
            {
                if (HasTrait(human, "Kind")) score += 8f;
                if (HasTrait(human, "Bloodlust")) score -= 3f;
            }
            else if (defName == "MechLovers_Personality_Diligent")
            {
                if (HasTrait(human, "Industrious") || HasTrait(human, "HardWorker")) score += 7f;
                if (HasTrait(human, "Lazy") || HasTrait(human, "Slothful")) score -= 6f;
            }
            else if (defName == "MechLovers_Personality_Clumsy")
            {
                if (HasTrait(human, "Kind")) score += 5f;
                if (HasTrait(human, "Nervous") || HasTrait(human, "VeryNeurotic")) score -= 3f;
            }
        }

        private static bool HasTrait(Pawn pawn, string traitDefName)
        {
            if (pawn?.story?.traits == null) return false;
            TraitDef def = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
            return def != null && pawn.story.traits.HasTrait(def);
        }

        private static bool HasHediff(Pawn pawn, HediffDef def)
        {
            if (pawn?.health?.hediffSet == null || def == null) return false;
            return pawn.health.hediffSet.GetFirstHediffOfDef(def) != null;
        }
    }

    public static class Patch_DrawMyOpinion_Mech
    {
        // SocialCardUtility.DrawMyOpinion(CachedSocialTabEntry entry, Rect rect, Pawn selPawnForSocialInfo)
        // The first parameter is a private nested type, so receive it as object.
        public static bool Prefix(object __0, Rect __1, Pawn __2)
        {
            Pawn otherPawn = Patch_SocialCardMechOpinion.GetOtherPawn(__0);
            return Patch_SocialCardMechOpinion.DrawIfMechPair(__1, __2, otherPawn, parenthesized: false);
        }
    }

    public static class Patch_DrawHisOpinion_Mech
    {
        // SocialCardUtility.DrawHisOpinion(CachedSocialTabEntry entry, Rect rect, Pawn selPawnForSocialInfo)
        // The first parameter is a private nested type, so receive it as object.
        public static bool Prefix(object __0, Rect __1, Pawn __2)
        {
            Pawn otherPawn = Patch_SocialCardMechOpinion.GetOtherPawn(__0);
            return Patch_SocialCardMechOpinion.DrawIfMechPair(__1, otherPawn, __2, parenthesized: true);
        }
    }

    public static class Patch_SocialCardMechOpinion
    {
        private static readonly Dictionary<Type, FieldInfo> OtherPawnFieldCache = new Dictionary<Type, FieldInfo>();

        public static Pawn GetOtherPawn(object entry)
        {
            if (entry == null) return null;
            if (entry is Pawn pawn) return pawn;

            Type type = entry.GetType();
            FieldInfo field;
            if (!OtherPawnFieldCache.TryGetValue(type, out field))
            {
                field = AccessTools.Field(type, "otherPawn") ?? AccessTools.Field(type, "pawn");
                OtherPawnFieldCache[type] = field;
            }

            try
            {
                return field?.GetValue(entry) as Pawn;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Returns true to let vanilla draw, false when this patch handled drawing.
        /// </summary>
        /// <param name="parenthesized">
        /// 바닐라는 두 칸을 다르게 그린다 (IL 확인):
        ///   DrawMyOpinion  → "+40"     (내가 상대를 보는 의견)
        ///   DrawHisOpinion → "(+40)"   (상대가 나를 보는 의견 — 괄호)
        /// 이 비대칭을 지키지 않으면 메카 줄만 다른 줄들과 서식이 달라 어색해진다.
        /// </param>
        public static bool DrawIfMechPair(Rect rect, Pawn viewer, Pawn target, bool parenthesized)
        {
            if (!MechSocialOpinionUtil.ShouldHandleOpinionPair(viewer, target))
            {
                return true;
            }

            int opinion = MechSocialOpinionUtil.ComputeSafeOpinion(viewer, target);
            DrawOpinionNumber(rect, opinion, parenthesized, viewer, target);
            return false;
        }

        // 바닐라의 색상 함수를 그대로 쓴다 (private static → 리플렉션).
        // 직접 색을 정하면 다른 줄들과 미묘하게 달라 보인다.
        private static readonly MethodInfo MI_OpinionLabelColor =
            AccessTools.Method(typeof(SocialCardUtility), "OpinionLabelColor");

        private static void DrawOpinionNumber(Rect rect, int opinion, bool parenthesized, Pawn viewer, Pawn target)
        {
            TextAnchor oldAnchor = Text.Anchor;
            Color oldColor = GUI.color;
            try
            {
                Text.Anchor = TextAnchor.MiddleCenter;

                // 바닐라와 동일한 색
                if (MI_OpinionLabelColor != null)
                {
                    try
                    {
                        object c = MI_OpinionLabelColor.Invoke(null, new object[] { opinion });
                        if (c is Color col) GUI.color = col;
                    }
                    catch { }
                }

                string text = opinion.ToStringWithSign();
                if (parenthesized) text = "(" + text + ")";   // 바닐라 DrawHisOpinion 과 동일

                Widgets.Label(rect, text);
                TooltipHandler.TipRegion(rect, BuildOpinionTooltip(opinion, viewer, target));
            }
            finally
            {
                Text.Anchor = oldAnchor;
                GUI.color = oldColor;
            }
        }

        private static string BuildOpinionTooltip(int opinion, Pawn viewer, Pawn target)
        {
            // 바닐라에 "Opinion" 키는 없다. OpinionOf, Opinions 뿐이라
            // 한국어에서 영문 그대로 노출되고 있었다. 우리 키로 바꾼다.
            string tip = "MechLovers_OpinionLabel".Translate()
                + ": " + opinion.ToStringWithSign();

            if (MechSocialOpinionUtil.IsMechPair(viewer, target))
            {
                int compatibility = MechLoversCompatibilityUtil.GetCompatibilityPercent(viewer, target);
                tip += "\n" + "MechLovers_MechCompatibility".Translate() + ": " + compatibility + "%";

                PersonalityDef personality = MechLoversCompatibilityUtil.GetMechPersonality(viewer, target);
                if (personality != null)
                {
                    tip += "\n" + "MechLovers_PersonalityLabel".Translate() + ": " + personality.LabelCap;
                }

                Pawn mech = MechLoversCompatibilityUtil.GetMech(viewer, target);
                Pawn overseer = null;
                try { overseer = mech?.GetOverseer(); }
                catch { }
                if (overseer != null)
                {
                    tip += "\n" + "MechLovers_Overseer".Translate() + ": " + overseer.LabelShortCap;
                }
            }

            return tip;
        }

    }
}
