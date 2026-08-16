using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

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

            return true;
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
            PawnKindDef targetKind = FindKindFor(targetDef);
            if (targetKind == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] No PawnKindDef produces "
                    + pair.DecisiveDefName
                    + "; decisive upgrade aborted.");
                return null;
            }

            Pawn overseer = pawn.GetOverseer();
            MechanitorControlGroup group = pawn.GetMechControlGroup();
            IntVec3 position = pawn.Position;
            Map map = pawn.Map;
            Rot4 rotation = pawn.Rotation;
            Pawn replacement = PawnGenerator.GeneratePawn(
                new PawnGenerationRequest(
                    targetKind,
                    pawn.Faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    canGeneratePawnRelations: false,
                    colonistRelationChanceFactor: 0f));
            if (replacement == null)
            {
                return null;
            }

            EnsureMergedAbilities(replacement, pair);
            MaidnoidFormIdentity.Transfer(pawn, replacement);
            MechanitorUtility.ForceDisconnectMechFromOverseer(pawn);
            pawn.Destroy();
            GenSpawn.Spawn(replacement, position, map, rotation);

            if (overseer?.relations != null)
            {
                overseer.relations.AddDirectRelation(
                    PawnRelationDefOf.Overseer, replacement);
            }

            group?.Assign(replacement);
            GetState(replacement)?.MarkUnlocked(showBaseAppearance);
            PlayUpgradeEffects(replacement);
            return replacement;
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

        private static void PlayUpgradeEffects(Pawn pawn)
        {
            if (pawn?.Map == null)
            {
                return;
            }

            EffecterDef effect = DefDatabase<EffecterDef>.GetNamedSilentFail(
                "Skip_ExitNoDelay");
            if (effect != null)
            {
                Effecter spawned = effect.Spawn();
                var target = new TargetInfo(pawn.Position, pawn.Map);
                spawned.Trigger(target, target);
                spawned.Cleanup();
            }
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
            if (!(__instance is PawnRenderNode_AnimalPart_Body)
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
