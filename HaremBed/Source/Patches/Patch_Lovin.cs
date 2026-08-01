using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    /// <summary>
    /// 하렘침대는 같은 물리 슬롯을 여러 폰이 공유하도록 GetCurOccupantAt을 비운다.
    /// 바닐라 CurrentBed도 그 조회를 사용하므로, 실제 소유자가 침대 위에 누워 있으면
    /// 현재 침대 결과만 복구한다. 전역 탐색 없이 폰이 서 있는 한 칸만 확인한다.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_CurrentBed_HaremPile
    {
        public static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(RestUtility), nameof(RestUtility.CurrentBed),
                new[] { typeof(Pawn), typeof(int?).MakeByRefType() });
        }

        public static void Postfix(Pawn p, ref int? sleepingSlot, ref Building_Bed __result)
        {
            if (__result != null) return;

            Building_Bed bed = HaremBedUtil.GetCurrentHaremBed(p);
            if (bed == null) return;

            sleepingSlot = HaremBedUtil.NormalizePhysicalSlot(bed, p.thingIDNumber);
            __result = bed;
        }
    }

    /// <summary>
    /// 핵심 패치: LovePartnerRelationUtility.GetPartnerInMyBed
    /// 
    /// 바닐라 lovin' 흐름:
    /// 1. ThinkNode_ChancePerHour_Lovin.MtbHours → GetPartnerInMyBed()
    ///    → null이면 -1 반환 → 아예 안 돌아감
    /// 2. JobGiver_DoLovin.TryGiveJob → GetPartnerInMyBed()
    ///    → null이면 null 반환
    /// 3. JobDriver_Lovin → 파트너가 같은 침대로 와서 lovin'
    /// 
    /// 우리가 하는 것:
    /// GetPartnerInMyBed가 null 반환 시 → 같은 하렘침대 그룹에서 파트너 찾아 반환.
    /// → 바닐라 흐름 전체가 자연스럽게 작동.
    /// → 파트너가 initiator 침대로 걸어와서 바닐라 lovin'.
    /// → 다른 모드(VE Highmates, RotR 등) 완전 호환.
    /// </summary>
    [HarmonyPatch(typeof(LovePartnerRelationUtility), nameof(LovePartnerRelationUtility.GetPartnerInMyBed))]
    public static class Patch_GetPartnerInMyBed
    {
        public static void Postfix(Pawn pawn, ref Pawn __result)
        {
            // 바닐라가 같은 침대에서 파트너를 찾았으면 그대로
            if (__result != null) return;
            if (pawn == null) return;

            var bed = pawn.CurrentBed();
            if (bed == null) return;

            var group = HaremBedUtil.GetGroup(bed);
            if (group == null) return;

            // 하렘 그룹에 누운 연인 중 유효한 첫 번째 반환.
            // 현재 구조에서는 침대 하나가 그룹 하나이므로 같은 침대도 반드시 검사한다.
            for (int i = 0; i < group.beds.Count; i++)
            {
                var otherBed = group.beds[i];

                foreach (var occupant in otherBed.CurOccupants)
                {
                    if (occupant == null || occupant == pawn) continue;
                    if (!LovePartnerRelationUtility.LovePartnerRelationExists(pawn, occupant))
                        continue;

                    // 바닐라 DoLovin과 동일한 조건 체크
                    if (occupant.Dead || occupant.Downed) continue;
                    if (!occupant.health.capacities.CanBeAwake) continue;

                    __result = occupant;
                    return;
                }
            }
        }
    }

    /// <summary>
    /// 그룹 lovin' 부가 효과: 하트 이펙트 + RomanceOnTheRim 연애 욕구.
    /// Patch_Thoughts.cs의 GotSomeLovin 확산 시 호출됨.
    /// </summary>
    public static class GroupLovinUtil
    {
        private static bool _rotrChecked;
        private static bool _rotrAvailable;
        private static MethodInfo _gainRomanceNeed;
        private static FieldInfo _romanceGainFromLovin;

        public static void ApplyGroupLovinEffects(Pawn receiver, Pawn initiator, BedGroup group)
        {
            var partners = group.GetPartnersLyingInGroup(receiver);
            for (int i = 0; i < partners.Count; i++)
            {
                var partner = partners[i];
                if (partner == initiator) continue;

                if (partner.Spawned && partner.Map != null)
                    FleckMaker.ThrowMetaIcon(partner.Position, partner.Map, FleckDefOf.Heart);

                TryGainRomanceNeed(partner, receiver);
            }
        }

        private static void TryGainRomanceNeed(Pawn pawn, Pawn partner)
        {
            if (!_rotrChecked)
            {
                _rotrChecked = true;
                try
                {
                    var rotrAsm = FindAssembly("RomanceOnTheRim");
                    if (rotrAsm == null) { _rotrAvailable = false; return; }

                    var utilType = rotrAsm.GetType("RomanceOnTheRim.RomanceUtility");
                    if (utilType != null)
                    {
                        _gainRomanceNeed = utilType.GetMethod("GainRomanceNeed",
                            BindingFlags.Public | BindingFlags.Static,
                            null, new Type[] { typeof(Pawn), typeof(Pawn) }, null);
                        if (_gainRomanceNeed == null)
                            _gainRomanceNeed = utilType.GetMethod("GainRomanceNeed",
                                BindingFlags.Public | BindingFlags.Static);
                    }

                    if (_gainRomanceNeed == null)
                    {
                        var settingsType = rotrAsm.GetType("RomanceOnTheRim.RomanceOnTheRimModSettings");
                        if (settingsType != null)
                            _romanceGainFromLovin = settingsType.GetField("RomanceGainFromLovin",
                                BindingFlags.Public | BindingFlags.Static);
                    }

                    _rotrAvailable = (_gainRomanceNeed != null || _romanceGainFromLovin != null);
                    if (_rotrAvailable)
                        Log.Message("[HaremBed] RomanceOnTheRim detected — group lovin' will fill romance need.");
                }
                catch (Exception e)
                {
                    Log.Warning("[HaremBed] RomanceOnTheRim integration failed: " + e.Message);
                    _rotrAvailable = false;
                }
            }

            if (!_rotrAvailable) return;

            try
            {
                if (_gainRomanceNeed != null)
                {
                    var pc = _gainRomanceNeed.GetParameters().Length;
                    if (pc == 2) _gainRomanceNeed.Invoke(null, new object[] { pawn, partner });
                    else if (pc == 1) _gainRomanceNeed.Invoke(null, new object[] { pawn });
                    return;
                }
                if (_romanceGainFromLovin != null)
                {
                    float gain = (float)_romanceGainFromLovin.GetValue(null);
                    var needDef = DefDatabase<NeedDef>.GetNamedSilentFail("RomanceOnTheRim_Need_Romance");
                    if (needDef != null)
                    {
                        var need = pawn.needs?.TryGetNeed(needDef);
                        if (need != null) need.CurLevel += gain;
                    }
                }
            }
            catch { }
        }

        private static Assembly FindAssembly(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetName().Name == name) return asm;
            return null;
        }
    }
}
