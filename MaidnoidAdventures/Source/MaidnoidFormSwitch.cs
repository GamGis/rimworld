using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal sealed class MaidnoidFormPair
    {
        public readonly string BaseDefName;
        public readonly string DecisiveDefName;
        public readonly MaidnoidMilestone UnlockMilestone;
        public readonly bool NativeUpgradeOnly;

        public MaidnoidFormPair(
            string baseDefName,
            string decisiveDefName,
            MaidnoidMilestone unlockMilestone = MaidnoidMilestone.None,
            bool nativeUpgradeOnly = false)
        {
            BaseDefName = baseDefName;
            DecisiveDefName = decisiveDefName;
            UnlockMilestone = unlockMilestone;
            NativeUpgradeOnly = nativeUpgradeOnly;
        }
    }

    public sealed class CompProperties_MaidnoidDecisiveFormState : CompProperties
    {
        public CompProperties_MaidnoidDecisiveFormState()
        {
            compClass = typeof(Comp_MaidnoidDecisiveFormState);
        }
    }

    // 강화 여부와 외형 선택의 단일 저장 소유자.
    public sealed class Comp_MaidnoidDecisiveFormState : ThingComp
    {
        private bool unlocked;
        private bool useBaseAppearance;

        public bool Unlocked => unlocked;
        public bool UseBaseAppearance => unlocked && useBaseAppearance;

        public override void PostPostMake()
        {
            base.PostPostMake();
            InitializeFromCurrentDef();
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            InitializeFromCurrentDef();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref unlocked, "maidnoidDecisiveFormUnlocked", false);
            Scribe_Values.Look(ref useBaseAppearance, "maidnoidUseBaseAppearance", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                InitializeFromCurrentDef();
            }
        }

        public void MarkUnlocked(bool showBaseAppearance)
        {
            unlocked = true;
            useBaseAppearance = showBaseAppearance;
            MaidnoidFormSwitchUtility.EnsureMergedAbilities(parent as Pawn);
            NotifyGraphicsChanged();
        }

        public void SetBaseAppearance(bool value)
        {
            if (!unlocked || useBaseAppearance == value)
            {
                return;
            }

            useBaseAppearance = value;
            NotifyGraphicsChanged();
        }

        private void InitializeFromCurrentDef()
        {
            Pawn pawn = parent as Pawn;
            MaidnoidFormPair pair = MaidnoidFormSwitchUtility.FindPair(
                pawn, out bool isDecisive);
            if (pair == null || !isDecisive)
            {
                return;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true
                || !campaign.HasMilestone(pair.UnlockMilestone)
                || !campaign.IsOriginal(pawn))
            {
                return;
            }

            // 이 필드가 없던 시나리오 오리지널 결전형은 이미 강화 비용을 지불했다.
            unlocked = true;
            MaidnoidFormSwitchUtility.EnsureMergedAbilities(pawn, pair);
        }

        private void NotifyGraphicsChanged()
        {
            Pawn pawn = parent as Pawn;
            pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }
    }

    internal static class MaidnoidFormSwitchUtility
    {
        private static readonly List<MaidnoidFormPair> Pairs =
            new List<MaidnoidFormPair>
            {
                new MaidnoidFormPair(
                    "Mech_Sortie",
                    "Mech_SortieBuster",
                    MaidnoidMilestone.SortieBusterUnlocked),
                new MaidnoidFormPair(
                    "Mech_Azurtrail",
                    "Mech_DARaven",
                    MaidnoidMilestone.DaggerRavenUnlocked),
                new MaidnoidFormPair(
                    "Mech_Steelvivian",
                    "Mech_VivianX",
                    MaidnoidMilestone.VivianFinalPrimerCompleted,
                    true),
                new MaidnoidFormPair(
                    "Mech_Marina",
                    "Mech_MarinaX",
                    MaidnoidMilestone.MarinaChapterPCompleted,
                    true),
                new MaidnoidFormPair(
                    "Mech_Phantomsail",
                    "Mech_PhantomX",
                    MaidnoidMilestone.MarinaChapterPCompleted,
                    true),
            };

        public static IReadOnlyList<MaidnoidFormPair> AllPairs => Pairs;

        public static MaidnoidFormPair FindPair(Pawn pawn, out bool isDecisive)
        {
            return FindPair(pawn?.def?.defName, out isDecisive);
        }

        public static MaidnoidFormPair FindPair(
            string defName,
            out bool isDecisive)
        {
            isDecisive = false;
            if (defName.NullOrEmpty())
            {
                return null;
            }

            for (int index = 0; index < Pairs.Count; index++)
            {
                MaidnoidFormPair pair = Pairs[index];
                if (defName == pair.BaseDefName)
                {
                    return pair;
                }

                if (defName == pair.DecisiveDefName)
                {
                    isDecisive = true;
                    return pair;
                }
            }

            return null;
        }

        public static MaidnoidFormPair FindPairByBase(string baseDefName)
        {
            return Pairs.Find(pair => pair.BaseDefName == baseDefName);
        }

        public static bool MatchesFamily(Pawn pawn, string baseDefName)
        {
            if (pawn?.def == null)
            {
                return false;
            }

            MaidnoidFormPair pair = FindPairByBase(baseDefName);
            return pair == null
                ? pawn.def.defName == baseDefName
                : pawn.def.defName == pair.BaseDefName
                    || pawn.def.defName == pair.DecisiveDefName;
        }

        public static ThingDef ResolveDecisive(MaidnoidFormPair pair)
        {
            return pair == null
                ? null
                : DefDatabase<ThingDef>.GetNamedSilentFail(
                    pair.DecisiveDefName);
        }

        public static AcceptanceReport CanUpgrade(
            Pawn pawn,
            MaidnoidFormPair pair)
        {
            ThingDef targetDef = ResolveDecisive(pair);
            if (pawn == null || pair == null || targetDef == null || !pawn.Spawned)
            {
                return false;
            }

            if (pawn.Faction != Faction.OfPlayer || pawn.Dead || pawn.Downed)
            {
                return false;
            }

            if (pawn.def == targetDef)
            {
                return true;
            }

            Pawn overseer = pawn.GetOverseer();
            if (overseer == null)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_FormSwitch_NoOverseer".Translate());
            }

            Pawn_MechanitorTracker tracker = overseer.mechanitor;
            if (tracker == null)
            {
                return false;
            }

            if (!overseer.Spawned
                || overseer.Map != pawn.Map
                || overseer.Dead
                || overseer.Downed
                || overseer.Drafted
                || overseer.InMentalState
                || overseer.health?.capacities?.CapableOf(
                    PawnCapacityDefOf.Manipulation) != true
                || !overseer.CanReserveAndReach(
                    pawn,
                    PathEndMode.Touch,
                    Danger.Some))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageUpgrade_ControllerUnavailable"
                        .Translate());
            }

            int current = Mathf.RoundToInt(
                pawn.GetStatValue(StatDefOf.BandwidthCost));
            int wanted = Mathf.RoundToInt(
                targetDef.GetStatValueAbstract(StatDefOf.BandwidthCost));
            int delta = wanted - current;
            int free = tracker.TotalBandwidth - tracker.UsedBandwidth;
            if (delta > free)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_FormSwitch_NoBandwidth".Translate(
                        delta, free));
            }

            // 결단 차체 연구와 재료. 이미 결단형이면 외형 전환뿐이므로 받지 않는다.
            if (pawn.def.defName != pair.DecisiveDefName)
            {
                RecipeDef targetRecipe = DecisiveTargetRecipe(pair);
                if (targetRecipe != null
                    && !MaidnoidLineageUpgradeUtility.ResearchFinished(
                        targetRecipe,
                        out string missingResearch))
                {
                    return new AcceptanceReport(
                        "MaidnoidAdventures_LineageUpgrade_Research".Translate(
                            missingResearch));
                }

                Dictionary<ThingDef, int> materials = MaterialCostFor(pair);
                foreach (KeyValuePair<ThingDef, int> requirement in materials)
                {
                    int available = MaidnoidLineageUpgradeUtility
                        .CountAvailable(pawn.Map, requirement.Key);
                    if (available < requirement.Value)
                    {
                        return new AcceptanceReport(
                            "MaidnoidAdventures_LineageUpgrade_MissingMaterial"
                                .Translate(
                                    requirement.Key.LabelCap,
                                    requirement.Value,
                                    available));
                    }
                }
            }

            return true;
        }

        // 결단 차체의 추가 재료.
        //
        // [왜 필요한가] 결단 개조는 대역폭만 검사하고 재료를 전혀 받지 않았다(사용자 제보).
        // 계보 개조(마유미->하베스터)는 배양 레시피 차액을 제대로 받는데 이쪽만 빠져 있었다.
        //
        // [왜 하드코딩하지 않는가] 결단형에도 배양 레시피가 있다.
        //   Gestate_Mech_Sortie   -> Gestate_Mech_SortieBuster
        //   Gestate_Mech_Azurtrail -> Gestate_Mech_DARaven
        // 그러므로 계보 개조와 같은 차액 방식을 쓴다. 원작자가 정한 균형을 그대로 따르고,
        // 원작이 수치를 조정하면 우리 쪽도 자동으로 따라간다.
        //
        // [비비안/마리나/팬텀이 없는 이유] 그 셋은 업그레이드 재료 자체가 없다(사용자 확인).
        // 원본 경로가 전용 서브코어 아이템 하나를 소비하는 것이 전부이며 그것으로 충분하다.
        //
        // [연구도 함께 요구한다] 배양 레시피의 연구 조건을 그대로 검사한다.
        // 마일스톤이 "이 개조를 할 자격"이라면 연구는 "이 차체를 만들 기술"이라 층이 다르다.
        // 재료만 받고 기술을 묻지 않으면 정규 배양보다 개조가 싼 우회로가 된다.
        //   버스터 = 최첨단 기계공학(레시피에 명시)
        //   레이븐 = 표준 기계공학(MediumMechanoidRecipe 상속)
        // 상속된 값도 런타임에는 해석되어 있으므로 recipe 를 그대로 보면 된다.
        private static readonly Dictionary<string, string[]>
            DecisiveRecipePairs =
                new Dictionary<string, string[]>
                {
                    // [0] = 개조 후 레시피, [1] = 개조 전 레시피
                    ["Mech_SortieBuster"] = new[]
                    {
                        "Gestate_Mech_SortieBuster",
                        "Gestate_Mech_Sortie",
                    },
                    ["Mech_DARaven"] = new[]
                    {
                        "Gestate_Mech_DARaven",
                        "Gestate_Mech_Azurtrail",
                    },
                };

        // 개조 후 차체의 배양 레시피. 연구 조건과 재료 차액이 모두 여기서 나온다.
        internal static RecipeDef DecisiveTargetRecipe(MaidnoidFormPair pair)
        {
            if (pair == null
                || !DecisiveRecipePairs.TryGetValue(
                    pair.DecisiveDefName,
                    out string[] recipeNames))
            {
                return null;
            }

            return DefDatabase<RecipeDef>.GetNamedSilentFail(recipeNames[0]);
        }

        internal static Dictionary<ThingDef, int> MaterialCostFor(
            MaidnoidFormPair pair)
        {
            var empty = new Dictionary<ThingDef, int>();
            if (pair == null
                || !DecisiveRecipePairs.TryGetValue(
                    pair.DecisiveDefName,
                    out string[] recipeNames))
            {
                return empty;
            }

            RecipeDef toRecipe =
                DefDatabase<RecipeDef>.GetNamedSilentFail(recipeNames[0]);
            RecipeDef fromRecipe =
                DefDatabase<RecipeDef>.GetNamedSilentFail(recipeNames[1]);
            if (toRecipe == null || fromRecipe == null)
            {
                // 원본 모드가 레시피 이름을 바꿨다. 재료 없이 진행시킨다.
                // 여기서 막으면 이야기로 얻은 개조가 통째로 잠긴다.
                return empty;
            }

            return MaidnoidLineageUpgradeUtility.TryBuildRecipeDiff(
                toRecipe,
                fromRecipe,
                out Dictionary<ThingDef, int> requirements)
                ? requirements
                : empty;
        }

        // 최초 한 번만 강화 차체로 교체한다. 이후에는 외형 bool만 바뀐다.
        public static Pawn Upgrade(
            Pawn pawn,
            MaidnoidFormPair pair,
            bool showBaseAppearance)
        {
            if (!CanUpgrade(pawn, pair).Accepted)
            {
                return null;
            }

            if (pawn.def.defName == pair.DecisiveDefName)
            {
                GetState(pawn)?.MarkUnlocked(showBaseAppearance);
                return pawn;
            }

            ThingDef targetDef = ResolveDecisive(pair);
            Map payMap = pawn.Map;
            Dictionary<ThingDef, int> materials = MaterialCostFor(pair);
            Pawn replacement = MaidnoidPawnReplacementService.Replace(
                pawn,
                targetDef,
                beforeCommit: () =>
                    materials.Count == 0
                    || MaidnoidLineageUpgradeUtility.TryConsume(
                        payMap, materials),
                prepareReplacement: generated =>
                    EnsureMergedAbilities(generated, pair));
            if (replacement == null)
            {
                return null;
            }

            GetState(replacement)?.MarkUnlocked(showBaseAppearance);
            return replacement;
        }

        public static bool StartUpgradeJob(
            Pawn pawn,
            MaidnoidFormPair pair)
        {
            AcceptanceReport report = CanUpgrade(pawn, pair);
            Pawn overseer = pawn?.GetOverseer();
            JobDef jobDef = MaidnoidAdventuresDefOf
                .MaidnoidAdventures_RefitMaidnoidDecisive;
            if (!report.Accepted
                || overseer?.jobs == null
                || jobDef == null)
            {
                Messages.Message(
                    report.Accepted
                        ? "MaidnoidAdventures_LineageUpgrade_Failed".Translate()
                        : report.Reason,
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            Job job = JobMaker.MakeJob(jobDef, pawn);
            job.playerForced = true;
            return overseer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        public static bool ExecuteUpgrade(Pawn pawn)
        {
            MaidnoidFormPair pair = FindPair(pawn, out bool isDecisive);
            if (pair == null || isDecisive)
            {
                return false;
            }

            Dictionary<ThingDef, int> materials = MaterialCostFor(pair);
            Pawn result = Upgrade(
                pawn,
                pair,
                showBaseAppearance: pair.BaseDefName != "Mech_Sortie");
            if (result == null)
            {
                Messages.Message(
                    "MaidnoidAdventures_LineageUpgrade_Failed".Translate(),
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            TaggedString message = materials.Count > 0
                ? "MaidnoidAdventures_FormSwitch_IntegrateDoneMaterials"
                    .Translate(
                        result.LabelShortCap,
                        MaidnoidLineageUpgradeUtility
                            .FormatRequirements(materials))
                : "MaidnoidAdventures_FormSwitch_IntegrateDone"
                    .Translate(result.LabelShortCap);
            Messages.Message(
                message,
                result,
                MessageTypeDefOf.PositiveEvent,
                false);
            return true;
        }

        public static Comp_MaidnoidDecisiveFormState GetState(Pawn pawn)
        {
            return pawn?.TryGetComp<Comp_MaidnoidDecisiveFormState>();
        }

        public static void EnsureMergedAbilities(Pawn pawn)
        {
            MaidnoidFormPair pair = FindPair(pawn, out _);
            EnsureMergedAbilities(pawn, pair);
        }

        public static void EnsureMergedAbilities(
            Pawn pawn,
            MaidnoidFormPair pair)
        {
            if (pawn?.abilities == null || pair == null)
            {
                return;
            }

            AddKindAbilities(pawn, FindKindForName(pair.BaseDefName));
            AddKindAbilities(pawn, FindKindForName(pair.DecisiveDefName));

            // 중대 강하는 어느 PawnKind에도 직접 들어 있지 않고 원본 ST-01
            // 연결 헤디프가 별도로 부여한다. 차체 교체 뒤에도 5장 해금 권한을
            // 잃지 않도록 솔티 계보에만 명시적으로 합친다.
            if (pair.BaseDefName == "Mech_Sortie")
            {
                AbilityDef companyDrop = DefDatabase<AbilityDef>
                    .GetNamedSilentFail("Sortiecallthree");
                if (companyDrop != null
                    && pawn.abilities.GetAbility(companyDrop) == null)
                {
                    pawn.abilities.GainAbility(companyDrop);
                }
            }
        }

        public static PawnKindDef FindKindForName(string raceDefName)
        {
            return FindKindFor(
                DefDatabase<ThingDef>.GetNamedSilentFail(raceDefName));
        }

        private static void AddKindAbilities(Pawn pawn, PawnKindDef kind)
        {
            if (kind?.abilities == null)
            {
                return;
            }

            for (int index = 0; index < kind.abilities.Count; index++)
            {
                AbilityDef ability = kind.abilities[index];
                if (ability != null && pawn.abilities.GetAbility(ability) == null)
                {
                    pawn.abilities.GainAbility(ability);
                }
            }
        }

        private static PawnKindDef FindKindFor(ThingDef raceDef)
        {
            if (raceDef == null)
            {
                return null;
            }

            return DefDatabase<PawnKindDef>.AllDefsListForReading
                .FirstOrDefault(kind => kind?.race == raceDef);
        }

    }

    internal static class MaidnoidDecisiveFormSystem
    {
        public static void TryInstall(Harmony harmony)
        {
            System.Reflection.MethodInfo graphicFor = AccessTools.Method(
                typeof(PawnRenderNode_AnimalPart),
                nameof(PawnRenderNode_AnimalPart.GraphicFor));
            if (graphicFor == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Pawn body graphic hook was not found; "
                    + "decisive form integration was skipped.");
                return;
            }

            InjectStateComps();
            harmony.Patch(
                graphicFor,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidDecisiveFormSystem),
                    nameof(GraphicForPostfix)));
            LongEventHandler.ExecuteWhenFinished(MergeBaseComponents);
        }

        private static void InjectStateComps()
        {
            foreach (MaidnoidFormPair pair in MaidnoidFormSwitchUtility.AllPairs)
            {
                InjectStateComp(pair.BaseDefName);
                InjectStateComp(pair.DecisiveDefName);
            }
        }

        private static void InjectStateComp(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def?.race?.IsMechanoid != true)
            {
                return;
            }

            def.comps ??= new List<CompProperties>();
            if (!def.comps.Any(comp =>
                    comp is CompProperties_MaidnoidDecisiveFormState))
            {
                def.comps.Add(new CompProperties_MaidnoidDecisiveFormState());
            }
        }

        // 기본형 능력이 외부 ThingComp에 의존하는 경우 강화형에 없는
        // compClass만 합친다. 같은 클래스의 강화형 전용 설정은 우선한다.
        private static void MergeBaseComponents()
        {
            foreach (MaidnoidFormPair pair in MaidnoidFormSwitchUtility.AllPairs)
            {
                ThingDef baseDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    pair.BaseDefName);
                ThingDef decisiveDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    pair.DecisiveDefName);
                if (baseDef?.comps == null || decisiveDef == null)
                {
                    continue;
                }

                decisiveDef.comps ??= new List<CompProperties>();
                for (int index = 0; index < baseDef.comps.Count; index++)
                {
                    CompProperties source = baseDef.comps[index];
                    if (source?.compClass == null
                        || decisiveDef.comps.Any(existing =>
                            existing?.compClass == source.compClass))
                    {
                        continue;
                    }

                    decisiveDef.comps.Add(source);
                }
            }
        }

        // 1.6 메카 몸체의 Graphic만 기본형 것으로 바꾼다. 강화 차체의
        // 체력·대역폭·작업·능력과 실제 PawnDef는 그대로 유지된다.
        public static void GraphicForPostfix(
            PawnRenderNode_AnimalPart __instance,
            Pawn pawn,
            ref Graphic __result)
        {
            if (__instance?.Props?.tagDef != PawnRenderNodeTagDefOf.Body
                || pawn == null
                || pawn.Drawer?.renderer?.CurRotDrawMode != RotDrawMode.Fresh)
            {
                return;
            }

            Comp_MaidnoidDecisiveFormState state =
                MaidnoidFormSwitchUtility.GetState(pawn);
            MaidnoidFormPair pair = MaidnoidFormSwitchUtility.FindPair(
                pawn, out bool isDecisive);
            if (!isDecisive || state?.UseBaseAppearance != true || pair == null)
            {
                return;
            }

            PawnKindDef baseKind =
                MaidnoidFormSwitchUtility.FindKindForName(pair.BaseDefName);
            if (baseKind?.lifeStages.NullOrEmpty() != false)
            {
                return;
            }

            int stageIndex = Mathf.Clamp(
                pawn.ageTracker?.CurLifeStageIndex ?? 0,
                0,
                baseKind.lifeStages.Count - 1);
            Graphic graphic = baseKind.lifeStages[stageIndex]
                ?.bodyGraphicData?.Graphic;
            if (graphic == null)
            {
                return;
            }

            Color color = pawn.health?.hediffSet?.GetSkinColor(graphic.Color)
                ?? graphic.Color;
            Color colorTwo = pawn.health?.hediffSet?.GetSkinColor(graphic.ColorTwo)
                ?? graphic.ColorTwo;
            __result = graphic.GetColoredVersion(
                graphic.Shader, color, colorTwo);
        }
    }
}
