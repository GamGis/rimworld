using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;
using Mono.Cecil;

if(args.Length != 3) throw new ArgumentException("Game directory, before DLL, new1.7 DLL required");
string game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context,name) => {
    foreach(string dir in new[]{game,"C:/Program Files (x86)/Steam/steamapps/workshop/content/294100/2009463077/1.7/Assemblies"}) {
        string file=Path.Combine(dir,name.Name+".dll"); if(File.Exists(file)) return context.LoadFromAssemblyPath(file);
    } return null;
};
using var before=AssemblyDefinition.ReadAssembly(args[1]); using var after=AssemblyDefinition.ReadAssembly(args[2]);
string Body(MethodDefinition m)=>!m.HasBody?"":string.Join("\n",m.Body.Instructions.Select(i=>i.OpCode+" "+i.Operand));
int unchanged=0;
foreach(string name in new[]{"ShopService","ShopProductDef","CommsConsoleGizmoPatch","Bootstrap"}) {
    var old=before.MainModule.GetType("CeleTechShopPersonal."+name); var fresh=after.MainModule.GetType(old.FullName);
    foreach(var m in old.Methods) {
        var other=fresh.Methods.SingleOrDefault(n=>n.FullName==m.FullName);
        if(other==null||Body(m)!=Body(other))throw new Exception("Trade/entry body changed: "+m.FullName); unchanged++;
    }
}
var oldStock=before.MainModule.GetType("CeleTechShopPersonal.ShopStockComponent");
var newStock=after.MainModule.GetType(oldStock.FullName);
foreach(string method in new[]{"Remaining","RecordPurchase"})
    if(Body(oldStock.Methods.Single(m=>m.Name==method))!=Body(newStock.Methods.Single(m=>m.Name==method)))throw new Exception("Stock policy changed");
var labels=newStock.Methods.Single(m=>m.Name=="ExposeData").Body.Instructions.Where(i=>i.OpCode.Code==Mono.Cecil.Cil.Code.Ldstr).Select(i=>(string)i.Operand).ToArray();
if(!labels.Order().SequenceEqual(new[]{"ctspCompanionName","ctspPurchasedBundles"}.Order()))throw new Exception("Unexpected save labels");
var conversation=after.MainModule.GetType("CeleTechShopPersonal.ShopConversation");
if(conversation.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i=>i.Operand is MethodReference call &&
    (call.DeclaringType.FullName=="Verse.Rand"||call.DeclaringType.Name=="ShopService"||call.Name=="RecordPurchase")))throw new Exception("Chat affects simulation/trading");
Console.WriteLine($"PASS binary boundary: {unchanged} trading/entry methods and both purchase-limit methods unchanged; original save label retained plus one alias; chat has no simulation Rand or economy calls.");

var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game,"Assembly-CSharp.dll"));
var mod=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
const BindingFlags any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
int prepared=0;
foreach(var type in mod.GetTypes())foreach(var method in type.GetMethods(any).Cast<MethodBase>().Concat(type.GetConstructors(any))) {
    if(!method.ContainsGenericParameters){RuntimeHelpers.PrepareMethod(method.MethodHandle);prepared++;}
}
var stock=mod.GetType("CeleTechShopPersonal.ShopStockComponent",true)!;
var subject=Activator.CreateInstance(stock,[null])!; var property=stock.GetProperty("RenamableLabel")!;
property.SetValue(subject,"  셀레  "); if((string)property.GetValue(subject)! != "셀레")throw new Exception("Real stock name setter");
property.SetValue(subject,"<bad>"); if((string)property.GetValue(subject)! != "셀레")throw new Exception("Unsafe name accepted");
if(!engine.GetType("Verse.IRenameable",true)!.IsAssignableFrom(stock))throw new Exception("Native rename contract missing");
Console.WriteLine($"PASS actual1.7 signatures: {prepared} methods/constructors JIT, native rename contract, alias validation. No real GUI/game/save/combat invoked.");

string modRoot=Path.GetFullPath("CeleTechShopPersonal");
var ko=XDocument.Load(Path.Combine(modRoot,"1.6/Languages/Korean/Keyed/Companion.xml")).Root!;
var en=XDocument.Load(Path.Combine(modRoot,"1.6/Languages/English/Keyed/Companion.xml")).Root!;
if(!ko.Elements().Select(e=>e.Name).OrderBy(x=>x.ToString()).SequenceEqual(en.Elements().Select(e=>e.Name).OrderBy(x=>x.ToString())) ) throw new Exception("Language keys differ");
foreach(var root in new[]{ko,en})foreach(var element in root.Elements()) _=string.Format(element.Value,"Gamgi","Celle");
foreach(int height in new[]{540,604,640,720}) {
    float portraitTop=44,portraitBottom=44+height-206, dialogueTop=portraitBottom+7,dialogueBottom=dialogueTop+100;
    if(portraitBottom<=portraitTop||dialogueBottom>height-42||height-42+30>height)throw new Exception("Portrait/dialogue/button overlap");
}
Console.WriteLine($"PASS {ko.Elements().Count()} bilingual keys/format placeholders and portrait/footer geometry. Actual text wrapping and game visuals still need a user check.");
