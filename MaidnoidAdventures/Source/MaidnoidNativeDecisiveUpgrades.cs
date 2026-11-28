using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 원본 모드의 일회성 변환 재료는 그대로 소비하되, 오리지널 폰을
    // 삭제하고 새 개체를 만드는 부분만 MA의 정체성 계승 업그레이드로 바꾼다.
    internal static class MaidnoidNativeDecisiveUpgrades
    {
        public static void TryInstall(Harmony harmony)
        {
            TryInstallMarina(harmony);
            TryInstallVivian(harmony);
        }

        private static void TryInstallMarina(Harmony harmony)
        {
            Type compType = AccessTools.TypeByName("Stormmarina.CompUseSubcore");
            Type jobType = AccessTools.TypeByName("Stormmarina.JobDriver_UseSubcore");
            if (compType == null || jobType == null)
            {
                return;
            }

            PatchIfFound(
                harmony,
                AccessTools.Method(compType, "IsValidFormulaTarget"),
                postfix: nameof(FormulaTargetPostfix));
            PatchIfFound(
                harmony,
                AccessTools.Method(compType, "IsValidHightuneTarget"),
                postfix: nameof(HightuneTargetPostfix));
            PatchIfFound(
                harmony,
                AccessTools.Method(jobType, "ApplyFormula"),
                prefix: nameof(ApplyFormulaPrefix));
            PatchIfFound(
                harmony,
                AccessTools.Method(jobType, "ApplyHightune"),
                prefix: nameof(ApplyHightunePrefix));
        }

        private static void TryInstallVivian(Harmony harmony)
        {
            Type dialogType = AccessTools.TypeByName("proj.morgan.Dialog_MorganChoice");
            if (dialogType == null)
            {
                return;
            }

            PatchIfFound(
                harmony,
                AccessTools.Method(dialogType, "ConfirmVivianUpgrade"),
                prefix: nameof(ConfirmVivianUpgradePrefix));
        }

        private static void PatchIfFound(
            Harmony harmony,
            System.Reflection.MethodBase original,
            string prefix = null,
            string postfix = null)
        {
            if (original == null)
            {
                return;
            }

            harmony.Patch(
                original,
                prefix: prefix == null
                    ? null
                    : new HarmonyMethod(typeof(MaidnoidNativeDecisiveUpgrades), prefix),
                postfix: postfix == null
                    ? null
                    : new HarmonyMethod(typeof(MaidnoidNativeDecisiveUpgrades), postfix));
        }

        public static void FormulaTargetPostfix(Pawn mech, ref bool __result)
        {
            if (__result
                && IsScenarioOriginalBase(mech, "Mech_Marina")
                && !CanUseMarinaCore(mech, storm: true))
            {
                __result = false;
            }
        }

        public static void HightuneTargetPostfix(Pawn mech, ref bool __result)
        {
            if (__result
                && IsScenarioOriginalBase(mech, "Mech_Phantomsail")
                && !CanUseMarinaCore(mech, storm: false))
            {
                __result = false;
            }
        }

        public static bool ApplyFormulaPrefix(Pawn mech)
        {
            if (!IsScenarioOriginalBase(mech, "Mech_Marina"))
            {
                return mech?.def?.defName != "Mech_Marina"
                    || !TryCarryingReplace(mech, "Mech_MarinaX", "Hediff_Fomular");
            }

            Pawn upgraded = TryNativeUpgrade(
                mech,
                "Mech_Marina",
                "Hediff_Fomular");
            if (upgraded == null)
            {
                WarnUpgradeFailed(mech);
            }

            return false;
        }

        public static bool ApplyHightunePrefix(Pawn mech)
        {
            HediffDef hightune = DefDatabase<HediffDef>.GetNamedSilentFail(
                "Hediff_Hightune");
            bool secondCore = hightune != null
                && mech?.health?.hediffSet?.GetFirstHediffOfDef(hightune) != null;
            if (!IsScenarioOriginalBase(mech, "Mech_Phantomsail"))
            {
                return mech?.def?.defName != "Mech_Phantomsail"
                    || !secondCore
                    || !TryCarryingReplace(mech, "Mech_PhantomX", "Hediff_Hightune");
            }

            if (!secondCore)
            {
                return true;
            }

            Pawn upgraded = TryNativeUpgrade(
                mech,
                "Mech_Phantomsail",
                "Hediff_Hightune");
            if (upgraded == null)
            {
                WarnUpgradeFailed(mech);
            }

            return false;
        }

        public static bool ConfirmVivianUpgradePrefix(
            Pawn ___mechanitor,
            Thing ___item)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true)
            {
                return true;
            }

            Pawn vivian = FindScenarioOriginal("Mech_Steelvivian");
            if (vivian == null)
            {
                // 원본 창의 일반적인 "비비안 없음" 처리를 그대로 사용한다.
                return true;
            }

            MaidnoidFormPair pair =
                MaidnoidFormSwitchUtility.FindPairByBase("Mech_Steelvivian");
            if (!campaign.HasMilestone(MaidnoidMilestone.VivianFinalPrimerCompleted))
            {
                Messages.Message(
                    "MaidnoidAdventures_FormSwitch_VivianQuestRequired".Translate(),
                    vivian,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            AcceptanceReport report =
                MaidnoidFormSwitchUtility.CanUpgrade(vivian, pair);
            if (!report.Accepted)
            {
                Messages.Message(
                    report.Reason.NullOrEmpty()
                        ? "MaidnoidAdventures_FormSwitch_Unavailable".Translate()
                        : report.Reason,
                    vivian,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            if (___item == null || ___item.Destroyed || ___item.stackCount <= 0)
            {
                return false;
            }

            Pawn upgraded = MaidnoidFormSwitchUtility.Upgrade(
                vivian, pair, showBaseAppearance: false);
            if (upgraded == null)
            {
                WarnUpgradeFailed(vivian);
                return false;
            }

            ConsumeOne(___item);
            if (upgraded?.needs?.TryGetNeed<Need_MechEnergy>() is Need_MechEnergy energy)
            {
                energy.CurLevel = energy.MaxLevel;
            }

            return false;
        }

        private static bool CanUseMarinaCore(Pawn mech, bool storm)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            MarinaFleetProgressWorldComponent fleet =
                MarinaFleetProgressUtility.Progress;
            if (campaign?.HasMilestone(
                    MaidnoidMilestone.MarinaChapterPCompleted) != true
                || fleet == null
                || (storm
                    ? !fleet.StormRewardUnlocked
                    : !fleet.PhantomsailRewardUnlocked))
            {
                return false;
            }

            MaidnoidFormPair pair = MaidnoidFormSwitchUtility.FindPairByBase(
                storm ? "Mech_Marina" : "Mech_Phantomsail");
            return MaidnoidFormSwitchUtility.CanUpgrade(mech, pair).Accepted;
        }

        private static Pawn TryNativeUpgrade(
            Pawn mech,
            string baseDefName,
            string upgradeHediffDefName)
        {
            MaidnoidFormPair pair =
                MaidnoidFormSwitchUtility.FindPairByBase(baseDefName);
            Pawn upgraded = MaidnoidFormSwitchUtility.Upgrade(
                mech, pair, showBaseAppearance: false);
            if (upgraded == null)
            {
                return null;
            }

            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(
                upgradeHediffDefName);
            if (hediffDef != null && upgraded.health != null)
            {
                Hediff existing = upgraded.health.hediffSet
                    .GetFirstHediffOfDef(hediffDef);
                if (existing == null)
                {
                    existing = HediffMaker.MakeHediff(hediffDef, upgraded);
                    upgraded.health.AddHediff(existing);
                }

                existing.Severity = 1f;
            }

            MarinaFleetProgressUtility.ReconcileDecisiveSisterCore(upgraded);
            MarinaFleetProgressUtility.ScheduleFleetConnectionReconcile();
            return upgraded;
        }

        // 시나리오 오리지널이 아닌 일반 기체도 원본처럼 파괴 후 새로 만들면 이름·연결·
        // 관계·주입 인격이 사라지고 상대에게 옛 개체가 실종으로 남는다. 같은 신원 계승
        // 교체로 바꾼다. 교체가 커밋 전에 실패하면 false를 돌려 원본 처리에 맡긴다.
        private static bool TryCarryingReplace(
            Pawn mech,
            string targetKindDefName,
            string upgradeHediffDefName)
        {
            if (mech?.Spawned != true || mech.Faction != Faction.OfPlayer)
            {
                return false;
            }

            ThingDef targetDef = DefDatabase<PawnKindDef>
                .GetNamedSilentFail(targetKindDefName)?.race;
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(
                upgradeHediffDefName);
            if (targetDef == null)
            {
                return false;
            }

            Pawn upgraded = MaidnoidPawnReplacementService.Replace(
                mech,
                targetDef,
                prepareReplacement: generated =>
                {
                    if (hediffDef == null || generated.health == null)
                    {
                        return;
                    }

                    Hediff existing = generated.health.hediffSet
                        .GetFirstHediffOfDef(hediffDef);
                    if (existing == null)
                    {
                        existing = HediffMaker.MakeHediff(hediffDef, generated);
                        generated.health.AddHediff(existing);
                    }

                    existing.Severity = 1f;
                });
            return upgraded != null;
        }

        private static bool IsScenarioOriginalBase(
            Pawn pawn,
            string baseDefName)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            return campaign?.IsScenario == true
                && pawn?.def?.defName == baseDefName
                && campaign.IsOriginal(pawn);
        }

        private static Pawn FindScenarioOriginal(string baseDefName)
        {
            IEnumerable<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            foreach (Pawn pawn in pawns)
            {
                if (IsScenarioOriginalBase(pawn, baseDefName))
                {
                    return pawn;
                }
            }

            return null;
        }

        private static void ConsumeOne(Thing item)
        {
            if (item.stackCount > 1)
            {
                item.SplitOff(1).Destroy();
            }
            else
            {
                item.Destroy();
            }
        }

        private static void WarnUpgradeFailed(Pawn pawn)
        {
            Messages.Message(
                "MaidnoidAdventures_FormSwitch_Unavailable".Translate(),
                pawn,
                MessageTypeDefOf.RejectInput,
                false);
            Log.Warning(
                "[MaidnoidAdventures] Native decisive upgrade could not replace "
                + pawn?.LabelShortCap
                + "; the original destructive conversion was suppressed.");
        }
    }
}
