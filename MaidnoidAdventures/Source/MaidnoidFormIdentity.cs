using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 형태 전환에서 새 폰으로 옮겨야 하는 것들.
    //
    // 폰을 교체하는 방식의 유일한 위험은 "같은 기체인데 남이 되어 버리는 것"이다.
    // 이름을 잃고, 관계가 끊기고, 쌓아 온 임무 진척이 사라지면 전환이 아니라 폐기가 된다.
    // 그래서 옮길 목록을 한곳에 모아 두고, 새 comp 나 hediff 가 생기면 여기만 고치게 한다.
    //
    // 반대로 옮기지 않는 것도 분명히 해 둔다.
    // 체력, 부상, 신체 부위 상태는 옮기지 않는다. 차체가 바뀌는 것이므로
    // 이전 차체의 손상을 새 차체가 물려받는 것이 오히려 부자연스럽다.
    internal static class MaidnoidFormIdentity
    {
        // 전환해도 유지되어야 하는 MA 진척 comp 목록.
        // 전부 `IMaidnoidPersonalMissionStatus` 를 구현하므로 그 인터페이스로 훑지 않고
        // 명시적으로 나열한다. 인터페이스로 훑으면 새 comp 가 조용히 딸려 와
        // 의도하지 않은 상태까지 복사될 수 있다.
        private static readonly Type[] CarriedCompTypes =
        {
            typeof(Comp_SortieCoreProgress),
            typeof(Comp_AzurMissionCommand),
            typeof(Comp_MarinaFleetProgress),
            typeof(Comp_VivianResearchProgress),
            typeof(Comp_MaidnoidPersona),
            typeof(Comp_MaidCorpsProtocolReceiver),
            typeof(Comp_MaidnoidDecisiveFormState),
        };

        // 선택적 원본 모드의 기본형 능력이 보관하는 상태. 타입을 직접 참조하면
        // 하드 의존성이 되므로 실제 ThingComp 타입의 전체 이름만 비교한다.
        private static readonly HashSet<string> CarriedExternalCompTypeNames =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "proj.vivian.CompSteelVivianTuningTracker",
                "SteelVivian.CompFlareswitch",
                "Azurtrail.CompFlyReturnPayload",
                "Azurtrail.CompFlyReturnCallTrader",
                "Azurtrail.CompFlyReturnCallQuest",
                // MechLovers의 주입 인격. 관계는 TransferRelations가 옮기지만 인격이
                // 빠지면 연애 대상 자격과 성격 패시브가 새 차체에서 사라진다.
                "MechLovers.Comp_MechPersonality",
            };

        // 전환해도 유지되어야 하는 hediff. 심각도까지 그대로 옮긴다.
        private static readonly string[] CarriedHediffDefNames =
        {
            "MaidnoidAdventures_SortieCoreResonance",
            // RimTalk의 비인간 화자 권한. 결전형 개조가 촉매를 다시 요구하거나
            // 같은 이름의 이전 폰만 대화 화자로 남기지 않게 새 차체로 옮긴다.
            "VocalLinkImplant",
        };

        public static void Transfer(
            Pawn from,
            Pawn to,
            bool transferOriginal = true)
        {
            if (from == null || to == null)
            {
                return;
            }

            TransferName(from, to);
            TransferAge(from, to);
            TransferHediffs(from, to);
            TransferComps(from, to);
            TransferAbilityState(from, to);
            TransferRelations(from, to);
            TransferPlayerSettings(from, to);
            // 남의 모드가 폰에 붙여 둔 것 중, 사용자가 직접 적어 둔 값은 옮긴다.
            MaidnoidRimTalkPersonaCarry.Transfer(from, to);
            if (transferOriginal)
            {
                MaidnoidCampaignUtility.Progress?.TransferOriginal(from, to);
            }
        }

        // 통합을 쿨다운·충전량 초기화 수단으로 쓸 수 없게 같은 능력의
        // 남은 사용 상태를 옮긴다. 결전형 고유 능력은 생성 당시 상태를 유지한다.
        private static void TransferAbilityState(Pawn from, Pawn to)
        {
            if (from.abilities == null || to.abilities == null)
            {
                return;
            }

            List<Ability> abilities = from.abilities.AllAbilitiesForReading;
            for (int index = 0; index < abilities.Count; index++)
            {
                Ability source = abilities[index];
                Ability target = source?.def == null
                    ? null
                    : to.abilities.GetAbility(source.def);
                if (target == null)
                {
                    continue;
                }

                target.maxCharges = source.maxCharges;
                target.RemainingCharges = source.RemainingCharges;
                target.lastCastTick = source.lastCastTick;
                int cooldown = source.CooldownTicksRemaining;
                if (cooldown > 0)
                {
                    target.StartCooldown(cooldown);
                }
            }
        }

        private static void TransferName(Pawn from, Pawn to)
        {
            if (from.Name != null)
            {
                to.Name = from.Name;
            }
        }

        // 함께 지낸 시간이 사라지지 않게 나이를 옮긴다.
        private static void TransferAge(Pawn from, Pawn to)
        {
            if (from.ageTracker == null || to.ageTracker == null)
            {
                return;
            }

            to.ageTracker.AgeBiologicalTicks = from.ageTracker.AgeBiologicalTicks;
            to.ageTracker.AgeChronologicalTicks =
                from.ageTracker.AgeChronologicalTicks;
        }

        private static void TransferHediffs(Pawn from, Pawn to)
        {
            if (from.health?.hediffSet == null || to.health == null)
            {
                return;
            }

            for (int index = 0; index < CarriedHediffDefNames.Length; index++)
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(
                    CarriedHediffDefNames[index]);
                if (def == null)
                {
                    continue;
                }

                Hediff source = from.health.hediffSet.GetFirstHediffOfDef(def);
                if (source == null)
                {
                    continue;
                }

                Hediff copy = HediffMaker.MakeHediff(def, to);
                copy.Severity = source.Severity;
                to.health.AddHediff(copy);
            }
        }

        // comp 상태는 Scribe 로 저장되므로 필드를 직접 베끼는 대신
        // 각 comp 가 제공하는 공개 경로를 쓴다. 공개 경로가 없으면 건너뛴다.
        private static void TransferComps(Pawn from, Pawn to)
        {
            for (int index = 0; index < CarriedCompTypes.Length; index++)
            {
                Type type = CarriedCompTypes[index];
                ThingComp source = FindComp(from, type);
                ThingComp target = FindComp(to, type);
                if (source == null || target == null)
                {
                    continue;
                }

                CopyCompState(source, target);
            }

            List<ThingComp> sourceComps = from.AllComps;
            if (sourceComps == null)
            {
                return;
            }

            for (int index = 0; index < sourceComps.Count; index++)
            {
                ThingComp source = sourceComps[index];
                Type type = source?.GetType();
                if (type == null
                    || !CarriedExternalCompTypeNames.Contains(type.FullName))
                {
                    continue;
                }

                ThingComp target = FindComp(to, type);
                if (target != null)
                {
                    CopyCompState(source, target);
                }
            }
        }

        // 같은 타입의 comp 끼리 인스턴스 필드를 그대로 옮긴다.
        // comp 마다 이전 메서드를 따로 두면 새 comp 가 생길 때마다 빠뜨리게 된다.
        private static void CopyCompState(ThingComp source, ThingComp target)
        {
            Type type = source.GetType();
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.DeclaredOnly;

            while (type != null && type != typeof(ThingComp))
            {
                foreach (System.Reflection.FieldInfo field
                         in type.GetFields(flags))
                {
                    if (field.IsLiteral || field.IsInitOnly)
                    {
                        continue;
                    }

                    try
                    {
                        field.SetValue(target, field.GetValue(source));
                    }
                    catch
                    {
                        // 옮길 수 없는 필드는 건너뛴다. 전환 자체를 막지는 않는다.
                    }
                }

                type = type.BaseType;
            }
        }

        private static ThingComp FindComp(Pawn pawn, Type type)
        {
            List<ThingComp> comps = pawn?.AllComps;
            if (comps == null)
            {
                return null;
            }

            for (int index = 0; index < comps.Count; index++)
            {
                if (comps[index] != null
                    && type.IsInstanceOfType(comps[index]))
                {
                    return comps[index];
                }
            }

            return null;
        }

        // 통제관 관계는 호출부가 다시 연결한다. 여기서는 그 외의 관계만 옮긴다.
        // 대표적으로 ML 의 연인 관계다. 이것이 끊기면 전환이 이별이 되어 버린다.
        private static void TransferRelations(Pawn from, Pawn to)
        {
            if (from.relations == null)
            {
                return;
            }

            if (to.relations == null)
            {
                to.relations = new Pawn_RelationsTracker(to);
            }

            var carried = new List<DirectPawnRelation>(
                from.relations.DirectRelations);
            for (int index = 0; index < carried.Count; index++)
            {
                DirectPawnRelation relation = carried[index];
                if (relation?.def == null
                    || relation.otherPawn == null
                    || relation.def == PawnRelationDefOf.Overseer)
                {
                    continue;
                }

                if (!to.relations.DirectRelationExists(
                        relation.def, relation.otherPawn))
                {
                    to.relations.AddDirectRelation(
                        relation.def, relation.otherPawn);
                }

                // Destroy는 사망 시 제거되는 관계만 정리한다. 이전 폰 쪽 관계를
                // 명시적으로 떼지 않으면 상대에게 옛 개체와 새 개체가 함께 남는다.
                from.relations.TryRemoveDirectRelation(
                    relation.def, relation.otherPawn);
            }
        }

        // 구역 제한처럼 플레이어가 직접 정한 설정은 유지한다.
        private static void TransferPlayerSettings(Pawn from, Pawn to)
        {
            if (from.playerSettings == null || to.playerSettings == null)
            {
                return;
            }

            to.playerSettings.AreaRestrictionInPawnCurrentMap =
                from.playerSettings.AreaRestrictionInPawnCurrentMap;
            to.playerSettings.medCare = from.playerSettings.medCare;
            to.playerSettings.hostilityResponse =
                from.playerSettings.hostilityResponse;
        }
    }
}
