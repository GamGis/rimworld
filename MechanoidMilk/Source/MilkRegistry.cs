using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace MechanoidMilk
{
    /// <summary>
    /// Defines the milk output for a specific mechanoid type.
    /// </summary>
    public class MilkEntry
    {
        public string mechDefName;       // The mechanoid's ThingDef.defName
        public string milkDefName;       // The milk ThingDef.defName to produce
        public string thoughtDefName;    // Optional ThoughtDef.defName granted on milking
        public int milkAmount = 3;       // Base amount of milk per milking
        public int intervalTicks = 300000; // Base interval (5 days default)

        // Cached defs (resolved at runtime)
        private ThingDef cachedMilkDef;
        private ThoughtDef cachedThoughtDef;

        /// <summary>Actual milk amount after global multiplier.</summary>
        public int EffectiveMilkAmount =>
            Mathf.Max(1, Mathf.RoundToInt(milkAmount * MechanoidMilkSettings.milkAmountMult));

        /// <summary>Actual interval ticks after global multiplier.</summary>
        public int EffectiveIntervalTicks =>
            Mathf.Max(60000, Mathf.RoundToInt(intervalTicks * MechanoidMilkSettings.intervalMult));

        public ThingDef MilkDef
        {
            get
            {
                if (cachedMilkDef == null)
                    cachedMilkDef = DefDatabase<ThingDef>.GetNamedSilentFail(milkDefName);
                return cachedMilkDef;
            }
        }

        public ThoughtDef ThoughtDef
        {
            get
            {
                if (cachedThoughtDef == null && !thoughtDefName.NullOrEmpty())
                    cachedThoughtDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(thoughtDefName);
                return cachedThoughtDef;
            }
        }
    }

    /// <summary>
    /// Central registry that maps mechanoid defNames to their milk production data.
    /// New mechanoid mods can be supported by adding entries in RegisterAllEntries().
    /// </summary>
    public static class MilkRegistry
    {
        private static Dictionary<string, MilkEntry> registry = new Dictionary<string, MilkEntry>();
        private static bool initialized = false;

        /// <summary>
        /// Register all supported mechanoid → milk mappings here.
        /// To add support for a new mechanoid mod, simply add a new RegisterEntry() call.
        /// The entry will only be active if the mechanoid's ThingDef actually exists in the game
        /// (i.e., the required mod is installed).
        /// </summary>
        public static void RegisterAllEntries()
        {
            if (initialized) return;

            // ===== Silversol's Maidnoid =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Magellan",
                milkDefName = "MechMilk_Magellan",
                thoughtDefName = "MechMilkThought_Magellan",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== The Black Goat =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "TBG_Race_TheBlackGoat",
                milkDefName = "MechMilk_TheBlackGoat",
                thoughtDefName = "MechMilkThought_TheBlackGoat",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - SteelVivian =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Steelvivian",
                milkDefName = "MechMilk_SteelVivian",
                thoughtDefName = "MechMilkThought_SteelVivian",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - StormMarina =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Marina",
                milkDefName = "MechMilk_StormMarina",
                thoughtDefName = "MechMilkThought_StormMarina",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - PhantomSail =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Phantomsail",
                milkDefName = "MechMilk_PhantomSail",
                thoughtDefName = "MechMilkThought_PhantomSail",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - StormMarina EX =====
            // EX 파생형은 기본형과 같은 우유를 낸다.
            //
            // 등록은 defName 완전 일치 사전이므로 `Mech_Marina` 항목이 `Mech_MarinaX` 를
            // 덮어 주지 않는다. 접두사 매칭으로 바꾸지 않는 이유는 같은 모드에
            // `Mech_Marinecrew` 처럼 파생형이 아닌 기체가 함께 있어서다.
            //
            // 전용 우유를 새로 만들지 않은 이유: 기본형을 EX 로 개조하면 우유가 끊기는 쪽이
            // 가장 이상하다. 개조가 하향이 되어서는 안 되고, 우유 종류를 늘리면
            // 저장고 관리만 번거로워진다.
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_MarinaX",
                milkDefName = "MechMilk_StormMarina",
                thoughtDefName = "MechMilkThought_StormMarina",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - PhantomSail EX =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_PhantomX",
                milkDefName = "MechMilk_PhantomSail",
                thoughtDefName = "MechMilkThought_PhantomSail",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - Sortie (솔티라이언) =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Sortie",
                milkDefName = "MechMilk_Sortie",
                thoughtDefName = "MechMilkThought_Sortie",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - Sortie Buster =====
            // 결전형은 기본형과 같은 인격 계보이므로 같은 우유를 낸다.
            // 레지스트리는 defName 완전 일치 방식이라 별도 등록이 필요하다.
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_SortieBuster",
                milkDefName = "MechMilk_Sortie",
                thoughtDefName = "MechMilkThought_Sortie",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Silversol's Maidnoid - named specialists =====
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Grace",
                milkDefName = "MechMilk_GraceRidge",
                thoughtDefName = "MechMilkThought_GraceRidge",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Seiren",
                milkDefName = "MechMilk_Seiren",
                thoughtDefName = "MechMilkThought_Seiren",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_TechRegina",
                milkDefName = "MechMilk_TechRegina",
                thoughtDefName = "MechMilkThought_TechRegina",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Shepherdi",
                milkDefName = "MechMilk_Shepherdi",
                thoughtDefName = "MechMilkThought_Shepherdi",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_Azurtrail",
                milkDefName = "MechMilk_Azurtrail",
                thoughtDefName = "MechMilkThought_Azurtrail",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ST-02X는 아주르의 전쟁 행동 양식을 재현한 결전 계보이므로 같은 우유를 낸다.
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_DARaven",
                milkDefName = "MechMilk_Azurtrail",
                thoughtDefName = "MechMilkThought_Azurtrail",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // Magna Fortress 애드온의 비비안 EX도 ST-00과 같은 분석 우유를 낸다.
            RegisterEntry(new MilkEntry
            {
                mechDefName = "Mech_VivianX",
                milkDefName = "MechMilk_SteelVivian",
                thoughtDefName = "MechMilkThought_SteelVivian",
                milkAmount = 3,
                intervalTicks = 300000 // 5 days
            });

            // ===== Add more mechanoids here =====
            // RegisterEntry(new MilkEntry
            // {
            //     mechDefName = "Mech_SomeOther",
            //     milkDefName = "MechMilk_SomeOther",
            //     thoughtDefName = "MechMilkThought_SomeOther",
            //     milkAmount = 2,
            //     intervalTicks = 300000
            // });

            initialized = true;
            Log.Message("[MechanoidMilk] Registry initialized. " +
                        $"{registry.Count} mechanoid(s) registered for milking.");
        }

        private static void RegisterEntry(MilkEntry entry)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(entry.mechDefName) != null)
            {
                registry[entry.mechDefName] = entry;
                Log.Message($"[MechanoidMilk] Registered: {entry.mechDefName} → {entry.milkDefName}");
            }
            else
            {
                Log.Message($"[MechanoidMilk] Skipped: {entry.mechDefName} (mod not installed)");
            }
        }

        public static bool IsMilkable(ThingDef def)
        {
            EnsureInitialized();
            return registry.ContainsKey(def.defName);
        }

        public static MilkEntry GetEntry(ThingDef def)
        {
            EnsureInitialized();
            registry.TryGetValue(def.defName, out MilkEntry entry);
            return entry;
        }

        public static IEnumerable<MilkEntry> AllEntries
        {
            get
            {
                EnsureInitialized();
                return registry.Values;
            }
        }

        private static void EnsureInitialized()
        {
            if (!initialized)
                RegisterAllEntries();
        }
    }
}
