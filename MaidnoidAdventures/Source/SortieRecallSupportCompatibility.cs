using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Keeps SortieLion's temporary ability summons inside the recall battle,
    /// without taking a hard assembly dependency on the source mod.
    /// </summary>
    internal static class SortieRecallSupportCompatibility
    {
        private const string InjectorTypeName =
            "Silversol.Sortielion.MapComponent_SortiePostSpawnInjector";

        public static void TryInstall(Harmony harmony)
        {
            Type type = AccessTools.TypeByName(InjectorTypeName);
            if (type == null)
            {
                return;
            }

            PatchIfPresent(harmony, type, "Register");
            PatchIfPresent(harmony, type, "RegisterUniquePawnPostSpawn");
        }

        private static void PatchIfPresent(
            Harmony harmony,
            Type type,
            string methodName)
        {
            MethodInfo method = AccessTools.Method(type, methodName);
            if (method == null)
            {
                return;
            }

            harmony.Patch(
                method,
                postfix: new HarmonyMethod(
                    typeof(SortieRecallSupportCompatibility),
                    nameof(RegisterPostfix)));
        }

        private static void RegisterPostfix(Pawn pawn)
        {
            MaidnoidRecallMissionComponent.Get
                ?.TryRegisterTemporarySupport(pawn);
        }
    }
}
