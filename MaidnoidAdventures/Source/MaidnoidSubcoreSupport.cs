using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal sealed class MaidnoidSubcoreSupportOption
    {
        public string Label;
        public string Reply;
        public bool Enabled;
        public string DisabledReason;
        public Func<bool> TryApply;
    }

    internal interface IMaidnoidSubcoreSupportChannel
    {
        string CoreDefName { get; }
        bool Supports(Pawn recipient);
        void BuildOptions(
            Pawn giver,
            Pawn recipient,
            List<MaidnoidSubcoreSupportOption> options);
    }

    internal abstract class MaidnoidAbilityResetChannel
        : IMaidnoidSubcoreSupportChannel
    {
        public abstract string CoreDefName { get; }
        public abstract bool Supports(Pawn recipient);

        protected abstract IEnumerable<Pawn> CandidatePawns(
            Pawn giver,
            Pawn recipient);

        protected abstract bool AcceptAbility(Ability ability);

        public void BuildOptions(
            Pawn giver,
            Pawn recipient,
            List<MaidnoidSubcoreSupportOption> options)
        {
            foreach (Pawn pawn in CandidatePawns(giver, recipient))
            {
                List<Ability> abilities =
                    pawn?.abilities?.AllAbilitiesForReading;
                if (abilities == null)
                {
                    continue;
                }

                for (int index = 0; index < abilities.Count; index++)
                {
                    Ability ability = abilities[index];
                    if (!AcceptAbility(ability))
                    {
                        continue;
                    }

                    bool ready = ability.CooldownTicksRemaining > 0;
                    Ability capturedAbility = ability;
                    options.Add(new MaidnoidSubcoreSupportOption
                    {
                        Label =
                            "MaidnoidAdventures_SubcoreSupport_Ability"
                                .Translate(
                                    pawn.LabelShortCap,
                                    ability.def.LabelCap),
                        Reply = ready
                            ? "MaidnoidAdventures_SubcoreSupport_AbilityReply"
                                .Translate(
                                    pawn.LabelShortCap,
                                    ability.def.LabelCap)
                            : string.Empty,
                        Enabled = ready,
                        DisabledReason = ready
                            ? null
                            : "MaidnoidAdventures_SubcoreSupport_NotCooling"
                                .Translate(),
                        TryApply = delegate
                        {
                            if (!AcceptAbility(capturedAbility)
                                || capturedAbility.CooldownTicksRemaining <= 0)
                            {
                                return false;
                            }

                            capturedAbility.ResetCooldown();
                            return true;
                        }
                    });
                }
            }
        }
    }

    internal sealed class SortieSubcoreSupportChannel
        : MaidnoidAbilityResetChannel
    {
        private static readonly HashSet<string> SupportedAbilities =
            new HashSet<string>
            {
                "Sortiecallone",
                "Sortiecalltwo"
            };

        private const string CompanyDropAbility = "Sortiecallthree";

        public override string CoreDefName => "Subcorelion";

        public override bool Supports(Pawn recipient)
        {
            return SortieCoreUtility.IsSupportedSortie(recipient)
                && SortieCoreUtility.GetProgress(recipient)
                    ?.FullyRestored == true;
        }

        protected override IEnumerable<Pawn> CandidatePawns(
            Pawn giver,
            Pawn recipient)
        {
            yield return recipient;
        }

        protected override bool AcceptAbility(Ability ability)
        {
            string defName = ability?.def?.defName;
            if (defName.NullOrEmpty()
                || !MaidnoidSortieAbilityProgression.IsUnlocked(ability))
            {
                return false;
            }

            if (SupportedAbilities.Contains(defName))
            {
                return true;
            }

            return defName == CompanyDropAbility
                && MaidnoidSortieSpecialDispatch
                    .TryGetEligiblePendingKind(out _);
        }
    }

    internal sealed class AzurSubcoreSupportChannel
        : MaidnoidAbilityResetChannel
    {
        public override string CoreDefName => "SubcoreAzur";

        public override bool Supports(Pawn recipient)
        {
            return MaidnoidFormSwitchUtility.MatchesFamily(
                recipient,
                "Mech_Azurtrail");
        }

        protected override IEnumerable<Pawn> CandidatePawns(
            Pawn giver,
            Pawn recipient)
        {
            List<Pawn> pawns = recipient?.Map?.mapPawns
                ?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (pawns == null)
            {
                yield break;
            }

            for (int index = 0; index < pawns.Count; index++)
            {
                yield return pawns[index];
            }
        }

        protected override bool AcceptAbility(Ability ability)
        {
            string defName = ability?.def?.defName;
            if (!defName.NullOrEmpty()
                && defName.StartsWith(
                    "AT_Mech_FlyAwayReturn",
                    StringComparison.Ordinal))
            {
                return true;
            }

            List<AbilityComp> comps = ability?.comps;
            if (comps == null)
            {
                return false;
            }

            for (int index = 0; index < comps.Count; index++)
            {
                string typeName = comps[index]?.GetType().FullName;
                if (!typeName.NullOrEmpty()
                    && typeName.StartsWith(
                        "Azurtrail.CompAbilityEffect_FlyAwayReturn",
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal sealed class MarinaSubcoreSupportChannel
        : IMaidnoidSubcoreSupportChannel
    {
        public string CoreDefName => "SubcoreMarina";

        public bool Supports(Pawn recipient)
        {
            string defName = recipient?.def?.defName;
            return defName == "Mech_Marina"
                || defName == "Mech_MarinaX"
                || defName == "Mech_Phantomsail"
                || defName == "Mech_PhantomX";
        }

        public void BuildOptions(
            Pawn giver,
            Pawn recipient,
            List<MaidnoidSubcoreSupportOption> options)
        {
            Building_GravEngine engine = FindEngine(recipient?.Map);
            bool ready = engine != null;
            options.Add(new MaidnoidSubcoreSupportOption
            {
                Label =
                    "MaidnoidAdventures_SubcoreSupport_Gravship".Translate(),
                Reply = ready
                    ? "MaidnoidAdventures_SubcoreSupport_GravshipReply"
                        .Translate(recipient.LabelShortCap)
                    : string.Empty,
                Enabled = ready,
                DisabledReason = ready
                    ? null
                    : "MaidnoidAdventures_SubcoreSupport_NoGravCooldown"
                        .Translate(),
                TryApply = delegate
                {
                    Building_GravEngine current = FindEngine(recipient.Map);
                    if (current == null)
                    {
                        return false;
                    }

                    current.cooldownCompleteTick =
                        Find.TickManager.TicksGame;
                    return true;
                }
            });
        }

        private static Building_GravEngine FindEngine(Map map)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            return map?.listerBuildings
                ?.AllBuildingsColonistOfClass<Building_GravEngine>()
                .Where(engine => engine != null
                    && !engine.Destroyed
                    && engine.cooldownCompleteTick > now)
                .OrderByDescending(engine => engine.cooldownCompleteTick)
                .FirstOrDefault();
        }
    }

    internal sealed class VivianSubcoreSupportChannel
        : IMaidnoidSubcoreSupportChannel
    {
        public string CoreDefName => "Subcorevivian";

        public bool Supports(Pawn recipient)
        {
            return MaidnoidFormSwitchUtility.MatchesFamily(
                recipient,
                "Mech_Steelvivian");
        }

        public void BuildOptions(
            Pawn giver,
            Pawn recipient,
            List<MaidnoidSubcoreSupportOption> options)
        {
            AcceptanceReport report = CanCall(giver, recipient);
            options.Add(new MaidnoidSubcoreSupportOption
            {
                Label =
                    "MaidnoidAdventures_SubcoreSupport_SSMerchant".Translate(),
                Reply = report.Accepted
                    ? "MaidnoidAdventures_SubcoreSupport_SSMerchantReply"
                        .Translate(recipient.LabelShortCap)
                    : string.Empty,
                Enabled = report.Accepted,
                DisabledReason = report.Accepted ? null : report.Reason,
                TryApply = delegate
                {
                    AcceptanceReport current = CanCall(giver, recipient);
                    if (!current.Accepted)
                    {
                        return false;
                    }

                    IncidentParms parms = StorytellerUtility
                        .DefaultParmsNow(
                            IncidentCategoryDefOf.Misc,
                            recipient.Map);
                    parms.target = recipient.Map;
                    parms.traderKind = SSMerchantFlavor.TraderDef;
                    return IncidentDefOf.OrbitalTraderArrival.Worker
                        .TryExecute(parms);
                }
            });
        }

        private static AcceptanceReport CanCall(
            Pawn giver,
            Pawn recipient)
        {
            Map map = recipient?.Map;
            if (map == null || SSMerchantFlavor.TraderDef == null)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_SubcoreSupport_Unavailable"
                        .Translate());
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked) != true)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_SubcoreSupport_VivianLocked"
                        .Translate());
            }

            if (!MaidnoidAffinityProfiles.TryGet(
                    recipient,
                    out MaidnoidAffinityProfile profile)
                || MaidnoidAffinityUtility.Progress
                    ?.GetAffinity(profile, giver) < 70)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_SubcoreSupport_Affinity"
                        .Translate(70));
            }

            bool poweredComms = map.listerBuildings.allBuildingsColonist
                .Any(building => building.def.IsCommsConsole
                    && (building.GetComp<CompPowerTrader>() == null
                        || building.GetComp<CompPowerTrader>().PowerOn));
            if (!poweredComms)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_SubcoreSupport_NoComms"
                        .Translate());
            }

            if (map.passingShipManager.passingShips.Count >= 5)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_SubcoreSupport_OrbitFull"
                        .Translate());
            }

            if (map.passingShipManager.passingShips
                .OfType<TradeShip>()
                .Any(ship => ship.def == SSMerchantFlavor.TraderDef))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_SubcoreSupport_TraderPresent"
                        .Translate());
            }

            return true;
        }
    }

    internal static class MaidnoidSubcoreSupportUtility
    {
        private static readonly List<IMaidnoidSubcoreSupportChannel>
            Channels = new List<IMaidnoidSubcoreSupportChannel>
            {
                new SortieSubcoreSupportChannel(),
                new VivianSubcoreSupportChannel(),
                new MarinaSubcoreSupportChannel(),
                new AzurSubcoreSupportChannel()
            };

        internal static IMaidnoidSubcoreSupportChannel ChannelFor(
            Pawn recipient)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            MaidnoidOriginalRecord record =
                campaign?.FindOriginal(recipient);
            if (campaign?.IsScenario != true
                || record?.Pawn != recipient
                || record.State != MaidnoidOriginalState.Active)
            {
                return null;
            }

            for (int index = 0; index < Channels.Count; index++)
            {
                if (Channels[index].Supports(recipient))
                {
                    return Channels[index];
                }
            }

            return null;
        }

        internal static List<MaidnoidSubcoreSupportOption> OptionsFor(
            Pawn giver,
            Pawn recipient)
        {
            var options = new List<MaidnoidSubcoreSupportOption>();
            ChannelFor(recipient)?.BuildOptions(
                giver,
                recipient,
                options);
            return options;
        }

        internal static Thing FindReachableCore(
            Pawn giver,
            Pawn recipient)
        {
            IMaidnoidSubcoreSupportChannel channel =
                ChannelFor(recipient);
            ThingDef coreDef = channel == null
                ? null
                : DefDatabase<ThingDef>.GetNamedSilentFail(
                    channel.CoreDefName);
            List<Thing> cores = coreDef == null
                ? null
                : giver?.Map?.listerThings.ThingsOfDef(coreDef);
            if (cores == null)
            {
                return null;
            }

            for (int index = 0; index < cores.Count; index++)
            {
                Thing core = cores[index];
                if (core != null
                    && !core.Destroyed
                    && !core.IsForbidden(giver)
                    && giver.CanReserveAndReach(
                        core,
                        PathEndMode.ClosestTouch,
                        Danger.Deadly))
                {
                    return core;
                }
            }

            return null;
        }

        internal static string PortraitFor(Pawn recipient)
        {
            return MaidnoidAffinityProfiles.TryGet(
                    recipient,
                    out MaidnoidAffinityProfile profile)
                ? profile.PortraitPath
                : null;
        }
    }

    public sealed class FloatMenuOptionProvider_DeliverSupportSubcore
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            Pawn giver = context.FirstSelectedPawn;
            IMaidnoidSubcoreSupportChannel channel =
                MaidnoidSubcoreSupportUtility.ChannelFor(clickedPawn);
            if (giver?.Faction != Faction.OfPlayer
                || giver.RaceProps?.Humanlike != true
                || giver.RaceProps.IsMechanoid
                || clickedPawn?.Faction != Faction.OfPlayer
                || channel == null
                || !MaidnoidAffinityUtility.IsControllerOf(
                    giver,
                    clickedPawn))
            {
                yield break;
            }

            string label =
                "MaidnoidAdventures_SubcoreSupport_Give".Translate(
                    clickedPawn.LabelShortCap);
            List<MaidnoidSubcoreSupportOption> options =
                MaidnoidSubcoreSupportUtility.OptionsFor(
                    giver,
                    clickedPawn);
            if (!options.Any(option => option.Enabled))
            {
                string reason = options.FirstOrDefault(
                    option => !option.DisabledReason.NullOrEmpty())
                    ?.DisabledReason
                    ?? "MaidnoidAdventures_SubcoreSupport_NoTarget"
                        .Translate();
                yield return new FloatMenuOption(
                    label + " (" + reason + ")",
                    null);
                yield break;
            }

            Thing core = MaidnoidSubcoreSupportUtility.FindReachableCore(
                giver,
                clickedPawn);
            if (core == null)
            {
                ThingDef coreDef = DefDatabase<ThingDef>
                    .GetNamedSilentFail(channel.CoreDefName);
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_SubcoreSupport_NoCore"
                            .Translate(coreDef?.LabelCap ?? "?")
                        + ")",
                    null);
                yield break;
            }

            yield return new FloatMenuOption(
                label,
                delegate
                {
                    Thing current =
                        MaidnoidSubcoreSupportUtility.FindReachableCore(
                            giver,
                            clickedPawn);
                    if (current == null)
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(
                        MaidnoidAdventuresDefOf
                            .MaidnoidAdventures_DeliverSupportSubcore,
                        current,
                        clickedPawn);
                    job.count = 1;
                    giver.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                clickedPawn);
        }
    }

    public sealed class JobDriver_DeliverSupportSubcore : JobDriver
    {
        private const int TransferTicks = 240;

        private bool dialogueOpened;
        private bool choiceResolved;
        private bool applied;

        private Thing Core => job.GetTarget(TargetIndex.A).Thing;
        private Pawn Recipient => job.GetTarget(TargetIndex.B).Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(
                Core,
                job,
                1,
                1,
                null,
                errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(
                () => MaidnoidSubcoreSupportUtility.ChannelFor(
                    Recipient) == null);

            AddFinishAction(delegate(JobCondition _)
            {
                MaidnoidDeliveryUtility.ReleaseRecipient(
                    Recipient,
                    pawn);
            });

            yield return Toils_Goto.GotoThing(
                    TargetIndex.A,
                    PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(
                TargetIndex.A,
                false,
                false,
                false);
            yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                pawn,
                () => Recipient,
                1800,
                playerForced: true);
            yield return Toils_Goto.GotoThing(
                TargetIndex.B,
                PathEndMode.Touch);

            Toil transfer = Toils_General.Wait(
                TransferTicks,
                TargetIndex.B);
            transfer.WithProgressBarToilDelay(TargetIndex.B);
            transfer.handlingFacing = true;
            yield return transfer;

            Toil choose = ToilMaker.MakeToil(
                "ChooseSubcoreSupportChannel");
            choose.defaultCompleteMode = ToilCompleteMode.Never;
            choose.initAction = OpenDialogue;
            choose.tickAction = delegate
            {
                if (choiceResolved)
                {
                    ReadyForNextToil();
                }
            };
            yield return choose;

            Toil finish = ToilMaker.MakeToil(
                "FinishSubcoreSupport");
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            finish.initAction = delegate
            {
                if (!applied)
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            yield return finish;
        }

        private void OpenDialogue()
        {
            if (dialogueOpened)
            {
                return;
            }

            dialogueOpened = true;
            List<MaidnoidSubcoreSupportOption> supportOptions =
                MaidnoidSubcoreSupportUtility.OptionsFor(
                    pawn,
                    Recipient);
            if (!supportOptions.Any(option => option.Enabled)
                || Find.WindowStack == null)
            {
                choiceResolved = true;
                return;
            }

            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < supportOptions.Count; index++)
            {
                MaidnoidSubcoreSupportOption option =
                    supportOptions[index];
                choices.Add(new MaidnoidDialogueChoice(
                    option.Label,
                    option.Reply,
                    MaidnoidDialogueTone.Direct,
                    option.Enabled,
                    option.DisabledReason));
            }

            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "support."
                        + Recipient.thingIDNumber
                        + "."
                        + Find.TickManager.TicksGame,
                    Recipient.def.defName,
                    "MaidnoidAdventures_SubcoreSupport_Title".Translate(
                        Recipient.LabelShortCap),
                    "MaidnoidAdventures_SubcoreSupport_Intro".Translate(
                        pawn.LabelShortCap,
                        Core.LabelCap,
                        Recipient.LabelShortCap),
                    MaidnoidSubcoreSupportUtility.PortraitFor(Recipient),
                    choices,
                    delegate(int selected)
                    {
                        if (selected < 0
                            || selected >= supportOptions.Count)
                        {
                            choiceResolved = true;
                            return;
                        }

                        MaidnoidSubcoreSupportOption option =
                            supportOptions[selected];
                        Thing carried = pawn.carryTracker.CarriedThing;
                        if (!option.Enabled
                            || carried == null
                            || carried.Destroyed
                            || option.TryApply?.Invoke() != true)
                        {
                            Messages.Message(
                                "MaidnoidAdventures_SubcoreSupport_Failed"
                                    .Translate(),
                                Recipient,
                                MessageTypeDefOf.RejectInput,
                                false);
                            choiceResolved = true;
                            return;
                        }

                        Thing consumed = carried.SplitOff(1);
                        consumed.Destroy(DestroyMode.Vanish);
                        applied = true;
                        choiceResolved = true;
                        FleckMaker.ThrowMetaIcon(
                            Recipient.Position,
                            Recipient.Map,
                            FleckDefOf.Heart);
                        Messages.Message(
                            "MaidnoidAdventures_SubcoreSupport_Done"
                                .Translate(
                                    Recipient.LabelShortCap,
                                    option.Label),
                            new LookTargets(pawn, Recipient),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                    }));
        }
    }
}
