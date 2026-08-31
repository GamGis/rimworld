using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechBaby
{
    // ============================================================
    //  개발자 모드에서 배란을 즉시 여는 기즈모.
    //
    //  [왜 필요한가]
    //  배란 상태의 정본은 `MapComponent_MechOvulationTracker` 이고, 배란 Hediff 는 그 상태를
    //  화면에 보여 주는 표시일 뿐이다. 추적기는 5초(300틱)마다 돌면서 자기 주기와 어긋나는
    //  Hediff 를 걷어낸다. 그래서 개발자 도구로 배란 Hediff 를 직접 붙이면 다음 검사에서
    //  사라지고, 임신시키려면 계속 다시 붙여야 했다(커뮤니티 제보).
    //
    //  Hediff 를 존중하는 쪽으로 고치지 않은 이유: 그렇게 하면 배란 상태의 정본이 추적기와
    //  Hediff 두 군데가 되어, 이후 배란 관련 문제의 원인을 가리기 어려워진다. 대신 추적기의
    //  주기 자체를 지금으로 당겨, 추적기가 스스로 Hediff 를 붙이게 한다.
    //
    //  자궁 재이식으로는 대신할 수 없다. `RegisterFreshInstall` 은 시작 시각을
    //  `현재 + 한 주기` 로 두므로 오히려 한 주기를 미룬다.
    // ============================================================
    public class HediffCompProperties_ForceOvulation : HediffCompProperties
    {
        public HediffCompProperties_ForceOvulation()
        {
            compClass = typeof(HediffComp_ForceOvulation);
        }
    }

    public class HediffComp_ForceOvulation : HediffComp
    {
        public override IEnumerable<Gizmo> CompGetGizmos()
        {
            if (!DebugSettings.ShowDevGizmos) yield break;

            Pawn mech = Pawn;
            if (mech == null || mech.Map == null) yield break;

            // 배란 주기를 끈 설정에서는 주기 자체가 돌지 않으므로 의미가 없다.
            if (!MechBabyMod.OvulationCycleOn) yield break;

            // 이미 임신 중이면 배란을 열어도 할 수 있는 것이 없다.
            if (MechBabyValidator.IsPregnant(mech)) yield break;

            yield return new Command_Action
            {
                defaultLabel = "DEV: " + "MechBaby_Dev_ForceOvulation".Translate(),
                defaultDesc = "MechBaby_Dev_ForceOvulation_Desc".Translate(),
                action = delegate
                {
                    MapComponent_MechOvulationTracker tracker =
                        mech.Map?.GetComponent<MapComponent_MechOvulationTracker>();
                    if (tracker == null)
                    {
                        Messages.Message(
                            "MechBaby_Dev_ForceOvulationFailed".Translate(mech.LabelShort),
                            mech, MessageTypeDefOf.RejectInput, false);
                        return;
                    }

                    tracker.ForceOvulationNow(mech);
                },
            };
        }
    }
}
