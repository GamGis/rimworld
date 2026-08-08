using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    [StaticConstructorOnStartup]
    public static class HarmonyPatches
    {
        static HarmonyPatches()
        {
            Harmony harmony = new Harmony("GG.mechLovers");

            // 게이트 0) 사회 탭 IsVisible — 메카도 관계가 있으면 탭 노출
            TryPatch(harmony,
                AccessTools.PropertyGetter(typeof(ITab_Pawn_Social), "IsVisible"),
                "IsVisible",
                typeof(Patch_ITab_Pawn_Social_IsVisible),
                nameof(Patch_ITab_Pawn_Social_IsVisible.Postfix));

            // 게이트 1) ShouldShowPawnRelations — 메카(Name==null/Numerical)가 목록에서 걸러지는 것 구제
            TryPatch(harmony,
                AccessTools.Method(typeof(SocialCardUtility), "ShouldShowPawnRelations"),
                "ShouldShowPawnRelations",
                typeof(Patch_ShouldShowPawnRelations),
                nameof(Patch_ShouldShowPawnRelations.Postfix));

            // 게이트 2) PawnRelationUtility.GetRelations — IsFlesh 게이트로 메카가 빠지는 것 보강 (핵심)
            TryPatch(harmony,
                AccessTools.Method(typeof(PawnRelationUtility), nameof(PawnRelationUtility.GetRelations),
                    new[] { typeof(Pawn), typeof(Pawn) }),
                "GetRelations",
                typeof(Patch_GetRelations),
                nameof(Patch_GetRelations.Postfix));

            // 게이트 3) Pawn_RelationsTracker.OpinionOf — 메카가 끼는 관계 의견을 안전 계산
            TryPatch(harmony,
                AccessTools.Method(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.OpinionOf),
                    new[] { typeof(Pawn) }),
                "OpinionOf",
                typeof(Patch_OpinionOf),
                nameof(Patch_OpinionOf.Postfix));

            // 게이트 4) SocialCardUtility.DrawMyOpinion/DrawHisOpinion — 바닐라 Humanlike 표시 게이트 우회
            TryPatchPrefix(harmony,
                AccessTools.Method(typeof(SocialCardUtility), "DrawMyOpinion"),
                "DrawMyOpinion",
                typeof(Patch_DrawMyOpinion_Mech),
                nameof(Patch_DrawMyOpinion_Mech.Prefix));

            TryPatchPrefix(harmony,
                AccessTools.Method(typeof(SocialCardUtility), "DrawHisOpinion"),
                "DrawHisOpinion",
                typeof(Patch_DrawHisOpinion_Mech),
                nameof(Patch_DrawHisOpinion_Mech.Prefix));

            // 게이트 5) 일상 상호작용 — MechSocial 의 패치들은 작성돼 있었으나 등록되지 않아
            // 한 번도 적용된 적이 없었다. 그래서 메카는 잡담도 대화도 하지 않았고 의견이 0에서 움직이지
            // 않았다(사용자 제보). 바닐라 CanInitiate/CanReceiveRandomInteraction 의 Humanlike 게이트만
            // 열어 주면 상대 선택·의견 변동·대화 버블·사회 로그는 바닐라가 전부 처리한다.
            TryPatch(harmony,
                AccessTools.Method(typeof(SocialInteractionUtility), "CanInitiateRandomInteraction"),
                "CanInitiateRandomInteraction",
                typeof(Patch_CanInitiateRandomInteraction),
                nameof(Patch_CanInitiateRandomInteraction.Postfix));

            TryPatch(harmony,
                AccessTools.Method(typeof(SocialInteractionUtility), "CanReceiveRandomInteraction"),
                "CanReceiveRandomInteraction",
                typeof(Patch_CanReceiveRandomInteraction),
                nameof(Patch_CanReceiveRandomInteraction.Postfix));

            // 상호작용을 열면 사회 싸움도 따라오므로 메카가 낀 싸움은 막는다.
            TryPatch(harmony,
                AccessTools.Method(typeof(Pawn_InteractionsTracker), "SocialFightPossible"),
                "SocialFightPossible",
                typeof(Patch_SocialFightPossible),
                nameof(Patch_SocialFightPossible.Postfix));

            // 메카는 상대의 외모로 사람을 평가하지 않는다.
            TryPatch(harmony,
                AccessTools.Method(typeof(ThoughtWorker_Ugly), "CurrentSocialStateInternal"),
                "ThoughtWorker_Ugly",
                typeof(Patch_ThoughtWorker_Ugly),
                nameof(Patch_ThoughtWorker_Ugly.Postfix));



            // 결혼식) 혼인 감정은 감정이 있는 쪽에만 — 메카는 needs.mood가 없다
            TryPatchPrefix(harmony,
                AccessTools.Method(typeof(MarriageCeremonyUtility), "AddNewlyMarriedThoughts"),
                "AddNewlyMarriedThoughts",
                typeof(Patch_AddNewlyMarriedThoughts),
                nameof(Patch_AddNewlyMarriedThoughts.Prefix));

            // 결혼식) 메카는 배고파지지도 졸리지도 않으므로 예식을 미루지 않는다
            TryPatch(harmony,
                AccessTools.Method(typeof(PawnUtility), "WillSoonHaveBasicNeed"),
                "WillSoonHaveBasicNeed",
                typeof(Patch_WillSoonHaveBasicNeed),
                nameof(Patch_WillSoonHaveBasicNeed.Postfix));

            // 결혼식) 약혼한 메카는 수면 게이트에서 항상 깨어 있는 것으로 취급한다.
            // 메카는 rest need가 없어 Awake()가 false로 나올 수 있고, 이 경우 결혼식 준비 조건에서 막힌다.
            TryPatch(harmony,
                AccessTools.Method(typeof(RestUtility), "Awake", new[] { typeof(Pawn) }),
                "Awake",
                typeof(Patch_MechFianceAwake),
                nameof(Patch_MechFianceAwake.Postfix));

            // 결혼식) 바닐라 Spouse를 ML 전용 MechSpouse로 교체
            TryPatch(harmony,
                AccessTools.Method(typeof(MarriageCeremonyUtility), "Married"),
                "Married",
                typeof(Patch_Married_MechSpouse),
                nameof(Patch_Married_MechSpouse.Postfix));

            // 결혼식) 메카와는 침대를 나누지 않는다 (ownership 이 없어 NullRef 위험)
            TryPatchPrefix(harmony,
                AccessTools.Method(typeof(LovePartnerRelationUtility), "TryToShareBed"),
                "TryToShareBed",
                typeof(Patch_TryToShareBed),
                nameof(Patch_TryToShareBed.Prefix));

            // 결혼식) 메카 inspect 창에는 ML 전용 결혼식 문구만 남기고 바닐라의 일반 참가 문구는 제거
            TryPatch(harmony,
                AccessTools.Method(typeof(Pawn), nameof(Pawn.GetInspectString)),
                "Pawn.GetInspectString",
                typeof(Patch_Pawn_GetInspectString_MechWedding),
                nameof(Patch_Pawn_GetInspectString_MechWedding.Postfix));

            // 결혼식) 성공적으로 MechSpouse로 전환된 예식이 바닐라 cleanup에서 "취소" 메시지를 띄우는 것 방지
            TryPatchMessageOverloads(harmony);

            // 연인 보호 격노) 사람 연인이 피격되면 메카에게 잠깐 버프 (이벤트 기반, 폴링 없음)
            TryPatch(harmony,
                AccessTools.Method(typeof(Pawn), "PreApplyDamage"),
                "PreApplyDamage",
                typeof(Patch_LoverDamage),
                nameof(Patch_LoverDamage.Postfix));

            // 사망 반응) 메카 연인 파괴 → 사람 -무드 / 사람 연인 사망 → 메카 복수 격노
            TryPatch(harmony,
                AccessTools.Method(typeof(Pawn), "Kill"),
                "Kill",
                typeof(Patch_LoverDeath),
                nameof(Patch_LoverDeath.Postfix));

            // 부활 반응) 메카 연인 부활 → 사람 +무드 / 사람 연인 부활 → 15일 활력
            // ResurrectionUtility 네임스페이스 불확실 → 이름으로 안전 조회
            System.Type resType = AccessTools.TypeByName("RimWorld.ResurrectionUtility")
                                  ?? AccessTools.TypeByName("Verse.ResurrectionUtility");
            TryPatch(harmony,
                resType != null ? AccessTools.Method(resType, "TryResurrect") : null,
                "TryResurrect",
                typeof(Patch_LoverRevival),
                nameof(Patch_LoverRevival.Postfix));

            // 로얄티 승천 엔딩) "탈출한 정착민" 목록에 동승한 플레이어 메카 추가
            TryPatchPrefix(harmony,
                AccessTools.Method(typeof(QuestPart_EndGame), nameof(QuestPart_EndGame.Notify_QuestSignalReceived)),
                "EndGameMechCredits",
                typeof(Patch_EndGameMechCredits),
                nameof(Patch_EndGameMechCredits.Prefix));

            // 메카 성애) 사람 상대 로맨스 차단 — 세 경로 모두 덮는다.
            //  · RomanceEligiblePair: 플레이어 우클릭/사회탭 로맨스 판정
            //  · AttractedToGender: 성별 끌림 기반 후보 추림
            //  · InteractionWorker_RomanceAttempt.RandomSelectionWeight: AI 자율 유혹(위 둘을 안 탐)
            TryPatch(harmony,
                AccessTools.Method(typeof(RelationsUtility), nameof(RelationsUtility.RomanceEligiblePair)),
                "RomanceEligiblePair",
                typeof(Patch_RomanceEligiblePair),
                nameof(Patch_RomanceEligiblePair.Postfix));
            TryPatch(harmony,
                AccessTools.Method(typeof(RelationsUtility), nameof(RelationsUtility.AttractedToGender)),
                "AttractedToGender",
                typeof(Patch_AttractedToGender),
                nameof(Patch_AttractedToGender.Postfix));
            TryPatch(harmony,
                AccessTools.Method(typeof(InteractionWorker_RomanceAttempt), "RandomSelectionWeight"),
                "RomanceAttemptWeight",
                typeof(Patch_RomanceAttempt_Weight),
                nameof(Patch_RomanceAttempt_Weight.Postfix));

            // 충전 침대에 누운 메카를 침대 방향에 맞춰 그린다.
            // `PawnRenderer.BodyAngle` 이 침대 각도 분기를 humanlike 로 막고 있어
            // 메카가 가로로 누웠다. 상세는 Patch_MechBedBodyAngle.cs 머리말.
            //
            // 이 등록부를 빠뜨리면 패치가 영영 적용되지 않는다.
            // 이 모드는 PatchAll 을 쓰지 않는다.
            Patch_PawnRenderer_BodyAngle_MechInBed.TryInstall(harmony);

            // 메카 ThingDef에 사회 탭 등록
            try
            {
                int count = 0;
                Type socialTabType = typeof(ITab_Pawn_Social);
                foreach (ThingDef td in DefDatabase<ThingDef>.AllDefsListForReading)
                {
                    if (td.race == null || !td.race.IsMechanoid) continue;
                    if (td.inspectorTabs == null) td.inspectorTabs = new List<Type>();
                    if (td.inspectorTabs.Contains(socialTabType)) continue;

                    td.inspectorTabs.Add(socialTabType);
                    if (td.inspectorTabsResolved == null)
                        td.inspectorTabsResolved = new List<InspectTabBase>();
                    td.inspectorTabsResolved.Add(InspectTabManager.GetSharedInstance(socialTabType));
                    count++;
                }
            }
            catch (Exception e)
            {
                Log.Error($"[MechLovers] Social tab injection failed: {e}");
            }
        }

        private static MethodInfo FindMarriageCanExecuteDebugTarget()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            MethodInfo best = null;

            // 1) Marriage worker 자체에 override/declared CanExecute가 있으면 우선 사용
            foreach (MethodInfo mi in typeof(GatheringWorker_MarriageCeremony).GetMethods(flags))
            {
                if (mi.Name != "CanExecute" || mi.ReturnType != typeof(bool)) continue;
                if (!HasMapParameter(mi)) continue;
                if (mi.DeclaringType == typeof(GatheringWorker_MarriageCeremony)) return mi;
                best = mi;
            }

            if (best != null) return best;

            // 2) 버전에 따라 base GatheringWorker에만 있을 수 있음
            Type baseType = typeof(GatheringWorker_MarriageCeremony).BaseType;
            while (baseType != null)
            {
                foreach (MethodInfo mi in baseType.GetMethods(flags))
                {
                    if (mi.Name != "CanExecute" || mi.ReturnType != typeof(bool)) continue;
                    if (HasMapParameter(mi)) return mi;
                }
                baseType = baseType.BaseType;
            }

            // 3) 마지막 방어: 이름/반환형만 맞는 첫 CanExecute
            foreach (MethodInfo mi in typeof(GatheringWorker_MarriageCeremony).GetMethods(flags))
            {
                if (mi.Name == "CanExecute" && mi.ReturnType == typeof(bool)) return mi;
            }

            return null;
        }

        private static bool HasMapParameter(MethodInfo mi)
        {
            ParameterInfo[] ps = mi.GetParameters();
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].ParameterType == typeof(Map)) return true;
            }
            return false;
        }


        private static void TryPatchMessageOverloads(Harmony harmony)
        {
            try
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                int count = 0;
                foreach (MethodInfo mi in typeof(Messages).GetMethods(flags))
                {
                    if (mi == null || mi.Name != "Message") continue;
                    ParameterInfo[] ps = mi.GetParameters();
                    if (ps == null || ps.Length == 0) continue;

                    Type first = ps[0].ParameterType;
                    if (first != typeof(string) && first != typeof(TaggedString)) continue;

                    harmony.Patch(mi, prefix: new HarmonyMethod(typeof(Patch_SuppressCompletedMechWeddingCalledOffMessage), nameof(Patch_SuppressCompletedMechWeddingCalledOffMessage.Prefix)));
                    count++;
                }
            }
            catch (Exception e)
            {
                Log.Error("[MechLovers] Messages.Message suppression patch failed: " + e);
            }
        }        private static void TryPatchAllPostfix(Harmony harmony, Type targetType, string methodName, string label,
            Type patchType, string postfixName)
        {
            try
            {
                if (targetType == null)
                {
                    Log.Warning($"[MechLovers] {label}: target type not found");
                    return;
                }

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                int count = 0;
                HashSet<MethodInfo> seen = new HashSet<MethodInfo>();

                foreach (MethodInfo mi in targetType.GetMethods(flags))
                {
                    if (mi == null || mi.Name != methodName) continue;
                    if (mi.ReturnType != typeof(bool)) continue;
                    if (!seen.Add(mi)) continue;

                    harmony.Patch(mi, postfix: new HarmonyMethod(patchType, postfixName));
                    count++;
                }

                if (count == 0)
                {
                    Log.Warning($"[MechLovers] {label}: no bool overloads found on {targetType.FullName}");
                }
            }
            catch (Exception e)
            {
                Log.Error($"[MechLovers] {label} debug patch failed: {e}");
            }
        }

        private static void TryPatch(Harmony harmony, MethodInfo target, string label,
            Type patchType, string postfixName)
        {
            try
            {
                if (target == null)
                {
                    Log.Error($"[MechLovers] {label}: target method not found");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(patchType, postfixName));
            }
            catch (Exception e)
            {
                Log.Error($"[MechLovers] {label} patch failed: {e}");
            }
        }

        private static void TryPatchPrefix(Harmony harmony, MethodInfo target, string label,
            Type patchType, string prefixName)
        {
            try
            {
                if (target == null)
                {
                    Log.Error($"[MechLovers] {label}: target method not found");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(patchType, prefixName));
            }
            catch (Exception e)
            {
                Log.Error($"[MechLovers] {label} prefix patch failed: {e}");
            }
        }
    }

    public static class Patch_Pawn_GetInspectString_MechWedding
    {
        public static void Postfix(Pawn __instance, ref string __result)
        {
            if (!MechWeddingUtil.IsMech(__instance)) return;
            if (__result.NullOrEmpty()) return;

            // CompInspectStringExtra가 표현력 있는 ML 라인을 추가한다. 메카를 결혼식 Lord에
            // 편입시키면 바닐라가 "결혼식 참여 중: 떠드는 중." 같은 일반 라인을 하나 더 붙인다.
            // 언어 독립: 바닐라 Lord 접두어(LordReportAttendingMarriageCeremony)로 라인을 식별하고,
            // 우리 Comp가 실제로 만드는 라인만 남긴다.
            string prefix = MechLoversI18n.MarriageLordPrefix;
            if (prefix.NullOrEmpty() || !__result.Contains(prefix)) return;

            // 남길 우리 라인이 없으면(결혼식 맥락 아님) 아무것도 지우지 않는다.
            string ourLine = Comp_MechPersonality.WeddingInspectLine(__instance)?.Trim();
            if (ourLine.NullOrEmpty()) return;

            string[] lines = __result.Split('\n');
            List<string> kept = new List<string>(lines.Length);
            bool ourLineKept = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                if (trimmed.StartsWith(prefix))
                {
                    // 접두어로 시작하는 라인은 우리 라인 한 개만 유지, 나머지(바닐라 일반 라인)는 제거.
                    if (!ourLineKept && trimmed == ourLine)
                    {
                        ourLineKept = true;
                        kept.Add(line.TrimEnd('\r'));
                    }
                    continue;
                }

                kept.Add(line.TrimEnd('\r'));
            }

            __result = string.Join("\n", kept.ToArray());
        }
    }
    // 게이트 0: 메카에도 사회 탭 노출 (관계가 하나라도 있으면)
    public static class Patch_ITab_Pawn_Social_IsVisible
    {
        private static readonly PropertyInfo SelPawnProp =
            AccessTools.Property(typeof(ITab_Pawn_Social), "SelPawnForSocialInfo");

        public static void Postfix(ITab __instance, ref bool __result)
        {
            if (__result) return;
            if (!(__instance is ITab_Pawn_Social)) return;

            Pawn pawn;
            try { pawn = SelPawnProp?.GetValue(__instance) as Pawn; }
            catch { return; } // non-pawn 선택 시 throw 가능 — 무시

            if (pawn == null) return;
            if (!pawn.RaceProps.IsMechanoid) return;
            if (pawn.relations == null) return;

            // RelatedPawns.Any()는 내부에서 GetRelations(IsFlesh 게이트)를 또 타므로 사용 금지.
            // 역참조 캐시만 직접 보는 RelatedToAnyoneOrAnyoneRelatedToMe로 판정.
            if (pawn.relations.RelatedToAnyoneOrAnyoneRelatedToMe)
                __result = true;
        }
    }

    // 게이트 1: 메카가 Name==null/Numerical 때문에 목록에서 걸러지는 것 구제
    //   private static bool ShouldShowPawnRelations(Pawn pawn, Pawn selPawnForSocialInfo)
    //   pawn = 목록에 표시될 상대, selPawnForSocialInfo = 카드 주인
    public static class Patch_ShouldShowPawnRelations
    {
        public static void Postfix(Pawn pawn, Pawn selPawnForSocialInfo, ref bool __result)
        {
            if (__result) return;
            if (pawn == null || selPawnForSocialInfo == null) return;
            if (pawn.RaceProps == null || selPawnForSocialInfo.RaceProps == null) return;
            if (pawn.relations == null || selPawnForSocialInfo.relations == null) return;
            if (pawn.relations.hidePawnRelations || selPawnForSocialInfo.relations.hidePawnRelations) return;

            // 사람 관계탭의 메카 행뿐 아니라, 메카 관계탭의 사람 행도 살려야 한다.
            if (!MechSocialOpinionUtil.IsMechPair(pawn, selPawnForSocialInfo)) return;

            if (MechSocialOpinionUtil.HasAnyMechRomanceRelation(selPawnForSocialInfo, pawn)
                || HasMechBirthRelation(selPawnForSocialInfo, pawn))
            {
                __result = true;
            }
        }

        private static bool HasMechBirthRelation(Pawn first, Pawn second)
        {
            return MechSocialOpinionUtil.HasDirectRelationEither(PawnRelationDefOf.Parent, first, second)
                || Patch_GetRelations.HasMechBabyParentLink(first, second)
                || Patch_GetRelations.HasMechBabyParentLink(second, first);
        }
    }

    // 게이트 2: GetRelations가 IsFlesh 게이트로 메카를 거르는 것 보강.
    //   - 메카가 끼어 있고 ML 관계 또는 바닐라 Parent/Child 직접관계가 있으면 def를 보강.
    //   - 둘 다 사람이면 원본 그대로 통과 (개입 없음).
    //   - 기본 워커 InRelation은 me쪽만 보므로 반드시 양방향 체크.
    public static class Patch_GetRelations
    {
        public static IEnumerable<PawnRelationDef> Postfix(
            IEnumerable<PawnRelationDef> __result, Pawn me, Pawn other)
        {
            // 핫패스: 메카가 안 끼면 원본을 그대로 반환 (래핑/할당 없음).
            // 이 메서드 자체는 iterator가 아니므로 __result를 직접 돌려줄 수 있다.
            if (me == other
                || me?.relations == null || other?.relations == null
                || (!me.RaceProps.IsMechanoid && !other.RaceProps.IsMechanoid))
            {
                return __result;
            }
            return AppendMechRomanceRelations(__result, me, other);
        }

        // 메카 쌍일 때만 호출 — ML 연인/약혼/배우자 관계가 양방향 중 어느 쪽이든 있으면 보강.
        private static IEnumerable<PawnRelationDef> AppendMechRomanceRelations(
            IEnumerable<PawnRelationDef> source, Pawn me, Pawn other)
        {
            bool loverFound = false;
            bool fianceFound = false;
            bool spouseFound = false;
            bool mechSpouseFound = false;
            bool parentFound = false;
            bool childFound = false;
            bool linkedParent = HasMechBabyParentLink(other, me);
            bool linkedChild = HasMechBabyParentLink(me, other);

            bool hasMechSpouse = MechSocialOpinionUtil.HasDirectRelationEither(MechLoversDefOf.MechLovers_MechSpouse, me, other);

            foreach (PawnRelationDef r in source)
            {
                if (r == MechLoversDefOf.MechLovers_MechLover)
                {
                    loverFound = true;
                    // 내부적으로 MechLover는 유지하지만, 결혼 후 UI에는 MechSpouse를 우선 표시한다.
                    if (hasMechSpouse) continue;
                }
                if (r == PawnRelationDefOf.Fiance) fianceFound = true;
                if (r == PawnRelationDefOf.Spouse) spouseFound = true;
                if (r == MechLoversDefOf.MechLovers_MechSpouse) mechSpouseFound = true;
                if (r == PawnRelationDefOf.Parent)
                {
                    parentFound = true;
                    if (linkedParent) continue;
                }
                if (r == PawnRelationDefOf.Child)
                {
                    childFound = true;
                    if (linkedChild) continue;
                }
                yield return r;
            }

            if (hasMechSpouse)
            {
                if (!mechSpouseFound)
                    yield return MechLoversDefOf.MechLovers_MechSpouse;
                yield break;
            }

            if (!loverFound && MechSocialOpinionUtil.HasDirectRelationEither(MechLoversDefOf.MechLovers_MechLover, me, other))
                yield return MechLoversDefOf.MechLovers_MechLover;

            if (!fianceFound && MechSocialOpinionUtil.HasDirectRelationEither(PawnRelationDefOf.Fiance, me, other))
                yield return PawnRelationDefOf.Fiance;

            if (!spouseFound && MechSocialOpinionUtil.HasDirectRelationEither(PawnRelationDefOf.Spouse, me, other))
                yield return PawnRelationDefOf.Spouse;

            // Mechanoid Baby's gestating mech is not a biological parent. Its
            // permanent Hediff link gets a neutral ML relation instead of being
            // mislabeled as vanilla father or mother.
            if (linkedParent)
                yield return MechLoversDefOf.MechLovers_MechBirthParent;
            else if (!parentFound && me.relations.DirectRelationExists(PawnRelationDefOf.Parent, other))
                yield return PawnRelationDefOf.Parent;

            if (linkedChild)
                yield return MechLoversDefOf.MechLovers_MechBirthChild;
            // Child is an inverse display relation in RimWorld, not a direct
            // relation. The direct Parent relation lives on the child pawn.
            else if (!childFound && other.relations.DirectRelationExists(PawnRelationDefOf.Parent, me))
                yield return PawnRelationDefOf.Child;
        }

        // MechBaby keeps the gestating mech's children in the permanent
        // MechBaby_Parent Hediff. Read it by reflection so ML remains optional
        // and can still load without a hard assembly reference to MechBaby.
        public static bool HasMechBabyParentLink(Pawn parentMech, Pawn child)
        {
            if (parentMech?.RaceProps?.IsMechanoid != true || child == null)
                return false;

            List<Hediff> hediffs = parentMech.health?.hediffSet?.hediffs;
            if (hediffs == null)
                return false;

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff?.def?.defName != "MechBaby_Parent")
                    continue;

                FieldInfo linksField = AccessTools.Field(hediff.GetType(), "linkedPawns");
                IList links = linksField?.GetValue(hediff) as IList;
                if (links == null)
                    continue;

                for (int j = 0; j < links.Count; j++)
                {
                    if (links[j] == child)
                        return true;
                }
            }

            return false;
        }
    }
}
