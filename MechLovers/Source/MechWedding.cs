using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    // ============================================================
    // 메카와의 결혼식
    //
    // 절충안:
    //   - 바닐라 Fiance 관계는 결혼식 Gathering/Lord/하객 흐름을 여는 임시 티켓으로 사용한다.
    //   - 바닐라 Spouse는 결혼 완료 직후 MechLovers_MechSpouse로 교체한다.
    //   - 메카 mood/ownership 접근은 스킵해 NullRef를 피한다.
    // ============================================================
    public static class MechWeddingUtil
    {
        public static bool IsMech(Pawn p)
        {
            return p != null && p.RaceProps != null && p.RaceProps.IsMechanoid;
        }

        public static bool TrySplitHumanAndMech(Pawn a, Pawn b, out Pawn human, out Pawn mech)
        {
            human = null;
            mech = null;
            if (a == null || b == null || a == b) return false;
            if (a.RaceProps == null || b.RaceProps == null) return false;

            if (a.RaceProps.Humanlike && !a.RaceProps.IsMechanoid && b.RaceProps.IsMechanoid)
            {
                human = a;
                mech = b;
                return true;
            }

            if (b.RaceProps.Humanlike && !b.RaceProps.IsMechanoid && a.RaceProps.IsMechanoid)
            {
                human = b;
                mech = a;
                return true;
            }

            return false;
        }

        public static AcceptanceReport CanEngage(Pawn human, Pawn mech)
        {
            if (human == null || mech == null) return false;
            if (human.relations == null || mech.relations == null) return false;
            if (human.RaceProps == null || mech.RaceProps == null) return false;
            if (!human.RaceProps.Humanlike || human.RaceProps.IsMechanoid) return false;
            if (!mech.RaceProps.IsMechanoid) return false;
            if (mech.Faction == null || !mech.Faction.IsPlayer) return false;
            if (human.Dead || human.Destroyed || mech.Dead || mech.Destroyed) return false;

            if (!MechSocialOpinionUtil.HasMechLoverRelation(human, mech))
                return new AcceptanceReport("MechLovers_Engage_NotLovers".Translate());

            if (!HasRing(human, MechLoversDefOf.MechLovers_WeddingRing) ||
                !HasRing(mech, MechLoversDefOf.MechLovers_WeddingRing_Mech))
                return new AcceptanceReport("MechLovers_Engage_NeedRing".Translate());

            if (HasRelationEither(PawnRelationDefOf.Fiance, human, mech))
                return new AcceptanceReport("MechLovers_Engage_AlreadyEngaged".Translate());

            if (HasRelationEither(PawnRelationDefOf.Spouse, human, mech) ||
                HasRelationEither(MechLoversDefOf.MechLovers_MechSpouse, human, mech))
                return new AcceptanceReport("MechLovers_Engage_AlreadyMarried".Translate());

            // 다른 약혼자/배우자가 있어도 막지 않는다. 바닐라도 복수 약혼·결혼 자체는 허용하고,
            // 이념 계율(GotMarried_SpouseCount_*)로만 제한한다
            // — InteractionWorker_MarriageProposal.RandomSelectionWeight와 동일한 판정을 쓴다.
            // 이념이 없으면 DoerWillingToDo가 항상 true라 제한이 걸리지 않는다.
            // 메카는 Ideo가 없으므로 사람 쪽만 확인한다.
            if (!new HistoryEvent(human.GetHistoryEventForSpouseAndFianceCountPlusOne(),
                    human.Named(HistoryEventArgsNames.Doer)).DoerWillingToDo())
                return new AcceptanceReport("IdeoligionForbids".Translate());

            return true;
        }

        public static bool IsEngagedOrMarried(Pawn a, Pawn b)
        {
            return HasRelationEither(PawnRelationDefOf.Fiance, a, b)
                   || HasRelationEither(PawnRelationDefOf.Spouse, a, b)
                   || HasRelationEither(MechLoversDefOf.MechLovers_MechSpouse, a, b);
        }

        private static bool HasRing(Pawn p, HediffDef ringDef)
        {
            if (p?.health?.hediffSet == null || ringDef == null) return false;
            return p.health.hediffSet.GetFirstHediffOfDef(ringDef) != null;
        }

        private static bool HasRelationEither(PawnRelationDef def, Pawn a, Pawn b)
        {
            if (def == null || a?.relations == null || b?.relations == null) return false;
            return a.relations.DirectRelationExists(def, b) || b.relations.DirectRelationExists(def, a);
        }

        public static void Engage(Pawn human, Pawn mech)
        {
            AcceptanceReport report = CanEngage(human, mech);
            if (!report.Accepted)
            {
                if (!report.Reason.NullOrEmpty())
                    Messages.Message(report.Reason, new LookTargets(human, mech), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            human.relations.AddDirectRelation(PawnRelationDefOf.Fiance, mech);

            // MechLovers_MechLover는 유지한다. 보호/사망/호감 시스템의 기반 관계로 계속 쓰이고,
            // 결혼식 완료 후 최종 배우자 표시는 MechLovers_MechSpouse가 담당한다.
            Find.LetterStack.ReceiveLetter(
                "MechLovers_Engaged_Label".Translate(mech.LabelShort),
                "MechLovers_Engaged_Text".Translate(human.LabelShort, mech.LabelShort),
                LetterDefOf.PositiveEvent,
                new LookTargets(human, mech));
        }
    }

    public static class Patch_AddNewlyMarriedThoughts
    {
        // MarriageCeremonyUtility.AddNewlyMarriedThoughts(Pawn pawn, Pawn otherPawn)
        // 메카 포함 결혼은 바닐라 newly married thought를 스킵하고 사람 쪽에 ML 전용 기억만 준다.
        public static bool Prefix(Pawn __0, Pawn __1)
        {
            Pawn human;
            Pawn mech;
            if (MechWeddingUtil.TrySplitHumanAndMech(__0, __1, out human, out mech))
            {
                if (__0 == human)
                {
                    try
                    {
                        human.needs?.mood?.thoughts?.memories?.TryGainMemory(MechLoversDefOf.MechLovers_MarriedMech, mech);
                    }
                    catch
                    {
                        human.needs?.mood?.thoughts?.memories?.TryGainMemory(MechLoversDefOf.MechLovers_MarriedMech);
                    }
                }
                return false;
            }

            // 다른 모드가 mood 없는 pawn을 결혼식에 끼우는 경우도 방어한다.
            return __0?.needs?.mood?.thoughts?.memories != null;
        }
    }

    public static class Patch_Married_MechSpouse
    {
        // MarriageCeremonyUtility.Married(Pawn first, Pawn second)
        // 바닐라 결혼식 연출은 쓰되, 최종 Spouse 관계는 ML 전용 관계로 갈아끼운다.
        public static void Postfix(Pawn __0, Pawn __1)
        {
            Pawn human;
            Pawn mech;
            if (!MechWeddingUtil.TrySplitHumanAndMech(__0, __1, out human, out mech)) return;
            if (human?.relations == null) return;
            if (mech.relations == null) mech.relations = new Pawn_RelationsTracker(mech);

            RemoveRelationBoth(PawnRelationDefOf.Spouse, human, mech);
            RemoveRelationBoth(PawnRelationDefOf.Fiance, human, mech);

            bool addedMechSpouse = false;
            if (MechLoversDefOf.MechLovers_MechSpouse != null &&
                !MechSocialOpinionUtil.HasDirectRelationEither(MechLoversDefOf.MechLovers_MechSpouse, human, mech))
            {
                human.relations.AddDirectRelation(MechLoversDefOf.MechLovers_MechSpouse, mech);
                addedMechSpouse = true;
            }

            // Mark the vanilla marriage Lord as completed and remember the pair.
            // Without this, the ceremony can finish successfully through Married(), but the
            // joinable Lord may still clean itself up as "called off" after we replace
            // vanilla Spouse with MechSpouse.
            MechWeddingCompletionTracker.MarkCompleted(human, mech);

            if (addedMechSpouse)
            {
                Find.LetterStack.ReceiveLetter(
                    "MechLovers_Married_Label".Translate(),
                    "MechLovers_Married_Text".Translate(human.LabelShort, mech.LabelShort),
                    LetterDefOf.PositiveEvent,
                    new LookTargets(human, mech));
            }
        }

        private static void RemoveRelationBoth(PawnRelationDef def, Pawn a, Pawn b)
        {
            if (def == null || a == null || b == null) return;
            // 직접 관계는 한쪽에만 있다. RemoveDirectRelation은 없는 쪽에서 경고를 남기므로
            // 조용히 실패하는 TryRemoveDirectRelation을 쓴다.
            try { a.relations?.TryRemoveDirectRelation(def, b); } catch { }
            try { b.relations?.TryRemoveDirectRelation(def, a); } catch { }
        }
    }

    public static class Patch_WillSoonHaveBasicNeed
    {
        // PawnUtility.WillSoonHaveBasicNeed(Pawn p, float thresholdOffset)
        public static void Postfix(Pawn __0, ref bool __result)
        {
            if (__result && MechWeddingUtil.IsMech(__0))
                __result = false;
        }
    }

    public static class Patch_TryToShareBed
    {
        // LovePartnerRelationUtility.TryToShareBed(Pawn first, Pawn second)
        // 메카는 잠들지 않으며 ownership이 없을 수 있으므로 침대 공유 시도 자체를 스킵한다.
        public static bool Prefix(Pawn __0, Pawn __1)
        {
            if (MechWeddingUtil.IsMech(__0) || MechWeddingUtil.IsMech(__1))
                return false;
            return true;
        }
    }

    public static class Patch_MechFianceAwake
    {
        // RestUtility.Awake(Pawn p)
        // 바닐라 결혼식 준비 조건은 약혼자가 Awake()여야 한다.
        // 메카는 rest need가 없어서 정상 상태여도 Awake()가 false로 나올 수 있으므로,
        // 사람과 약혼한 플레이어 메카에 한해서 결혼식 게이트를 통과시키기 위해 true로 보정한다.
        public static void Postfix(Pawn p, ref bool __result)
        {
            if (__result) return;
            if (!MechWeddingUtil.IsMech(p)) return;
            if (p.Faction == null || !p.Faction.IsPlayer) return;
            if (!p.Spawned || p.Dead || p.Downed || p.InMentalState) return;
            if (!HasHumanFiance(p)) return;

            __result = true;
        }

        private static bool HasHumanFiance(Pawn mech)
        {
            List<DirectPawnRelation> rels = mech?.relations?.DirectRelations;
            if (rels == null) return false;

            for (int i = 0; i < rels.Count; i++)
            {
                DirectPawnRelation rel = rels[i];
                if (rel?.def != PawnRelationDefOf.Fiance) continue;

                Pawn other = rel.otherPawn;
                if (other?.RaceProps == null) continue;
                if (other.RaceProps.Humanlike && !other.RaceProps.IsMechanoid && !other.Dead && !other.Destroyed)
                    return true;
            }

            return false;
        }
    }


    /// <summary>
    /// Tracks mech weddings that have completed successfully through MarriageCeremonyUtility.Married.
    /// Vanilla marriage Lords can still emit a "called off" message during cleanup after we replace
    /// vanilla Spouse with MechSpouse, so this class both marks the active LordJob as successful when
    /// possible and suppresses that stale cancellation message as a fallback.
    /// </summary>
    public static class MechWeddingCompletionTracker
    {
        private const int SuppressTicks = 5000;
        private struct CompletedPair
        {
            public int humanId;
            public int mechId;
            public string humanLabel;
            public string mechLabel;
            public int tick;
        }

        private static readonly List<CompletedPair> completedPairs = new List<CompletedPair>();

        public static void MarkCompleted(Pawn human, Pawn mech)
        {
            if (human == null || mech == null) return;

            int now = Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            Prune(now);

            completedPairs.Add(new CompletedPair
            {
                humanId = human.thingIDNumber,
                mechId = mech.thingIDNumber,
                humanLabel = SafeLabel(human),
                mechLabel = SafeLabel(mech),
                tick = now
            });

            TryMarkActiveMarriageLordSuccessful(human, mech);
        }

        public static bool ShouldSuppressCalledOffMessage(string text)
        {
            if (text.NullOrEmpty()) return false;

            // Messages.Message 는 게임 밖에서도 불린다. 메인 메뉴의 시나리오
            // 저장이 대표적인 예다. 그런데 Find.TickManager 는 Current.Game 을
            // 그대로 참조하므로 게임이 없으면 속성 접근 자체가 NRE 다.
            // `Find.TickManager != null` 검사는 이미 터진 뒤라 아무 소용이 없다.
            //
            // 창을 그리는 도중에 이 예외가 나가면 BeginScrollView 의 짝이 깨져
            // `Mouse position stack is not empty` 까지 함께 뜬다.
            if (Current.ProgramState != ProgramState.Playing
                || Current.Game == null)
            {
                return false;
            }

            int now = Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            Prune(now);

            // 언어 독립: 바닐라 "결혼식 취소" 메시지 템플릿(MessageMarriageCeremonyCalledOff)의
            // 고정 조각으로 판정한다. 구버전/보조로 한국어·영어 리터럴도 함께 인정한다.
            bool looksLikeCalledOff = MechLoversI18n.ContainsKeyTemplate(text, "MessageMarriageCeremonyCalledOff");
            if (!looksLikeCalledOff)
            {
                string lower = text.ToLowerInvariant();
                bool looksLikeMarriage = lower.Contains("결혼식") || lower.Contains("marriage") || lower.Contains("wedding");
                bool looksLikeCancel = lower.Contains("취소") || lower.Contains("called off") || lower.Contains("cancelled") || lower.Contains("canceled");
                looksLikeCalledOff = looksLikeMarriage && looksLikeCancel;
            }
            if (!looksLikeCalledOff) return false;

            for (int i = 0; i < completedPairs.Count; i++)
            {
                CompletedPair pair = completedPairs[i];
                if (now - pair.tick > SuppressTicks) continue;

                bool hasHuman = !pair.humanLabel.NullOrEmpty() && text.Contains(pair.humanLabel);
                bool hasMech = !pair.mechLabel.NullOrEmpty() && text.Contains(pair.mechLabel);
                if (hasHuman && hasMech)
                {
                    return true;
                }
            }

            if (HasCurrentMechSpousePairInMessage(text))
            {
                return true;
            }

            return false;
        }

        private static bool HasCurrentMechSpousePairInMessage(string text)
        {
            if (text.NullOrEmpty() || MechLoversDefOf.MechLovers_MechSpouse == null) return false;
            if (Find.Maps == null) return false;

            for (int m = 0; m < Find.Maps.Count; m++)
            {
                Map map = Find.Maps[m];
                IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
                if (pawns == null) continue;

                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn a = pawns[i];
                    if (a == null) continue;

                    for (int j = i + 1; j < pawns.Count; j++)
                    {
                        Pawn b = pawns[j];
                        if (b == null) continue;

                        Pawn human;
                        Pawn mech;
                        if (!MechWeddingUtil.TrySplitHumanAndMech(a, b, out human, out mech)) continue;
                        if (!MechSocialOpinionUtil.HasDirectRelationEither(MechLoversDefOf.MechLovers_MechSpouse, human, mech)) continue;
                        if (MessageMentionsPair(text, human, mech)) return true;
                    }
                }
            }

            return false;
        }

        private static bool MessageMentionsPair(string text, Pawn human, Pawn mech)
        {
            return MessageMentionsPawn(text, human) && MessageMentionsPawn(text, mech);
        }

        private static bool MessageMentionsPawn(string text, Pawn pawn)
        {
            if (text.NullOrEmpty() || pawn == null) return false;

            string label = SafeLabel(pawn);
            if (!label.NullOrEmpty() && text.Contains(label)) return true;

            try
            {
                string cap = pawn.LabelShortCap.ToString();
                if (!cap.NullOrEmpty() && text.Contains(cap)) return true;
            }
            catch { }

            try
            {
                string name = pawn.Name?.ToStringShort;
                if (!name.NullOrEmpty() && text.Contains(name)) return true;
            }
            catch { }

            return false;
        }

        private static void Prune(int now)
        {
            for (int i = completedPairs.Count - 1; i >= 0; i--)
            {
                if (now - completedPairs[i].tick > SuppressTicks)
                    completedPairs.RemoveAt(i);
            }
        }

        private static string SafeLabel(Pawn pawn)
        {
            try { return pawn?.LabelShort ?? pawn?.LabelCap.ToString() ?? pawn?.def?.label ?? "pawn"; }
            catch { return "pawn"; }
        }

        private static void TryMarkActiveMarriageLordSuccessful(Pawn human, Pawn mech)
        {
            Map map = human?.Map ?? mech?.Map;
            object manager = map?.lordManager;
            if (manager == null) return;

            try
            {
                IEnumerable lords = GetLords(manager);
                if (lords == null) return;

                foreach (object lord in lords)
                {
                    if (lord == null) continue;
                    object lordJob = GetLordJob(lord);
                    if (!IsMarriageLordJob(lordJob)) continue;
                    if (!LordOwnsPawn(lord, human) && !LordOwnsPawn(lord, mech)) continue;

                    int setCount = MarkCompletionBools(lordJob);
                }
            }
            catch (Exception ex)
            {
                if (Prefs.DevMode)
                    Log.Warning("[MechLovers WeddingCompletion] failed to mark marriage LordJob completed: " + ex.GetType().Name + " " + ex.Message);
            }
        }

        private static IEnumerable GetLords(object manager)
        {
            FieldInfo field = AccessTools.Field(manager.GetType(), "lords");
            if (field != null) return field.GetValue(manager) as IEnumerable;

            PropertyInfo prop = AccessTools.Property(manager.GetType(), "Lords");
            return prop?.GetValue(manager, null) as IEnumerable;
        }

        private static object GetLordJob(object lord)
        {
            if (lord == null) return null;
            PropertyInfo prop = AccessTools.Property(lord.GetType(), "LordJob");
            if (prop != null) return prop.GetValue(lord, null);

            FieldInfo field = AccessTools.Field(lord.GetType(), "lordJob") ?? AccessTools.Field(lord.GetType(), "LordJob");
            return field?.GetValue(lord);
        }

        private static bool IsMarriageLordJob(object lordJob)
        {
            if (lordJob == null) return false;
            string name = lordJob.GetType().FullName ?? lordJob.GetType().Name;
            return !name.NullOrEmpty() && name.IndexOf("Marriage", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool LordOwnsPawn(object lord, Pawn pawn)
        {
            if (lord == null || pawn == null) return false;

            object raw = null;
            FieldInfo field = AccessTools.Field(lord.GetType(), "ownedPawns") ?? AccessTools.Field(lord.GetType(), "OwnedPawns");
            if (field != null) raw = field.GetValue(lord);
            if (raw == null)
            {
                PropertyInfo prop = AccessTools.Property(lord.GetType(), "OwnedPawns");
                if (prop != null) raw = prop.GetValue(lord, null);
            }

            IEnumerable enumerable = raw as IEnumerable;
            if (enumerable == null) return false;
            foreach (object obj in enumerable)
            {
                if (obj == pawn) return true;
            }
            return false;
        }

        private static int MarkCompletionBools(object lordJob)
        {
            if (lordJob == null) return 0;

            int count = 0;
            FieldInfo[] fields = lordJob.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (f.FieldType != typeof(bool)) continue;
                string n = f.Name.ToLowerInvariant();
                if (!(n.Contains("married") || n.Contains("success") || n.Contains("succeed") || n.Contains("finished") || n.Contains("complete"))) continue;
                try
                {
                    f.SetValue(lordJob, true);
                    count++;
                }
                catch { }
            }
            return count;
        }
    }

    public static class Patch_SuppressCompletedMechWeddingCalledOffMessage
    {
        // Messages.Message overloads: first argument is string or TaggedString.
        public static bool Prefix(object __0)
        {
            string text = null;
            try { text = __0?.ToString(); }
            catch { }

            // Messages.Message 는 게임 안팎 어디서든 불리고 창을 그리는 도중에도
            // 불린다. 여기서 예외가 나가면 그 창의 GUI 짝이 깨지면서 관계없는
            // 화면까지 망가진다. 억제 판정 하나 때문에 그런 일이 나지 않도록
            // 실패하면 조용히 원래 메시지를 통과시킨다.
            try
            {
                return !MechWeddingCompletionTracker
                    .ShouldSuppressCalledOffMessage(text);
            }
            catch
            {
                return true;
            }
        }
    }

}
