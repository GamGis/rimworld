using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidCodex
{
    internal static class MaidnoidCodexRuntime
    {
        private const string MaidnoidAdventuresPackageId =
            "gg.maidnoidadventures";

        internal static bool MaidnoidAdventuresActive =>
            ModsConfig.IsActive(MaidnoidAdventuresPackageId);

        // 두 모드는 서로 다른 크기와 수록 범위를 가진 완전한 도감이다.
        // 메타데이터에서 상호 비호환을 선언하고, 사용자가 경고를 무시한 경우에도
        // 중복 버튼·기즈모·기록이 생기지 않도록 독립 도감만 휴면시킨다.
        internal static bool EnabledForCurrentGame =>
            !MaidnoidAdventuresActive;
    }

    [StaticConstructorOnStartup]
    internal static class MaidnoidCodexBootstrap
    {
        private const string HarmonyId = "gg.maidnoidcodex";

        static MaidnoidCodexBootstrap()
        {
            var harmony = new Harmony(HarmonyId);
            TryInstall("codex gizmo", () =>
                MaidnoidCodexGizmoPatches.TryInstall(harmony));
        }

        private static void TryInstall(string feature, Action installer)
        {
            try
            {
                installer();
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[Maidnoid Codex] Failed to install " + feature + ": "
                    + exception);
            }
        }
    }

    internal static class MaidnoidCodexGizmoPatches
    {
        private const int CodexGizmoGroupKey = 9137041;

        internal static void TryInstall(Harmony harmony)
        {
            MethodInfo getGizmos = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.GetGizmos),
                Type.EmptyTypes);
            if (getGizmos == null)
            {
                Log.Warning(
                    "[Maidnoid Codex] Pawn.GetGizmos was not found; "
                    + "the pawn command is disabled.");
                return;
            }

            harmony.Patch(
                getGizmos,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidCodexGizmoPatches),
                    nameof(GetGizmosPostfix)));
        }

        private static IEnumerable<Gizmo> GetGizmosPostfix(
            IEnumerable<Gizmo> values,
            Pawn __instance)
        {
            if (values != null)
            {
                foreach (Gizmo value in values)
                {
                    yield return value;
                }
            }

            if (!MaidnoidCodexRuntime.EnabledForCurrentGame
                || MaidnoidCodexMod.Settings?.showPawnGizmo != true
                || __instance?.Faction != Faction.OfPlayer
                || (!MaidnoidCodexCatalog.Contains(__instance.def?.defName)
                    && !MechanitorUtility.IsMechanitor(__instance)))
            {
                yield break;
            }

            string focusDefName =
                MaidnoidCodexCatalog.Contains(__instance.def?.defName)
                    ? __instance.def.defName
                    : null;

            yield return new Command_Action
            {
                defaultLabel = "MaidnoidCodex_Open".Translate(),
                defaultDesc = "MaidnoidCodex_OpenDesc".Translate(),
                icon = TexButton.Info,
                groupKey = CodexGizmoGroupKey,
                action = delegate
                {
                    MaidnoidCodexWindowUtility.Toggle(focusDefName);
                }
            };
        }
    }

    internal static class MaidnoidCodexWindowUtility
    {
        internal static void Toggle(string focusDefName = null)
        {
            if (!MaidnoidCodexRuntime.EnabledForCurrentGame
                || Find.WindowStack == null)
            {
                return;
            }

            var existing = Find.WindowStack
                .WindowOfType<Dialog_MaidnoidCodex>();
            if (existing != null)
            {
                if (!focusDefName.NullOrEmpty()
                    && existing.TryFocusEntry(focusDefName))
                {
                    return;
                }

                Find.WindowStack.TryRemove(typeof(Dialog_MaidnoidCodex));
                return;
            }

            Find.WindowStack.Add(new Dialog_MaidnoidCodex(focusDefName));
        }
    }

    public sealed class MainButtonWorker_MaidnoidCodex : MainButtonWorker
    {
        public override bool Visible =>
            base.Visible
            && MaidnoidCodexRuntime.EnabledForCurrentGame
            && MaidnoidCodexMod.Settings?.showMainButton == true;

        public override void Activate()
        {
            MaidnoidCodexWindowUtility.Toggle();
        }
    }
}
