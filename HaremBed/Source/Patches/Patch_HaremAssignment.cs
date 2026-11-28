using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace HaremBed.Patches
{
    internal static class HaremAssignmentUtility
    {
        public static Building_Bed BedFor(CompAssignableToPawn comp)
        {
            return comp?.parent as Building_Bed;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.MaxAssignedPawnsCount), MethodType.Getter)]
    public static class Patch_MaxAssignedPawnsCount
    {
        public static void Postfix(CompAssignableToPawn __instance, ref int __result)
        {
            Building_Bed bed = HaremAssignmentUtility.BedFor(__instance);
            if (Comp_HaremBed.IsHaremBed(bed))
                __result = HaremBedUtil.ConfiguredCapacity;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.TotalSlots), MethodType.Getter)]
    public static class Patch_TotalSlots
    {
        public static void Postfix(CompAssignableToPawn __instance, ref int __result)
        {
            Building_Bed bed = HaremAssignmentUtility.BedFor(__instance);
            if (Comp_HaremBed.IsHaremBed(bed))
                __result = HaremBedUtil.ConfiguredCapacity;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.HasFreeSlot), MethodType.Getter)]
    public static class Patch_HasFreeAssignmentSlot
    {
        public static void Postfix(CompAssignableToPawn __instance, ref bool __result)
        {
            Building_Bed bed = HaremAssignmentUtility.BedFor(__instance);
            if (Comp_HaremBed.IsHaremBed(bed))
                __result = __instance.AssignedPawnsForReading.Count < HaremBedUtil.ConfiguredCapacity;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn_Bed), nameof(CompAssignableToPawn_Bed.CanAssignTo))]
    public static class Patch_CanAssignToHaremBed
    {
        public static void Postfix(CompAssignableToPawn_Bed __instance, Pawn pawn, ref AcceptanceReport __result)
        {
            if (!__result.Accepted) return;
            Building_Bed bed = HaremAssignmentUtility.BedFor(__instance);
            Comp_HaremBed comp = bed?.GetComp<Comp_HaremBed>();
            if (comp != null && Comp_HaremBed.IsHaremBed(bed))
                __result = comp.CanAssignPawn(pawn);
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn_Bed), nameof(CompAssignableToPawn_Bed.IdeoligionForbids))]
    public static class Patch_HaremBedIdeologySharing
    {
        public static void Postfix(CompAssignableToPawn_Bed __instance, Pawn pawn, ref bool __result)
        {
            Building_Bed bed = HaremAssignmentUtility.BedFor(__instance);
            Comp_HaremBed comp = bed?.GetComp<Comp_HaremBed>();
            if (comp != null && Comp_HaremBed.IsHaremBed(bed) && comp.CanAssignPawn(pawn).Accepted)
                __result = false;
        }
    }

    [HarmonyPatch(typeof(Pawn_Ownership), nameof(Pawn_Ownership.ClaimBedIfNonMedical))]
    public static class Patch_ClaimHaremBed
    {
        private static readonly AccessTools.FieldRef<Pawn_Ownership, Pawn> PawnRef =
            AccessTools.FieldRefAccess<Pawn_Ownership, Pawn>("pawn");

        public static bool Prefix(Pawn_Ownership __instance, Building_Bed newBed, ref bool __result)
        {
            if (!Comp_HaremBed.IsHaremBed(newBed)) return true;
            Pawn pawn = PawnRef(__instance);
            Comp_HaremBed comp = newBed.GetComp<Comp_HaremBed>();
            if (pawn == null || comp == null) return true;
            if (comp.CanAssignPawn(pawn).Accepted) return true;
            __result = false;
            return false;
        }

        public static void Postfix(Pawn_Ownership __instance, Building_Bed newBed, bool __result)
        {
            if (!__result || !Comp_HaremBed.IsHaremBed(newBed)) return;
            Pawn pawn = PawnRef(__instance);
            newBed.GetComp<Comp_HaremBed>()?.NotifyOwnerAdded(pawn);
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo physicalSlots = AccessTools.PropertyGetter(
                typeof(Building_Bed), nameof(Building_Bed.SleepingSlotsCount));
            MethodInfo assignmentCapacity = AccessTools.Method(
                typeof(HaremBedUtil), nameof(HaremBedUtil.GetAssignmentCapacity));

            int replacements = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(physicalSlots))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = assignmentCapacity;
                    replacements++;
                }
                yield return instruction;
            }

            if (replacements != 1)
                Log.Error("[HaremBed] ClaimBedIfNonMedical capacity patch expected 1 target, found "
                    + replacements + ". Assignment overflow protection may not work.");
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.ForceRemovePawn))]
    public static class Patch_NotifyHaremOwnerRemoved
    {
        public static void Postfix(CompAssignableToPawn __instance, Pawn pawn)
        {
            Building_Bed bed = HaremAssignmentUtility.BedFor(__instance);
            bed?.GetComp<Comp_HaremBed>()?.NotifyOwnerRemoved(pawn);
        }
    }

    [HarmonyPatch]
    public static class Patch_HaremOwnerPhysicalSlot
    {
        public static MethodBase TargetMethod()
        {
            foreach (MethodInfo method in typeof(Building_Bed).GetMethods(
                BindingFlags.Instance | BindingFlags.Public))
            {
                ParameterInfo[] parameters = method.GetParameters();
                if (method.Name == nameof(Building_Bed.IsOwner) && parameters.Length == 2)
                    return method;
            }
            return null;
        }

        public static void Postfix(Building_Bed __instance, Pawn p, bool __result,
            ref int? assignedSleepingSlot)
        {
            if (__result && assignedSleepingSlot.HasValue && Comp_HaremBed.IsHaremBed(__instance))
                assignedSleepingSlot = HaremBedUtil.GetPhysicalSlotFor(__instance, p);
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetSleepingSlotPos))]
    public static class Patch_HaremSleepingSlotPosition
    {
        public static void Prefix(Building_Bed __instance, ref int index)
        {
            if (Comp_HaremBed.IsHaremBed(__instance))
                index = HaremBedUtil.NormalizePhysicalSlot(__instance, index);
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetFootSlotPos))]
    public static class Patch_HaremFootSlotPosition
    {
        public static void Prefix(Building_Bed __instance, ref int index)
        {
            if (Comp_HaremBed.IsHaremBed(__instance))
                index = HaremBedUtil.NormalizePhysicalSlot(__instance, index);
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetCurOccupantAt))]
    public static class Patch_HaremPileCellOccupancy
    {
        public static void Postfix(Building_Bed __instance, ref Pawn __result)
        {
            if (Comp_HaremBed.IsHaremBed(__instance))
                __result = null;
        }
    }

    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.TryRemoveDirectRelation))]
    public static class Patch_ReconcileHaremAfterRelationRemoved
    {
        private static readonly AccessTools.FieldRef<Pawn_RelationsTracker, Pawn> PawnRef =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, Pawn>("pawn");

        public static void Postfix(Pawn_RelationsTracker __instance, Pawn otherPawn, bool __result)
        {
            if (!__result) return;
            Pawn pawn = PawnRef(__instance);
            ReconcileBed(pawn?.ownership?.OwnedBed);
            Building_Bed otherBed = otherPawn?.ownership?.OwnedBed;
            if (otherBed != pawn?.ownership?.OwnedBed)
                ReconcileBed(otherBed);
        }

        // 바로 검사하지 않는다. 바닐라는 약혼할 때 연인 관계를 지운 뒤 약혼자 관계를,
        // 결혼할 때 약혼자 관계를 지운 뒤 배우자 관계를 넣는다. 그 사이에 검사하면
        // 잠깐 연인이 아닌 상대가 배정에서 빠지고, 미배정자는 하렘 침대에 스스로
        // 돌아올 수 없다. 다음 틱에 최종 관계를 보고 판정한다.
        private static void ReconcileBed(Building_Bed bed)
        {
            if (bed == null || !Comp_HaremBed.IsHaremBed(bed)) return;
            HaremBedUtil.GetManager(bed.Map)?.QueueReconcile(bed);
        }
    }
}
