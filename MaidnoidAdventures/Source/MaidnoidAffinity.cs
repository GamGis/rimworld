using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal enum MaidnoidConversationTopic
    {
        Greeting = 0,
        SmallTalk = 1,
        Work = 2,
        Personal = 3
    }

    internal enum MaidnoidExclusiveStatus
    {
        None = 0,
        Active = 1,
        Inactive = 2
    }

    internal sealed class MaidnoidAffinityProfile
    {
        public readonly string IdentityKey;
        public readonly string DisplayKey;
        public readonly string DialogueKey;
        public readonly string PortraitPath;

        public string DisplayName =>
            ("MaidnoidAdventures_Affinity_Name_"
                + DisplayKey).Translate();

        public string ConversationOption =>
            ("MaidnoidAdventures_Affinity_Conversation_"
                + DisplayKey).Translate();

        public MaidnoidAffinityProfile(
            string identityKey,
            string dialogueKey,
            string portraitPath)
            : this(
                identityKey,
                dialogueKey,
                dialogueKey,
                portraitPath)
        {
        }

        public MaidnoidAffinityProfile(
            string identityKey,
            string displayKey,
            string dialogueKey,
            string portraitPath)
        {
            IdentityKey = identityKey;
            DisplayKey = displayKey;
            DialogueKey = dialogueKey;
            PortraitPath = portraitPath;
        }
    }

    internal static class MaidnoidAffinityProfiles
    {
        private static readonly Dictionary<string, MaidnoidAffinityProfile>
            Profiles = new Dictionary<string, MaidnoidAffinityProfile>
            {
                {
                    "Mech_Steelvivian",
                    new MaidnoidAffinityProfile(
                        "Vivian",
                        "Vivian",
                        "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south")
                },
                {
                    "Mech_VivianX",
                    new MaidnoidAffinityProfile(
                        "Vivian",
                        "Vivian",
                        "Things/Pawn/Mechanoid/VivianX/VivianX_south")
                },
                {
                    "Mech_Grace",
                    new MaidnoidAffinityProfile(
                        "Grace",
                        "Grace",
                        "Things/Pawn/Mechanoid/Grace/Grace_south")
                },
                {
                    "Mech_CChariot",
                    new MaidnoidAffinityProfile(
                        "CinderChariot",
                        "CinderChariot",
                        "Things/Pawn/Mechanoid/Chariot/Chariot_south")
                },
                {
                    "Mech_TechRegina",
                    new MaidnoidAffinityProfile(
                        "TechRegina",
                        "TechRegina",
                        "Things/Pawn/Mechanoid/TechRegina/TechRegina_south")
                },
                {
                    "Mech_Magna",
                    new MaidnoidAffinityProfile(
                        "MagnaFortress",
                        "Magna",
                        "Things/Pawn/Mechanoid/Magna/Magna_south")
                },
                {
                    "Mech_Morgan",
                    new MaidnoidAffinityProfile(
                        "Morgan",
                        "Morgan",
                        "Things/Pawn/Mechanoid/Morgan/Morgan_south")
                },
                {
                    "Mech_Chaser",
                    new MaidnoidAffinityProfile(
                        "Chaser",
                        "Chaser",
                        "Things/Pawn/Mechanoid/Chaser/Chaser_south")
                },
                {
                    "Mech_Sortie",
                    new MaidnoidAffinityProfile(
                        "SortieLion",
                        "Sortie",
                        "Things/Pawn/Mechanoid/Sortie/Sortie_south")
                },
                {
                    "Mech_SortieBuster",
                    new MaidnoidAffinityProfile(
                        "SortieLion",
                        "SortieBuster",
                        "Things/Pawn/Mechanoid/SortieBuster/SortieBuster_south")
                },
                {
                    "Mech_Azurtrail",
                    new MaidnoidAffinityProfile(
                        "Azurtrail",
                        "Azur",
                        "Things/Pawn/Mechanoid/Azurtrail/Azurtrail_south")
                },
                {
                    "Mech_Shepherdi",
                    new MaidnoidAffinityProfile(
                        "Shepherdi",
                        "Shepherdi",
                        "Things/Pawn/Mechanoid/Shepherdi/Shepherdi_south")
                },
                {
                    "Mech_Magellan",
                    new MaidnoidAffinityProfile(
                        "Magellan",
                        "Magellan",
                        "Things/Pawn/Mechanoid/Magellan/Magellan_south")
                },
                {
                    "Mech_DARaven",
                    new MaidnoidAffinityProfile(
                        "Azurtrail",
                        "DaggerRaven",
                        "Things/Pawn/Mechanoid/DARaven/DARaven_south")
                },
                {
                    "Mech_Marina",
                    new MaidnoidAffinityProfile(
                        "Stormmarina",
                        "Marina",
                        "Things/Pawn/Mechanoid/Marina/Marina_south")
                },
                {
                    "Mech_MarinaX",
                    new MaidnoidAffinityProfile(
                        "Stormmarina",
                        "Marina",
                        "Things/Pawn/Mechanoid/MarinaX/MarinaX_south")
                },
                {
                    "Mech_Phantomsail",
                    new MaidnoidAffinityProfile(
                        "Phantomsail",
                        "Phantom",
                        "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south")
                },
                {
                    "Mech_PhantomX",
                    new MaidnoidAffinityProfile(
                        "Phantomsail",
                        "Phantom",
                        "Things/Pawn/Mechanoid/PhantiX/PhantiX_south")
                },
                {
                    "Mech_Seiren",
                    new MaidnoidAffinityProfile(
                        "Seiren",
                        "Seiren",
                        "Things/Pawn/Mechanoid/Seiren/Seiren_south")
                }
            };

        public static bool TryGet(
            Pawn pawn,
            out MaidnoidAffinityProfile profile)
        {
            profile = null;
            string physicalDefName = pawn?.def?.defName;
            if (physicalDefName.NullOrEmpty()
                || !Profiles.TryGetValue(
                    physicalDefName,
                    out MaidnoidAffinityProfile physicalProfile))
            {
                return false;
            }

            string narrativeDefName = MaidnoidNarrativeIdentity
                .ProfileDefNameFor(pawn);
            MaidnoidAffinityProfile narrativeProfile = physicalProfile;
            if (narrativeDefName != physicalDefName)
            {
                Profiles.TryGetValue(
                    narrativeDefName,
                    out narrativeProfile);
                narrativeProfile ??= physicalProfile;
            }

            MaidnoidAffinityProfile displayProfile = physicalProfile;
            MaidnoidFormPair pair = MaidnoidFormSwitchUtility.FindPair(
                pawn,
                out bool isDecisive);
            if (isDecisive
                && pair != null
                && MaidnoidFormSwitchUtility.GetState(pawn)
                    ?.UseBaseAppearance == true
                && Profiles.TryGetValue(
                    pair.BaseDefName,
                    out MaidnoidAffinityProfile baseProfile))
            {
                displayProfile = baseProfile;
            }

            // 대사 인격과 화면 외형을 따로 고른다. 시나리오 결전형은
            // 기본 인격을 유지하면서도 플레이어가 고른 현재 외형을 따른다.
            profile = new MaidnoidAffinityProfile(
                physicalProfile.IdentityKey,
                displayProfile.DisplayKey,
                narrativeProfile.DialogueKey,
                displayProfile.PortraitPath);
            return true;
        }
    }

    public sealed class MaidnoidAffinityRecord : IExposable
    {
        public string IdentityKey;
        public int ColonistThingId;
        public string ColonistLabel;
        public int Affinity;
        public int LastAffinityGainTick = -GenDate.TicksPerDay;
        public int LastLeisureTick = -GenDate.TicksPerDay;
        public int ConversationCount;
        public int LeisureCount;

        public void ExposeData()
        {
            Scribe_Values.Look(ref IdentityKey, "identityKey");
            Scribe_Values.Look(ref ColonistThingId, "colonistThingId", -1);
            Scribe_Values.Look(ref ColonistLabel, "colonistLabel");
            Scribe_Values.Look(ref Affinity, "affinity", 0);
            Scribe_Values.Look(
                ref LastAffinityGainTick,
                "lastAffinityGainTick",
                -GenDate.TicksPerDay);
            Scribe_Values.Look(
                ref LastLeisureTick,
                "lastLeisureTick",
                -GenDate.TicksPerDay);
            Scribe_Values.Look(
                ref ConversationCount,
                "conversationCount",
                0);
            Scribe_Values.Look(
                ref LeisureCount,
                "leisureCount",
                0);
        }
    }

    public sealed class MaidnoidExclusiveBondRecord : IExposable
    {
        public string IdentityKey;
        public int ColonistThingId = -1;
        public string ColonistLabel;
        public int EstablishedTick;

        public void ExposeData()
        {
            Scribe_Values.Look(ref IdentityKey, "identityKey");
            Scribe_Values.Look(
                ref ColonistThingId,
                "colonistThingId",
                -1);
            Scribe_Values.Look(ref ColonistLabel, "colonistLabel");
            Scribe_Values.Look(
                ref EstablishedTick,
                "establishedTick",
                0);
        }
    }

    internal sealed class MaidnoidAffinityConversation
    {
        public readonly int Affinity;
        public readonly int Gain;
        public readonly string Response;

        public MaidnoidAffinityConversation(
            int affinity,
            int gain,
            string response)
        {
            Affinity = affinity;
            Gain = gain;
            Response = response ?? string.Empty;
        }
    }

    public sealed class MaidnoidAffinityWorldComponent : WorldComponent
    {
        private const int DailyAffinityGain = 2;

        private List<MaidnoidAffinityRecord> records =
            new List<MaidnoidAffinityRecord>();
        private List<MaidnoidExclusiveBondRecord> exclusiveBonds =
            new List<MaidnoidExclusiveBondRecord>();

        public MaidnoidAffinityWorldComponent(World world) : base(world)
        {
        }

        internal int GetAffinity(
            MaidnoidAffinityProfile profile,
            Pawn colonist)
        {
            if (profile == null || colonist == null)
            {
                return 0;
            }

            return FindRecord(
                profile.IdentityKey,
                colonist.thingIDNumber)?.Affinity ?? 0;
        }

        internal bool SetAffinityForDebug(
            MaidnoidAffinityProfile profile,
            Pawn namedMaidnoid,
            Pawn colonist,
            int affinity)
        {
            if (profile == null
                || namedMaidnoid == null
                || colonist == null
                || !MaidnoidAffinityUtility.IsControllerOf(
                    colonist,
                    namedMaidnoid))
            {
                return false;
            }

            MaidnoidAffinityRecord record = GetOrCreate(
                profile,
                colonist);
            int currentTick = Find.TickManager?.TicksGame ?? 0;
            record.Affinity = Math.Max(0, Math.Min(100, affinity));
            record.ColonistLabel = colonist.LabelShortCap;

            // 임계값 대사를 확인하려고 값을 맞춘 직후 일반 대화나 여가로
            // 수치가 다시 오르지 않도록, 오늘의 상승 기회만 사용 처리한다.
            record.LastAffinityGainTick = currentTick;
            record.LastLeisureTick = currentTick;
            return true;
        }

        internal bool CanGainAffinityToday(
            MaidnoidAffinityProfile profile,
            Pawn colonist)
        {
            MaidnoidAffinityRecord record = FindRecord(
                profile?.IdentityKey,
                colonist?.thingIDNumber ?? -1);
            if (record == null)
            {
                return true;
            }

            int currentTick = Find.TickManager?.TicksGame ?? 0;
            return currentTick - record.LastAffinityGainTick
                >= GenDate.TicksPerDay;
        }

        internal MaidnoidAffinityConversation Converse(
            MaidnoidAffinityProfile profile,
            Pawn namedMaidnoid,
            Pawn colonist,
            MaidnoidConversationTopic topic)
        {
            if (!MaidnoidAffinityUtility.IsControllerOf(
                    colonist,
                    namedMaidnoid))
            {
                return null;
            }

            MaidnoidAffinityRecord record = GetOrCreate(
                profile,
                colonist);
            int currentTick = Find.TickManager?.TicksGame ?? 0;
            int gain = 0;
            if (record.Affinity < 100
                && currentTick - record.LastAffinityGainTick
                    >= GenDate.TicksPerDay)
            {
                gain = Math.Min(
                    DailyAffinityGain,
                    100 - record.Affinity);
                record.Affinity += gain;
                record.LastAffinityGainTick = currentTick;
            }

            record.ConversationCount++;
            record.ColonistLabel = colonist.LabelShortCap;

            string band = record.Affinity >= 70
                ? "High"
                : record.Affinity >= 30
                    ? "Mid"
                    : "Low";
            string responseKey =
                "MaidnoidAdventures_Affinity_"
                + profile.DialogueKey
                + "_"
                + topic
                + "_"
                + band;
            string response = responseKey.Translate(
                colonist.LabelShortCap,
                PhantomOlderSisterTerm(profile, colonist));

            MaidnoidDialogueMemoryUtility.Record(
                "affinity."
                    + profile.IdentityKey
                    + "."
                    + colonist.thingIDNumber,
                namedMaidnoid?.def?.defName,
                (int)topic,
                ToneFor(topic));

            return new MaidnoidAffinityConversation(
                record.Affinity,
                gain,
                response);
        }

        internal static string PhantomOlderSisterTerm(
            MaidnoidAffinityProfile profile,
            Pawn colonist)
        {
            if (profile?.IdentityKey != "Phantomsail")
            {
                return string.Empty;
            }

            return colonist?.gender == Gender.Male
                ? "MaidnoidAdventures_Phantom_OlderSister_Male".Translate()
                : "MaidnoidAdventures_Phantom_OlderSister_Female".Translate();
        }

        internal bool CanSpendTimeToday(
            MaidnoidAffinityProfile profile,
            Pawn colonist)
        {
            MaidnoidAffinityRecord record = FindRecord(
                profile?.IdentityKey,
                colonist?.thingIDNumber ?? -1);
            if (record == null)
            {
                return true;
            }

            int currentTick = Find.TickManager?.TicksGame ?? 0;
            return currentTick - record.LastLeisureTick
                >= GenDate.TicksPerDay;
        }

        internal int CompleteLeisure(
            MaidnoidAffinityProfile profile,
            Pawn colonist)
        {
            if (profile == null || colonist == null)
            {
                return 0;
            }

            MaidnoidAffinityRecord record = GetOrCreate(
                profile,
                colonist);
            int currentTick = Find.TickManager?.TicksGame ?? 0;
            int gain = 0;
            if (record.Affinity < 100
                && currentTick - record.LastLeisureTick
                    >= GenDate.TicksPerDay)
            {
                gain = Math.Min(4, 100 - record.Affinity);
                record.Affinity += gain;
                record.LastLeisureTick = currentTick;
            }

            record.LeisureCount++;
            record.ColonistLabel = colonist.LabelShortCap;
            return gain;
        }

        internal MaidnoidExclusiveBondRecord GetExclusiveBond(
            MaidnoidAffinityProfile profile)
        {
            return profile == null
                ? null
                : exclusiveBonds.Find(
                    record => record?.IdentityKey
                        == profile.IdentityKey);
        }

        internal MaidnoidExclusiveStatus GetExclusiveStatus(
            MaidnoidAffinityProfile profile,
            Pawn namedMaidnoid,
            Pawn colonist)
        {
            MaidnoidExclusiveBondRecord record =
                GetExclusiveBond(profile);
            if (record == null)
            {
                return MaidnoidExclusiveStatus.None;
            }

            return colonist != null
                    && record.ColonistThingId
                        == colonist.thingIDNumber
                    && MaidnoidAffinityUtility.IsControllerOf(
                        colonist,
                        namedMaidnoid)
                ? MaidnoidExclusiveStatus.Active
                : MaidnoidExclusiveStatus.Inactive;
        }

        internal bool TryConfirmExclusiveBond(
            MaidnoidAffinityProfile profile,
            Pawn namedMaidnoid,
            Pawn colonist)
        {
            if (profile == null
                || namedMaidnoid == null
                || colonist == null
                || GetAffinity(profile, colonist) < 70
                || !MaidnoidAffinityUtility.IsControllerOf(
                    colonist,
                    namedMaidnoid))
            {
                return false;
            }

            MaidnoidExclusiveBondRecord record =
                GetExclusiveBond(profile);
            if (record != null)
            {
                // An exclusive vow is permanent. Reconnecting the same
                // controller is harmless, but another controller can never
                // overwrite the identity-level bond saved here.
                return record.ColonistThingId == colonist.thingIDNumber;
            }

            exclusiveBonds.Add(new MaidnoidExclusiveBondRecord
            {
                IdentityKey = profile.IdentityKey,
                ColonistThingId = colonist.thingIDNumber,
                ColonistLabel = colonist.LabelShortCap,
                EstablishedTick = Find.TickManager?.TicksGame ?? 0
            });
            return true;
        }

        private MaidnoidAffinityRecord GetOrCreate(
            MaidnoidAffinityProfile profile,
            Pawn colonist)
        {
            MaidnoidAffinityRecord record = FindRecord(
                profile.IdentityKey,
                colonist.thingIDNumber);
            if (record != null)
            {
                return record;
            }

            record = new MaidnoidAffinityRecord
            {
                IdentityKey = profile.IdentityKey,
                ColonistThingId = colonist.thingIDNumber,
                ColonistLabel = colonist.LabelShortCap
            };
            records.Add(record);
            return record;
        }

        private MaidnoidAffinityRecord FindRecord(
            string identityKey,
            int colonistThingId)
        {
            if (identityKey.NullOrEmpty() || colonistThingId < 0)
            {
                return null;
            }

            return records.Find(
                record => record?.IdentityKey == identityKey
                    && record.ColonistThingId == colonistThingId);
        }

        private static MaidnoidDialogueTone ToneFor(
            MaidnoidConversationTopic topic)
        {
            return topic switch
            {
                MaidnoidConversationTopic.Greeting =>
                    MaidnoidDialogueTone.Warm,
                MaidnoidConversationTopic.SmallTalk =>
                    MaidnoidDialogueTone.Playful,
                MaidnoidConversationTopic.Work =>
                    MaidnoidDialogueTone.Direct,
                MaidnoidConversationTopic.Personal =>
                    MaidnoidDialogueTone.Warm,
                _ => MaidnoidDialogueTone.Neutral
            };
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(
                ref records,
                "maidnoidAffinityRecords",
                LookMode.Deep);
            Scribe_Collections.Look(
                ref exclusiveBonds,
                "maidnoidExclusiveBonds",
                LookMode.Deep);

            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            records ??= new List<MaidnoidAffinityRecord>();
            exclusiveBonds ??=
                new List<MaidnoidExclusiveBondRecord>();
            records.RemoveAll(
                record => record == null
                    || record.IdentityKey.NullOrEmpty()
                    || record.ColonistThingId < 0);
            exclusiveBonds.RemoveAll(
                record => record == null
                    || record.IdentityKey.NullOrEmpty()
                    || record.ColonistThingId < 0);
            var seenExclusiveIdentities = new HashSet<string>();
            for (int index = exclusiveBonds.Count - 1;
                index >= 0;
                index--)
            {
                MaidnoidExclusiveBondRecord record =
                    exclusiveBonds[index];
                if (!seenExclusiveIdentities.Add(record.IdentityKey))
                {
                    exclusiveBonds.RemoveAt(index);
                }
            }
            MigrateLegacyDaggerRavenIdentity();
            foreach (MaidnoidAffinityRecord record in records)
            {
                record.Affinity = Math.Max(
                    0,
                    Math.Min(100, record.Affinity));
                record.ConversationCount = Math.Max(
                    0,
                    record.ConversationCount);
                record.LeisureCount = Math.Max(
                    0,
                    record.LeisureCount);
            }
        }

        private void MigrateLegacyDaggerRavenIdentity()
        {
            for (int i = records.Count - 1; i >= 0; i--)
            {
                MaidnoidAffinityRecord legacy = records[i];
                if (legacy?.IdentityKey != "DaggerRaven")
                {
                    continue;
                }

                MaidnoidAffinityRecord shared = records.Find(
                    record => record != legacy
                        && record?.IdentityKey == "Azurtrail"
                        && record.ColonistThingId == legacy.ColonistThingId);
                if (shared == null)
                {
                    legacy.IdentityKey = "Azurtrail";
                    continue;
                }

                shared.Affinity = Math.Max(shared.Affinity, legacy.Affinity);
                shared.LastAffinityGainTick = Math.Max(
                    shared.LastAffinityGainTick,
                    legacy.LastAffinityGainTick);
                shared.LastLeisureTick = Math.Max(
                    shared.LastLeisureTick,
                    legacy.LastLeisureTick);
                shared.ConversationCount += legacy.ConversationCount;
                shared.LeisureCount += legacy.LeisureCount;
                if (shared.ColonistLabel.NullOrEmpty())
                {
                    shared.ColonistLabel = legacy.ColonistLabel;
                }

                records.RemoveAt(i);
            }
        }
    }

    internal static class MaidnoidAffinityUtility
    {
        public static MaidnoidAffinityWorldComponent Progress =>
            Find.World?.GetComponent<MaidnoidAffinityWorldComponent>();

        public static bool IsControllerOf(
            Pawn colonist,
            Pawn namedMaidnoid)
        {
            return colonist != null
                && namedMaidnoid != null
                && MechanitorUtility.GetOverseer(namedMaidnoid)
                    == colonist;
        }
    }

    internal sealed class Dialog_MaidnoidAffinity : Window
    {
        private const float PortraitWidth = 250f;
        private const float TopicHeight = 46f;
        private const int PersonalAffinityRequired = 30;
        private const int ExclusiveAffinityRequired = 100;

        private static readonly Color AffinityFill =
            new Color(0.72f, 0.38f, 0.50f);
        private static readonly Color AffinityBackground =
            new Color(0.12f, 0.12f, 0.12f);

        private readonly Pawn colonist;
        private readonly Pawn namedMaidnoid;
        private readonly MaidnoidAffinityProfile profile;

        private Texture2D portrait;
        private string response;
        private int lastGain;
        private bool showAffinityGain = true;
        private MaidnoidExclusiveVowFlow exclusiveVow;
        private Vector2 scrollPosition;

        public override Vector2 InitialSize => new Vector2(900f, 700f);

        public Dialog_MaidnoidAffinity(
            Pawn colonist,
            Pawn namedMaidnoid,
            MaidnoidAffinityProfile profile)
        {
            this.colonist = colonist;
            this.namedMaidnoid = namedMaidnoid;
            this.profile = profile;

            forcePause = true;
            absorbInputAroundWindow = true;
            onlyOneOfTypeAllowed = true;
            closeOnAccept = false;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 36f),
                "MaidnoidAdventures_Affinity_Title".Translate(
                    profile.DisplayName));

            Rect portraitRect = new Rect(
                inRect.x,
                inRect.y + 50f,
                PortraitWidth,
                inRect.height - 54f);
            Widgets.DrawMenuSection(portraitRect);
            portrait ??= ContentFinder<Texture2D>.Get(
                profile.PortraitPath,
                false);
            if (portrait != null)
            {
                GUI.DrawTexture(
                    portraitRect.ContractedBy(18f),
                    portrait,
                    ScaleMode.ScaleToFit,
                    true);
            }

            Rect contentRect = new Rect(
                portraitRect.xMax + 18f,
                portraitRect.y,
                inRect.xMax - portraitRect.xMax - 18f,
                portraitRect.height);
            Widgets.DrawMenuSection(contentRect);
            Rect inner = contentRect.ContractedBy(18f);

            DrawAffinityHeader(inner);
            if (response.NullOrEmpty())
            {
                DrawTopics(
                    new Rect(
                        inner.x,
                        inner.y + 154f,
                        inner.width,
                        inner.height - 154f));
            }
            else
            {
                DrawResponse(
                    new Rect(
                        inner.x,
                        inner.y + 154f,
                        inner.width,
                        inner.height - 154f));
            }
        }

        private void DrawAffinityHeader(Rect rect)
        {
            int affinity =
                MaidnoidAffinityUtility.Progress?.GetAffinity(
                    profile,
                    colonist) ?? 0;

            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(rect.x, rect.y, rect.width, 26f),
                "MaidnoidAdventures_Affinity_Toward".Translate(
                    colonist.LabelShortCap,
                    affinity));

            Rect barRect = new Rect(
                rect.x,
                rect.y + 32f,
                rect.width,
                26f);
            Widgets.DrawBoxSolid(barRect, AffinityBackground);
            Rect fillRect = barRect.ContractedBy(2f);
            fillRect.width *= affinity / 100f;
            if (fillRect.width > 0f)
            {
                Widgets.DrawBoxSolid(fillRect, AffinityFill);
            }
            Widgets.DrawBox(barRect);

            TextAnchor oldAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(barRect, affinity + " / 100");
            Text.Anchor = oldAnchor;

            bool canGain =
                MaidnoidAffinityUtility.Progress
                    ?.CanGainAffinityToday(profile, colonist) != false;
            string statusKey = canGain
                ? "MaidnoidAdventures_Affinity_DailyAvailable"
                : "MaidnoidAdventures_Affinity_DailyUsed";
            Widgets.Label(
                new Rect(rect.x, rect.y + 70f, rect.width, 36f),
                statusKey.Translate());

            MaidnoidAffinityWorldComponent progress =
                MaidnoidAffinityUtility.Progress;
            MaidnoidExclusiveBondRecord bond =
                progress?.GetExclusiveBond(profile);
            MaidnoidExclusiveStatus exclusiveStatus =
                progress?.GetExclusiveStatus(
                    profile,
                    namedMaidnoid,
                    colonist) ?? MaidnoidExclusiveStatus.None;
            string exclusiveText = exclusiveStatus switch
            {
                MaidnoidExclusiveStatus.Active =>
                    "MaidnoidAdventures_Exclusive_Status_Active"
                        .Translate(colonist.LabelShortCap),
                MaidnoidExclusiveStatus.Inactive =>
                    "MaidnoidAdventures_Exclusive_Status_Inactive"
                        .Translate(
                            bond?.ColonistLabel
                                ?? "MaidnoidAdventures_Exclusive_Unknown"
                                    .Translate()),
                _ => "MaidnoidAdventures_Exclusive_Status_None"
                    .Translate()
            };
            Widgets.Label(
                new Rect(rect.x, rect.y + 112f, rect.width, 30f),
                exclusiveText);
        }

        private void DrawTopics(Rect rect)
        {
            string intro =
                "MaidnoidAdventures_Affinity_Intro".Translate(
                    colonist.LabelShortCap,
                    profile.DisplayName);
            Text.Font = GameFont.Small;
            float introHeight = Text.CalcHeight(intro, rect.width);
            Widgets.Label(
                new Rect(rect.x, rect.y, rect.width, introHeight),
                intro);

            float y = rect.y + introHeight + 14f;
            DrawTopicButton(
                rect,
                ref y,
                MaidnoidConversationTopic.Greeting,
                true);
            DrawTopicButton(
                rect,
                ref y,
                MaidnoidConversationTopic.SmallTalk,
                true);
            DrawTopicButton(
                rect,
                ref y,
                MaidnoidConversationTopic.Work,
                true);

            int affinity =
                MaidnoidAffinityUtility.Progress?.GetAffinity(
                    profile,
                    colonist) ?? 0;
            DrawTopicButton(
                rect,
                ref y,
                MaidnoidConversationTopic.Personal,
                affinity >= PersonalAffinityRequired);

            y += 6f;
            Rect leisureRect = new Rect(
                rect.x,
                y,
                rect.width,
                TopicHeight);
            if (Widgets.ButtonText(
                leisureRect,
                "MaidnoidAdventures_Leisure_Open".Translate()))
            {
                MaidnoidLeisureCoordinator.OpenActivityMenu(
                    colonist,
                    namedMaidnoid,
                    profile);
                Close(false);
            }

            y += TopicHeight + 9f;
            DrawExclusiveButton(rect, y, affinity);
        }

        private void DrawExclusiveButton(
            Rect rect,
            float y,
            int affinity)
        {
            MaidnoidAffinityWorldComponent progress =
                MaidnoidAffinityUtility.Progress;
            MaidnoidExclusiveStatus status =
                progress?.GetExclusiveStatus(
                    profile,
                    namedMaidnoid,
                    colonist) ?? MaidnoidExclusiveStatus.None;
            bool enabled = status == MaidnoidExclusiveStatus.Active
                || (status == MaidnoidExclusiveStatus.None
                    && affinity >= ExclusiveAffinityRequired);
            string label = status switch
            {
                MaidnoidExclusiveStatus.Active =>
                    "MaidnoidAdventures_Exclusive_Button_Review"
                        .Translate(),
                MaidnoidExclusiveStatus.Inactive =>
                    "MaidnoidAdventures_Exclusive_Button_Permanent"
                        .Translate(
                            progress?.GetExclusiveBond(profile)
                                ?.ColonistLabel
                                ?? "MaidnoidAdventures_Exclusive_Unknown"
                                    .Translate()),
                _ => "MaidnoidAdventures_Exclusive_Button_Confirm"
                    .Translate()
            };
            Rect buttonRect = new Rect(
                rect.x,
                y,
                rect.width,
                TopicHeight);
            if (status == MaidnoidExclusiveStatus.Inactive)
            {
                TooltipHandler.TipRegion(
                    buttonRect,
                    "MaidnoidAdventures_Exclusive_PermanentLocked"
                        .Translate(
                            progress?.GetExclusiveBond(profile)
                                ?.ColonistLabel
                                ?? "MaidnoidAdventures_Exclusive_Unknown"
                                    .Translate()));
            }
            else if (!enabled)
            {
                TooltipHandler.TipRegion(
                    buttonRect,
                    "MaidnoidAdventures_Exclusive_Locked"
                        .Translate(ExclusiveAffinityRequired));
            }

            if (!Widgets.ButtonText(
                    buttonRect,
                    label,
                    active: enabled))
            {
                return;
            }

            showAffinityGain = false;
            lastGain = 0;
            scrollPosition = Vector2.zero;
            if (status == MaidnoidExclusiveStatus.Active)
            {
                exclusiveVow = null;
                response = ("MaidnoidAdventures_Exclusive_Confirmed_"
                    + profile.DialogueKey).Translate(
                        colonist.LabelShortCap,
                        MaidnoidAffinityWorldComponent
                            .PhantomOlderSisterTerm(profile, colonist));
                return;
            }

            exclusiveVow = new MaidnoidExclusiveVowFlow(
                profile,
                colonist);
            response = exclusiveVow.CurrentText;
        }

        private void DrawTopicButton(
            Rect rect,
            ref float y,
            MaidnoidConversationTopic topic,
            bool enabled)
        {
            Rect buttonRect = new Rect(
                rect.x,
                y,
                rect.width,
                TopicHeight);
            string labelKey =
                "MaidnoidAdventures_Affinity_Topic_" + topic;
            if (!enabled)
            {
                TooltipHandler.TipRegion(
                    buttonRect,
                    "MaidnoidAdventures_Affinity_PersonalLocked"
                        .Translate(PersonalAffinityRequired));
            }

            if (Widgets.ButtonText(
                buttonRect,
                labelKey.Translate(),
                active: enabled))
            {
                MaidnoidAffinityConversation outcome =
                    MaidnoidAffinityUtility.Progress?.Converse(
                        profile,
                        namedMaidnoid,
                        colonist,
                        topic);
                if (outcome != null)
                {
                    response = outcome.Response;
                    lastGain = outcome.Gain;
                    showAffinityGain = true;
                    exclusiveVow = null;
                    scrollPosition = Vector2.zero;
                }
            }

            y += TopicHeight + 9f;
        }

        private void DrawResponse(Rect rect)
        {
            string gainText = lastGain > 0
                ? "MaidnoidAdventures_Affinity_Gained".Translate(
                    lastGain)
                : "MaidnoidAdventures_Affinity_NoGain".Translate();
            string body = showAffinityGain
                ? response + "\n\n" + gainText
                : response;
            float footerHeight = exclusiveVow == null ? 46f : 100f;
            Rect bodyRect = new Rect(
                rect.x,
                rect.y,
                rect.width,
                rect.height - footerHeight - 14f);
            float viewWidth = Math.Max(1f, bodyRect.width - 18f);
            float viewHeight = Math.Max(
                bodyRect.height,
                Text.CalcHeight(body, viewWidth) + 8f);
            Rect viewRect = new Rect(
                0f,
                0f,
                viewWidth,
                viewHeight);
            Widgets.BeginScrollView(
                bodyRect,
                ref scrollPosition,
                viewRect);
            Widgets.Label(
                new Rect(0f, 0f, viewWidth, viewHeight),
                body);
            Widgets.EndScrollView();

            if (exclusiveVow != null)
            {
                DrawExclusiveVowOptions(rect, footerHeight);
                return;
            }

            Rect moreRect = new Rect(
                rect.x,
                rect.yMax - footerHeight,
                220f,
                footerHeight);
            if (Widgets.ButtonText(
                moreRect,
                "MaidnoidAdventures_Affinity_More".Translate()))
            {
                response = null;
                lastGain = 0;
                showAffinityGain = true;
                scrollPosition = Vector2.zero;
            }

            Rect closeRect = new Rect(
                rect.xMax - 220f,
                rect.yMax - footerHeight,
                220f,
                footerHeight);
            if (Widgets.ButtonText(
                closeRect,
                "MaidnoidAdventures_Affinity_Close".Translate()))
            {
                Close(false);
            }
        }

        private void DrawExclusiveVowOptions(
            Rect rect,
            float footerHeight)
        {
            const float gap = 8f;
            float buttonHeight = (footerHeight - gap) / 2f;
            Rect firstRect = new Rect(
                rect.x,
                rect.yMax - footerHeight,
                rect.width,
                buttonHeight);
            Rect secondRect = new Rect(
                rect.x,
                firstRect.yMax + gap,
                rect.width,
                buttonHeight);

            if (Widgets.ButtonText(
                firstRect,
                exclusiveVow.ChoiceLabel(0)))
            {
                if (exclusiveVow.ReadyToConfirm)
                {
                    bool confirmed = MaidnoidAffinityUtility.Progress
                        ?.TryConfirmExclusiveBond(
                            profile,
                            namedMaidnoid,
                            colonist) == true;
                    exclusiveVow = null;
                    response = confirmed
                        ? ("MaidnoidAdventures_Exclusive_Confirmed_"
                            + profile.DialogueKey).Translate(
                                colonist.LabelShortCap,
                                MaidnoidAffinityWorldComponent
                                    .PhantomOlderSisterTerm(
                                        profile,
                                        colonist))
                        : "MaidnoidAdventures_Exclusive_Failed"
                            .Translate();
                }
                else
                {
                    exclusiveVow.Choose(0);
                    response = exclusiveVow.CurrentText;
                }

                scrollPosition = Vector2.zero;
            }

            if (exclusiveVow != null
                && Widgets.ButtonText(
                    secondRect,
                    exclusiveVow.ChoiceLabel(1)))
            {
                if (exclusiveVow.ReadyToConfirm)
                {
                    response = null;
                    exclusiveVow = null;
                }
                else
                {
                    exclusiveVow.Choose(1);
                    response = exclusiveVow.CurrentText;
                }

                scrollPosition = Vector2.zero;
            }
        }
    }

    public sealed class FloatMenuOptionProvider_MaidnoidConversation
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            Pawn colonist = context.FirstSelectedPawn;
            if (colonist?.Faction != Faction.OfPlayer
                || colonist.RaceProps?.Humanlike != true
                || colonist.RaceProps.IsMechanoid
                || !colonist.IsFreeColonist
                || colonist.Downed
                || colonist.InMentalState
                || clickedPawn?.Faction != Faction.OfPlayer
                || !clickedPawn.Spawned
                || clickedPawn.Downed
                || colonist.Map != clickedPawn.Map
                || !MaidnoidAffinityProfiles.TryGet(
                    clickedPawn,
                    out MaidnoidAffinityProfile profile))
            {
                yield break;
            }

            string pawnName = clickedPawn.Name?.Numerical == false
                ? clickedPawn.Name.ToStringShort
                : null;
            string label = pawnName.NullOrEmpty()
                ? profile.ConversationOption
                : "MaidnoidAdventures_Affinity_Conversation_Custom"
                    .Translate(pawnName);
            if (!MaidnoidAffinityUtility.IsControllerOf(
                    colonist,
                    clickedPawn))
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_Affinity_ControllerOnly"
                            .Translate()
                        + ")",
                    null);
                yield break;
            }

            if (!colonist.CanReach(
                    clickedPawn,
                    PathEndMode.Touch,
                    Danger.Some))
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "CannotReach".Translate()
                        + ")",
                    null);
                yield break;
            }

            yield return new FloatMenuOption(
                label,
                delegate
                {
                    if (!colonist.Spawned
                        || !clickedPawn.Spawned
                        || colonist.Map != clickedPawn.Map)
                    {
                        return;
                    }

                    Job talkJob = JobMaker.MakeJob(
                        MaidnoidAdventuresDefOf
                            .MaidnoidAdventures_TalkToMaidnoid,
                        clickedPawn);
                    talkJob.playerForced = true;
                    colonist.jobs.TryTakeOrderedJob(
                        talkJob,
                        JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                clickedPawn);
        }
    }

    public sealed class JobDriver_TalkToMaidnoid : JobDriver
    {
        private Pawn NamedMaidnoid =>
            job.GetTarget(TargetIndex.A).Pawn;

        public override bool TryMakePreToilReservations(
            bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(
                () => NamedMaidnoid == null
                    || !MaidnoidAffinityUtility.IsControllerOf(
                        pawn,
                        NamedMaidnoid)
                    || NamedMaidnoid.Downed
                    || NamedMaidnoid.InMentalState);

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            Toil faceAndGreet = Toils_General.Wait(
                60,
                TargetIndex.A);
            faceAndGreet.handlingFacing = true;
            yield return faceAndGreet;

            yield return new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Instant,
                initAction = delegate
                {
                    if (Find.WindowStack == null
                        || !pawn.Spawned
                        || NamedMaidnoid?.Spawned != true
                        || pawn.Map != NamedMaidnoid.Map
                        || !MaidnoidAffinityUtility.IsControllerOf(
                            pawn,
                            NamedMaidnoid)
                        || !MaidnoidAffinityProfiles.TryGet(
                            NamedMaidnoid,
                            out MaidnoidAffinityProfile profile))
                    {
                        return;
                    }

                    Find.WindowStack.Add(
                        new Dialog_MaidnoidAffinity(
                            pawn,
                            NamedMaidnoid,
                            profile));
                }
            };
        }
    }
}
