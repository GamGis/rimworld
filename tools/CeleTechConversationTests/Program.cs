using CeleTechShopPersonal;
using Verse;

int assertions = 0;
void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
foreach (int edge in new[] { 0, 1 }) {
    var chat = new ShopConversation(max => edge == 0 ? 0 : max - 1);
    foreach (var topic in Enum.GetValues<ShopChatTopic>()) {
        string prefix = topic == ShopChatTopic.Greeting ? "CTSP_Greeting" : topic == ShopChatTopic.CheckIn ? "CTSP_CheckIn" : "CTSP_SmallTalk";
        for (int i = 0; i < 1000; i++) {
            string previous = chat.CurrentKey; chat.Say(topic);
            Check(chat.CurrentKey.StartsWith(prefix), "Wrong category");
            Check(chat.CurrentKey != previous, "Immediate duplicate");
        }
    }
    chat.Named(); Check(chat.CurrentKey == "CTSP_NameAcknowledgement", "Rename response");
    chat.Say(ShopChatTopic.SmallTalk); Check(chat.CurrentKey.StartsWith("CTSP_SmallTalk"), "Rename blocks chat");
}
foreach (string invalid in new[] { null, "", "   ", "<b>name</b>", "line\nname", "a\tb", "x\uD800", "x\uDC00", new string('가',21) })
    Check(!ShopCompanionName.IsValid(invalid), "Unsafe name allowed");
foreach (string valid in new[] { "셀레", "Celle", "  셀레  ", "별이✨", "냥이😺", new string('가',20) })
    Check(ShopCompanionName.IsValid(valid), "Valid name excluded");

var limited = new ShopProductDef { defName = "rare", lifetimeLimit = 5 };
var unlimited = new ShopProductDef { defName = "common", lifetimeLimit = -1 };
var stock = new ShopStockComponent(null);
Check(stock.RenamableLabel == "Celle", "Old-save default");
stock.RecordPurchase(limited,2); stock.RenamableLabel = "  별이  ";
Check(stock.RenamableLabel == "별이", "Name not trimmed");
stock.RenamableLabel = "<invalid>";
Check(stock.RenamableLabel == "별이", "Invalid name replaced valid alias");
Scribe.mode = LoadSaveMode.Saving; stock.ExposeData();
var loaded = new ShopStockComponent(null); Scribe.mode = LoadSaveMode.LoadingVars; loaded.ExposeData();
Scribe.mode = LoadSaveMode.PostLoadInit; loaded.ExposeData();
Check(loaded.RenamableLabel == "별이", "Name not saved");
Check(loaded.Remaining(limited) == 3 && loaded.Remaining(unlimited) == int.MaxValue, "Purchase data changed");
Scribe.Data.Remove("ctspCompanionName");
var oldSave = new ShopStockComponent(null); Scribe.mode = LoadSaveMode.LoadingVars; oldSave.ExposeData();
Scribe.mode = LoadSaveMode.PostLoadInit; oldSave.ExposeData();
Check(oldSave.RenamableLabel == "Celle" && oldSave.Remaining(limited) == 3, "Old save lost stock");
Scribe.Data["ctspCompanionName"] = "<bad>";
Scribe.mode = LoadSaveMode.LoadingVars; oldSave.ExposeData(); Scribe.mode = LoadSaveMode.PostLoadInit; oldSave.ExposeData();
Check(oldSave.RenamableLabel == "Celle", "Bad saved alias not reset");
Check(Scribe.Data.ContainsKey("ctspPurchasedBundles"), "Original save label lost");
Console.WriteLine($"PASS {assertions} production conversation/name/stock assertions: categories, bounded nonrepeat, safe names, new/old save model and preserved limits. Fixture Scribe, not a real save load.");

namespace CeleTechShopPersonal { public sealed class ShopProductDef { public string defName; public int lifetimeLimit; } }
namespace Verse {
    public class Game { }
    public abstract class GameComponent { public virtual void ExposeData() { } }
    public interface IRenameable { string RenamableLabel { get; set; } string BaseLabel { get; } string InspectLabel { get; } }
    public enum LoadSaveMode { Inactive, Saving, LoadingVars, PostLoadInit }
    public enum LookMode { Value }
    public static class Scribe { public static LoadSaveMode mode; public static readonly Dictionary<string,object> Data = new(); }
    public static class Scribe_Values {
        public static void Look(ref string value, string label, string defaultValue) {
            if(Scribe.mode == LoadSaveMode.Saving) Scribe.Data[label] = value;
            if(Scribe.mode == LoadSaveMode.LoadingVars) value = Scribe.Data.TryGetValue(label,out var v) ? (string)v : defaultValue;
        }
    }
    public static class Scribe_Collections {
        public static void Look(ref Dictionary<string,int> value,string label,LookMode key,LookMode item) {
            if(Scribe.mode == LoadSaveMode.Saving) Scribe.Data[label] = new Dictionary<string,int>(value);
            if(Scribe.mode == LoadSaveMode.LoadingVars) value = Scribe.Data.TryGetValue(label,out var v) ? new Dictionary<string,int>((Dictionary<string,int>)v) : null;
        }
    }
    public static class Translations { public static string Translate(this string key) => key == "CTSP_DefaultName" ? "Celle" : key; }
}
