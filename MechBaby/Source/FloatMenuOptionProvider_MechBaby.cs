using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MechBaby
{
    // 메카노이드 우클릭 시 인공 자궁 관련 옵션을 추가하는 Provider.
    // 메카 무기 교체 모드와 동일한 패턴.
    public class FloatMenuOptionProvider_MechBaby : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;

        public override bool Applies(FloatMenuContext context)
        {
            // 선택된 폰이 콜로니스트 (메카나이터)면 활성
            return context.ValidSelectedPawns.Any(p => p.IsColonist);
        }

        public override bool TargetPawnValid(Pawn target, FloatMenuContext context)
        {
            return MechBabyValidator.IsValidMech(target);
        }

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn target, FloatMenuContext context)
        {
            if (!MechBabyValidator.IsValidMech(target)) yield break;

            // 도달 가능한 메카나이터 찾기
            Pawn worker = context.ValidSelectedPawns.FirstOrDefault(p =>
                p.IsColonist && p.CanReach(target, PathEndMode.Touch, Danger.Deadly));
            if (worker == null) yield break;

            // 메카나이터인지 확인 (마젤란의 통제관)
            Pawn overseer = target.GetOverseer();
            bool isOverseer = (overseer == worker);

            // ===== 아기 꺼내기 (출산 준비 완료 상태) =====
            HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
            bool isReadyToBirth = readyDef != null && target.health.hediffSet.HasHediff(readyDef);
            if (isReadyToBirth)
            {
                yield return BuildExtractBabyOption(target, worker, isOverseer);

                // 자궁 적출도 함께 내보낸다.
                //
                // 이전에는 여기서 바로 yield break 했다. 그런데 출산 준비 상태에서
                // 아기 꺼내기가 실패하는 조합(타 종족 혼혈 배아 등)에 걸리면
                // **선택지가 아기 꺼내기 하나뿐이고 그것이 계속 실패해 영구 막힘이 됐다.**
                // 적출은 자궁·배란·임신·출산준비 hediff 를 모두 지우므로 유일한 탈출구다.
                // 다른 옵션(이식, 주입, 러빙)은 출산 직전에 어울리지 않으므로 그대로 막는다.
                if (MechBabyValidator.HasWomb(target))
                {
                    yield return BuildRemoveWombOption(target, worker, isOverseer);
                }

                yield break;
            }

            // ===== 자궁 이식 =====
            // 연구 완료 여부를 여기서 걸러내지 않는다. 자궁은 상인에게서도 살 수 있어 연구 없이
            // 손에 들어올 수 있는데, 옵션을 통째로 숨기면 왜 이식이 안 되는지 알 방법이 없었다.
            // 판단은 BuildInstallWombOption 이 하며, 보여 줄 이유가 없으면 null 을 돌려준다.
            if (!MechBabyValidator.HasWomb(target) && !MechBabyValidator.IsPregnant(target))
            {
                FloatMenuOption installOption = BuildInstallWombOption(target, worker, isOverseer);
                if (installOption != null) yield return installOption;
            }

            // ===== 자궁 적출 =====
            //
            // 임신 중에도 보여 준다. 이전에는 임신 중이면 숨겼는데, 그 결과
            // **출산에 도달하지 못한 임신이 영구 막힘이 됐다.** 아기 꺼내기는 출산 준비
            // hediff 가 있어야 뜨고 자궁 적출은 임신 중이면 숨으니, 그 사이에 걸리면
            // 빠져나갈 방법이 아예 없다(커뮤니티 제보: 타 종족 혼혈 배아로 막힘).
            //
            // 임신 중 적출은 되돌릴 수 없으므로 라벨에 중단임을 밝히고 확인 창을 거친다.
            if (MechBabyValidator.HasWomb(target))
            {
                yield return BuildRemoveWombOption(target, worker, isOverseer);
            }
            // ===== 배아 이식 =====
            if (MechBabyValidator.HasWomb(target)
                && !MechBabyValidator.IsPregnant(target)
                && HasUsableEmbryo(worker, target))
            {
                yield return BuildImplantEmbryoOption(target, worker, isOverseer);
            }

            // ===== 정자 주입 =====
            if (MechBabyValidator.HasWomb(target)
                && MechBabyValidator.FertileNow(target)
                && !MechBabyValidator.IsPregnant(target))
            {
                yield return BuildInjectSpermOption(target, worker, isOverseer);
            }

            // ===== 사랑 나누기 =====
            if (!MechBabyValidator.IsPregnant(target))
            {
                if (MechBabyValidator.HasWomb(target))
                {
                    // 자궁 있음: 임신 시도는 아이의 아버지가 될 수 있는 메카나이터만, 임신 안 함은 모두 가능.
                    // 남성이 기본이지만, HAR 종족 설정이 여성도 수정 가능하다고 선언하면 그쪽도 허용한다.
                    if (HarReproductionBridge.CanSire(worker))
                    {
                        yield return BuildLovinOption(target, worker, isOverseer, tryForBaby: true);
                    }
                    yield return BuildLovinOption(target, worker, isOverseer, tryForBaby: false);
                }
                else
                {
                    // 자궁 없음: 일반 사랑만 (임신 불가)
                    yield return BuildLovinOption(target, worker, isOverseer, tryForBaby: false);
                }
            }
        }

        // ============================================================
        //  아기 꺼내기 옵션
        // ============================================================
        private FloatMenuOption BuildExtractBabyOption(Pawn mech, Pawn worker, bool isOverseer)
        {
            string label = "MechBaby_MenuExtractBaby".Translate(mech.LabelShort);

            if (!MechBabyValidator.IsDormant(mech))
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NeedsDormant".Translate() + ")",
                    null);
            }
            if (!isOverseer)
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NotOverseer".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(label, delegate
            {
                Job job = JobMaker.MakeJob(
                    DefDatabase<JobDef>.GetNamed("MechBaby_ExtractBaby"), mech);
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.High, null, mech);
        }

        // ============================================================
        //  자궁 이식 옵션
        // ============================================================
        private FloatMenuOption BuildInstallWombOption(Pawn mech, Pawn worker, bool isOverseer)
        {
            string label = "MechBaby_MenuInstallWomb".Translate(mech.LabelShort);

            // 연구 미완료: 이식할 자궁을 이미 확보한 플레이어에게만 이유를 붙여 보여 준다.
            // 자궁이 하나도 없으면 종전처럼 아무것도 표시하지 않아 메뉴를 어지럽히지 않는다.
            if (!MechBabyValidator.IsWombResearchDone())
            {
                if (!AnyWombItemOnMap(worker)) return null;
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NeedsWombResearch".Translate() + ")",
                    null);
            }

            // 사전 조건 확인
            if (!MechBabyValidator.IsDormant(mech))
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NeedsDormant".Translate() + ")",
                    null);
            }
            if (!isOverseer)
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NotOverseer".Translate() + ")",
                    null);
            }

            // 이식할 자궁이 맵에 없으면 대상을 고를 수 없다. 옵션을 눌러도 영원히 아무 일이 없으므로
            // 이유를 붙여 비활성으로 보여 준다.
            if (!AnyWombItemOnMap(worker))
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NoWombAvailable".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(label, delegate
            {
                // 자궁 아이템 선택 UI
                BeginTargetingWithHint(
                    GetWombItemTargetingParameters(),
                    "MechBaby_SelectWombItem",
                    delegate (LocalTargetInfo targetInfo)
                    {
                        Thing wombItem = targetInfo.Thing;
                        if (!worker.CanReach(wombItem, PathEndMode.ClosestTouch, Danger.Deadly)
                            || !worker.CanReserve(wombItem, 1, 1, null, false))
                        {
                            Messages.Message(
                                "MechBaby_CannotReach".Translate(),
                                mech, MessageTypeDefOf.RejectInput);
                            return;
                        }

                        Job job = JobMaker.MakeJob(
                            DefDatabase<JobDef>.GetNamed("MechBaby_DoInstallWomb"),
                            wombItem, mech);
                        job.count = 1;
                        worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    });
            }, MenuOptionPriority.High, null, mech);
        }

        // 이식 가능한 자궁 아이템 정의 목록. 티어가 늘어나도 자동으로 따라간다.
        private static List<ThingDef> _wombItemDefs;
        private static List<ThingDef> WombItemDefs
        {
            get
            {
                if (_wombItemDefs == null)
                {
                    _wombItemDefs = new List<ThingDef>();
                    foreach (ThingDef td in DefDatabase<ThingDef>.AllDefsListForReading)
                    {
                        if (td.HasModExtension<WombTierExtension>()) _wombItemDefs.Add(td);
                    }
                }
                return _wombItemDefs;
            }
        }

        // 이 맵에 자궁 아이템이 하나라도 있는지.
        // 전체 Thing 순회 대신 정의별 조회를 쓰므로 우클릭마다 불러도 부담이 없다.
        private static bool AnyWombItemOnMap(Pawn worker)
        {
            Map map = worker?.Map;
            if (map == null) return false;

            List<ThingDef> defs = WombItemDefs;
            for (int i = 0; i < defs.Count; i++)
            {
                if (map.listerThings.ThingsOfDef(defs[i]).Count > 0) return true;
            }
            return false;
        }

        private static bool AnySpermItemOnMap(Pawn worker)
        {
            Map map = worker?.Map;
            return map != null
                && map.listerThings
                    .ThingsOfDef(MechBabyDefOf.MechBaby_HumanSperm).Count > 0;
        }

        // 사랑 나누기에 쓸 수 있는 침대가 있는지. 조건은 대상 선택 판정과 같아야 한다.
        private static bool AnyUsableDoubleBed(Pawn worker)
        {
            Map map = worker?.Map;
            if (map == null) return false;

            List<Building> beds = map.listerBuildings.allBuildingsColonist;
            for (int i = 0; i < beds.Count; i++)
            {
                if (beds[i] is Building_Bed bed
                    && bed.SleepingSlotsCount >= 2
                    && !bed.Medical)
                {
                    return true;
                }
            }
            return false;
        }

        // 타게팅 진입 공통 처리.
        //   바닐라 Targeter 는 mouseAttachment 가 null 이면 근접 공격 아이콘을 그린다
        //   (TargeterOnGUI 의 `mouseAttachment ?? TexCommand.Attack`). 게다가 무엇을 고르라는 안내가
        //   없어서, 메뉴를 눌렀는데 커서만 공격 모양으로 바뀌고 아무 일도 없는 것처럼 보인다는 제보가 있었다.
        //   선택 대상 아이콘과 한 줄 안내를 함께 붙여 다음 행동이 무엇인지 드러낸다.
        private static void BeginTargetingWithHint(
            TargetingParameters parameters,
            string hintKey,
            Action<LocalTargetInfo> onChosen)
        {
            Messages.Message(
                hintKey.Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);

            Find.Targeter.BeginTargeting(
                parameters,
                onChosen,
                null,
                null,
                null,
                null,
                TexCommand.Install,
                true,
                null,
                null);
        }

        // ============================================================
        //  자궁 적출 옵션
        // ============================================================
        private FloatMenuOption BuildRemoveWombOption(Pawn mech, Pawn worker, bool isOverseer)
        {
            // 임신 중 적출은 임신 중단이다. 라벨부터 다르게 보여 주어야
            // 실수로 누르는 일이 없다.
            bool pregnant = MechBabyValidator.IsPregnant(mech);
            string label = pregnant
                ? "MechBaby_MenuRemoveWombPregnant".Translate(mech.LabelShort)
                : "MechBaby_MenuRemoveWomb".Translate(mech.LabelShort);

            if (!MechBabyValidator.IsDormant(mech))
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NeedsDormant".Translate() + ")",
                    null);
            }
            if (!isOverseer)
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NotOverseer".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(label, delegate
            {
                if (!pregnant)
                {
                    StartRemoveWomb(mech, worker);
                    return;
                }

                Find.WindowStack.Add(
                    Dialog_MessageBox.CreateConfirmation(
                        "MechBaby_RemoveWombPregnantConfirm".Translate(
                            mech.LabelShortCap),
                        delegate { StartRemoveWomb(mech, worker); },
                        destructive: true));
            }, MenuOptionPriority.High, null, mech);
        }

        private static void StartRemoveWomb(Pawn mech, Pawn worker)
        {
            Job job = JobMaker.MakeJob(
                DefDatabase<JobDef>.GetNamed("MechBaby_DoRemoveWomb"), mech);
            worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        // ============================================================
        //  배아 이식 옵션
        // ============================================================
        private FloatMenuOption BuildImplantEmbryoOption(Pawn mech, Pawn worker, bool isOverseer)
        {
            string label = "MechBaby_MenuImplantEmbryo".Translate(mech.LabelShort);

            if (!isOverseer)
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NotOverseer".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(label, delegate
            {
                BeginTargetingWithHint(
                    GetEmbryoItemTargetingParameters(),
                    "MechBaby_SelectEmbryoItem",
                    delegate (LocalTargetInfo targetInfo)
                    {
                        Thing embryoItem = targetInfo.Thing;
                        if (!worker.CanReach(embryoItem, PathEndMode.ClosestTouch, Danger.Deadly)
                            || !worker.CanReserve(embryoItem, 1, 1, null, false))
                        {
                            Messages.Message(
                                "MechBaby_CannotReach".Translate(),
                                mech, MessageTypeDefOf.RejectInput);
                            return;
                        }

                        Job job = JobMaker.MakeJob(
                            DefDatabase<JobDef>.GetNamed("MechBaby_DoImplantEmbryo"),
                            embryoItem, mech);
                        job.count = 1;
                        worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    });
            }, MenuOptionPriority.High, null, mech);
        }
        // ============================================================
        //  정자 주입 옵션
        // ============================================================
        private FloatMenuOption BuildInjectSpermOption(Pawn mech, Pawn worker, bool isOverseer)
        {
            string label = "MechBaby_MenuInjectSperm".Translate(mech.LabelShort);

            if (!isOverseer)
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NotOverseer".Translate() + ")",
                    null);
            }

            if (!AnySpermItemOnMap(worker))
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NoSpermAvailable".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(label, delegate
            {
                BeginTargetingWithHint(
                    GetSpermItemTargetingParameters(),
                    "MechBaby_SelectSpermItem",
                    delegate (LocalTargetInfo targetInfo)
                    {
                        Thing spermItem = targetInfo.Thing;
                        if (!worker.CanReach(spermItem, PathEndMode.ClosestTouch, Danger.Deadly)
                            || !worker.CanReserve(spermItem, 1, 1, null, false))
                        {
                            Messages.Message(
                                "MechBaby_CannotReach".Translate(),
                                mech, MessageTypeDefOf.RejectInput);
                            return;
                        }

                        Job job = JobMaker.MakeJob(
                            DefDatabase<JobDef>.GetNamed("MechBaby_DoInjectSperm"),
                            spermItem, mech);
                        job.count = 1;
                        worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    });
            }, MenuOptionPriority.High, null, mech);
        }

        // ============================================================
        //  타겟팅 파라미터
        // ============================================================
        private static TargetingParameters GetWombItemTargetingParameters()
        {
            return new TargetingParameters
            {
                canTargetItems = true,
                canTargetPawns = false,
                mapObjectTargetsMustBeAutoAttackable = false,
                validator = delegate (TargetInfo target)
                {
                    return target.HasThing && MechBabyValidator.IsValidWombItem(target.Thing);
                }
            };
        }

        // ============================================================
        //  사랑 나누기 옵션
        //  메카나이터가 더블 침대를 선택하고 메카와 함께 시간 보냄
        // ============================================================
        private FloatMenuOption BuildLovinOption(Pawn mech, Pawn worker, bool isOverseer, bool tryForBaby)
        {
            // 자궁 없는 메카에선 "임신 안 함" 라벨이 어색하므로 별도 키
            string labelKey;
            if (tryForBaby)
                labelKey = "MechBaby_MenuLovin";        // 임신 시도
            else if (MechBabyValidator.HasWomb(mech))
                labelKey = "MechBaby_MenuLovinNoBaby";  // 임신 안 함
            else
                labelKey = "MechBaby_MenuLovinPlain";   // 일반 (자궁 없음)
            string label = labelKey.Translate(mech.LabelShort);

            if (!isOverseer)
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NotOverseer".Translate() + ")",
                    null);
            }

            if (mech.Drafted)
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NeedsCalm".Translate() + ")",
                    null);
            }

            // 임신 시도는 배란 중에만 성립한다.
            // 판정부(JobDriver_LovinWithMech.ApplyResults)가 배란을 요구하는데 옵션은 자궁 유무만 봤기 때문에,
            // 배란 전에 아무리 시도해도 100% 실패하면서 플레이어는 이유를 알 수 없었다.
            // 여기서 이유를 붙여 비활성화하면 배란 주기를 기다려야 한다는 사실이 메뉴에서 바로 드러난다.
            if (tryForBaby && !MechBabyValidator.FertileNow(mech))
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NotOvulating".Translate() + ")",
                    null);
            }

            // 고를 침대가 없으면 대상 선택 단계에서 아무것도 클릭할 수 없다.
            if (!AnyUsableDoubleBed(worker))
            {
                return new FloatMenuOption(
                    label + " (" + "MechBaby_NoDoubleBed".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(label, delegate
            {
                BeginTargetingWithHint(
                    GetDoubleBedTargetingParameters(worker),
                    "MechBaby_SelectDoubleBed",
                    delegate (LocalTargetInfo targetInfo)
                    {
                        if (!(targetInfo.Thing is Building_Bed bed)) return;
                        if (!worker.CanReach(bed, PathEndMode.OnCell, Danger.Deadly))
                        {
                            Messages.Message(
                                "MechBaby_CannotReach".Translate(),
                                mech, MessageTypeDefOf.RejectInput);
                            return;
                        }

                        Job job = JobMaker.MakeJob(
                            DefDatabase<JobDef>.GetNamed("MechBaby_LovinWithMech"),
                            mech, bed);
                        // 명시적 임신 시도 여부를 job.count에 인코딩한다.
                        // 0이면 메카 연인의 관계 탭 접근 방식(없으면 일반)을 사용한다.
                        job.count = tryForBaby ? 1 : 0;
                        worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    });
            }, MenuOptionPriority.High, null, mech);
        }

        private static TargetingParameters GetDoubleBedTargetingParameters(Pawn worker)
        {
            return new TargetingParameters
            {
                canTargetBuildings = true,
                canTargetItems = false,
                canTargetPawns = false,
                mapObjectTargetsMustBeAutoAttackable = false,
                validator = delegate (TargetInfo target)
                {
                    if (!target.HasThing) return false;
                    if (!(target.Thing is Building_Bed bed)) return false;
                    // 2인 이상 침대만 허용
                    if (bed.SleepingSlotsCount < 2) return false;
                    // 의료용 침대 제외
                    if (bed.Medical) return false;
                    return true;
                }
            };
        }

        private static TargetingParameters GetSpermItemTargetingParameters()
        {
            return new TargetingParameters
            {
                canTargetItems = true,
                canTargetPawns = false,
                mapObjectTargetsMustBeAutoAttackable = false,
                validator = delegate (TargetInfo target)
                {
                    return target.HasThing && MechBabyValidator.IsValidSpermItem(target.Thing);
                }
            };
        }
        private static bool HasUsableEmbryo(Pawn worker, Pawn mech)
        {
            Map map = worker?.Map ?? mech?.Map;
            if (map == null) return false;

            if (map.listerThings == null) return false;

            // 다른 모드가 HumanEmbryo 를 상속한 배아 아이템을 따로 정의할 수 있으므로
            // defName 하나가 아니라 HumanEmbryo 계열 ThingDef 전부를 본다.
            List<ThingDef> embryoDefs = EmbryoDefs;
            for (int d = 0; d < embryoDefs.Count; d++)
            {
                List<Thing> embryos = map.listerThings.ThingsOfDef(embryoDefs[d]);
                for (int i = 0; i < embryos.Count; i++)
                {
                    Thing embryo = embryos[i];
                    if (!MechBabyValidator.IsValidEmbryoItem(embryo)) continue;
                    if (!worker.CanReach(embryo, PathEndMode.ClosestTouch, Danger.Deadly)) continue;
                    if (!worker.CanReserve(embryo, 1, 1, null, false)) continue;
                    return true;
                }
            }

            return false;
        }

        private static List<ThingDef> embryoDefs;

        private static List<ThingDef> EmbryoDefs
        {
            get
            {
                if (embryoDefs == null)
                {
                    embryoDefs = new List<ThingDef>();
                    foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
                    {
                        if (def.thingClass != null && typeof(HumanEmbryo).IsAssignableFrom(def.thingClass))
                            embryoDefs.Add(def);
                    }
                }
                return embryoDefs;
            }
        }
        private static TargetingParameters GetEmbryoItemTargetingParameters()
        {
            return new TargetingParameters
            {
                canTargetItems = true,
                canTargetPawns = false,
                mapObjectTargetsMustBeAutoAttackable = false,
                validator = delegate (TargetInfo target)
                {
                    return target.HasThing && MechBabyValidator.IsValidEmbryoItem(target.Thing);
                }
            };
        }
    }
}
