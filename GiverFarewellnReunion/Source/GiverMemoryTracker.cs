using System.Collections.Generic;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버와의 '추억'을 기록해 두는 저장소(세이브에 보존).
    /// 머리핀(악세서리)·선물 같은 연출이 일어났음을 기버별로 기억해 두었다가,
    /// 나중에 부활 시 회상 연출의 재료로 쓴다. (지금은 '기록'만; 재생은 추후.)
    /// 키 = 기버 thingIDNumber.
    /// </summary>
    public class GiverMemoryTracker : GameComponent
    {
        private List<int> accessoryGivers = new List<int>();          // 머리핀/악세서리 받은 적 있는 기버
        private List<int> giftGivers = new List<int>();               // 선물 받은 적 있는 기버
        private Dictionary<int, string> accessoryDef = new Dictionary<int, string>(); // 마지막 악세서리 defName

        public GiverMemoryTracker(Game game) { }

        public static GiverMemoryTracker Get => Current.Game?.GetComponent<GiverMemoryTracker>();

        public static void RecordAccessory(Pawn giver, Thing accessory)
        {
            GiverMemoryTracker t = Get;
            if (t == null || giver == null) return;
            int id = giver.thingIDNumber;
            if (!t.accessoryGivers.Contains(id)) t.accessoryGivers.Add(id);
            if (accessory?.def != null) t.accessoryDef[id] = accessory.def.defName;
        }

        public static void RecordGift(Pawn giver)
        {
            GiverMemoryTracker t = Get;
            if (t == null || giver == null) return;
            int id = giver.thingIDNumber;
            if (!t.giftGivers.Contains(id)) t.giftGivers.Add(id);
        }

        // --- 조회 (회상 연출에서 사용 예정) ---
        public static bool HasAccessoryMemory(int giverId) => Get?.accessoryGivers.Contains(giverId) ?? false;
        public static bool HasGiftMemory(int giverId) => Get?.giftGivers.Contains(giverId) ?? false;
        public static string AccessoryDefOf(int giverId)
        {
            GiverMemoryTracker t = Get;
            if (t != null && t.accessoryDef.TryGetValue(giverId, out string d)) return d;
            return null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref accessoryGivers, "WB_fnr_accessoryGivers", LookMode.Value);
            Scribe_Collections.Look(ref giftGivers, "WB_fnr_giftGivers", LookMode.Value);
            Scribe_Collections.Look(ref accessoryDef, "WB_fnr_accessoryDef", LookMode.Value, LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (accessoryGivers == null) accessoryGivers = new List<int>();
                if (giftGivers == null) giftGivers = new List<int>();
                if (accessoryDef == null) accessoryDef = new Dictionary<int, string>();
            }
        }
    }
}
