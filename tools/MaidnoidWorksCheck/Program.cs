using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Xml.Linq;

if (args.Length != 2) throw new ArgumentException("Game directory and workspace mod directory required.");
string game = Path.GetFullPath(args[0]), root = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (_, name) => {
    string file = Path.Combine(game, name.Name + ".dll");
    return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
};
var engine = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game,"Assembly-CSharp.dll"));
var mod = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(root,"Source/Assemblies17/MaidnoidWorks.dll"));
const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
Type defType = engine.GetType("Verse.Def",true)!;
var knownTypes = new Dictionary<string,Type>(StringComparer.Ordinal);
foreach(var type in mod.GetTypes().Concat(engine.GetTypes())) {
    knownTypes.TryAdd(type.FullName!,type);
    knownTypes.TryAdd(type.Name,type);
}
Type? Resolve(string name) => knownTypes.GetValueOrDefault(name);
var defs = new HashSet<(Type,string)>();
var parents = new HashSet<(Type,string)>();
foreach(string dir in new[]{Path.Combine(game,"Data/Core/Defs"),Path.Combine(game,"Data/Biotech/Defs"),Path.Combine(root,"1.6/Defs")})
foreach(string file in Directory.GetFiles(dir,"*.xml",SearchOption.AllDirectories)) {
    var xml = XDocument.Load(file);
    if(xml.Root?.Name.LocalName!="Defs")continue;
    foreach(var element in xml.Root.Elements()) {
        Type? type=Resolve(element.Name.LocalName);
        if(type==null||!defType.IsAssignableFrom(type))continue;
        if(element.Element("defName") is { } id) defs.Add((type,id.Value));
        if(element.Attribute("Name") is { } parent)parents.Add((type,parent.Value));
    }
}
bool Exists(Type type,string id)=>defs.Any(d=>type.IsAssignableFrom(d.Item1)&&d.Item2==id);
int fields=0,references=0;
void Reference(Type type,string id) {
    if(!Exists(type,id))throw new Exception("Unresolved Def reference: "+type.FullName+"/"+id);
    references++;
}
FieldInfo? Field(Type owner,string name) {
    for(Type? type=owner;type!=null;type=type.BaseType)
    foreach(var field in type.GetFields(flags|BindingFlags.DeclaredOnly)) {
        if(field.Name==name)return field;
        if(field.CustomAttributes.Any(a=>a.AttributeType.Name=="LoadAliasAttribute" && a.ConstructorArguments.Any(v=>v.Value is string s&&s==name)))return field;
    }
    return null;
}
void Value(Type type,XElement node) {
    string? cls=node.Attribute("Class")?.Value;
    if(cls!=null) {
        var concrete=Resolve(cls)??throw new Exception("Unknown XML Class: "+cls);
        if(!type.IsAssignableFrom(concrete))throw new Exception("XML Class does not derive from "+type.Name+": "+cls);
        type=concrete;
    }
    if(defType.IsAssignableFrom(type)&&!node.HasElements){Reference(type,node.Value);return;}
    if(type.IsEnum){Enum.Parse(type,node.Value);return;}
    if(type.IsGenericType&&type.GetGenericTypeDefinition()==typeof(List<>)) {
        Type item=type.GetGenericArguments()[0];
        if(item.Name=="StatModifier") {foreach(var child in node.Elements())Reference(Resolve("StatDef")!,child.Name.LocalName);return;}
        if(item.Name=="ThingDefCountClass") {foreach(var child in node.Elements())Reference(Resolve("ThingDef")!,child.Name.LocalName);return;}
        foreach(var child in node.Elements())Value(item,child);return;
    }
    if(type.IsGenericType&&type.GetGenericTypeDefinition()==typeof(Dictionary<,>)) {
        Type key=type.GetGenericArguments()[0];
        foreach(var child in node.Elements())if(defType.IsAssignableFrom(key))Reference(key,child.Name.LocalName);
        return;
    }
    if(!node.HasElements)return; // Primitive and engine value parsers, e.g. scalar Vector2.
    foreach(var child in node.Elements()) {
        var field=Field(type,child.Name.LocalName)??throw new Exception("Unknown native/custom XML field: "+type.FullName+"."+child.Name.LocalName);
        fields++;Value(field.FieldType,child);
    }
}
var ownDefs=new List<XElement>();
foreach(string file in Directory.GetFiles(Path.Combine(root,"1.6/Defs"),"*.xml",SearchOption.AllDirectories))
foreach(var node in XDocument.Load(file).Root!.Elements()) {
    var type=Resolve(node.Name.LocalName)??throw new Exception("Unknown own Def class: "+node.Name);
    if(node.Attribute("ParentName") is {} parent && !parents.Any(p=>type.IsAssignableFrom(p.Item1)&&p.Item2==parent.Value))throw new Exception("Unknown XML parent: "+parent);
    Value(type,node);ownDefs.Add(node);
}
int modelCount = 0, textureCount = 0, mirroredWestCount = 0;
foreach (var model in ownDefs.Where(d => d.Name.LocalName == "PawnKindDef")) {
    string id = model.Element("defName")!.Value;
    string name = id["MW_".Length..];
    var race=ownDefs.Single(d=>d.Name.LocalName=="ThingDef"&&d.Element("defName")?.Value=="MW_"+name);
    var kind=ownDefs.Single(d=>d.Name.LocalName=="PawnKindDef"&&d.Element("defName")?.Value=="MW_"+name);
    var profile=ownDefs.Single(d=>d.Name.LocalName.EndsWith("MaidProfileDef")&&d.Element("defName")?.Value=="MW_Profile"+name);
    var recipe=ownDefs.Single(d=>d.Name.LocalName=="RecipeDef"&&d.Element("defName")?.Value=="MW_Gestate"+name);
    if(kind.Element("race")?.Value!=race.Element("defName")?.Value||profile.Element("pawnKind")?.Value!=kind.Element("defName")?.Value||profile.Element("gestationRecipe")?.Value!=recipe.Element("defName")?.Value||race.Descendants("profile").Single().Value!=profile.Element("defName")?.Value||recipe.Element("products")?.Element("MW_"+name)?.Value!="1")throw new Exception("Race/kind/profile/recipe ownership mismatch: "+name);
    var graphics = kind.Descendants("bodyGraphicData").ToList();
    string tex = graphics.Select(g => g.Element("texPath")!.Value).Distinct().Single();
    bool mirrorsEast = graphics.All(g => g.Element("graphicClass")?.Value == "Graphic_Multi"
        && g.Element("allowFlip")?.Value == "true");
    foreach (string direction in new[]{"south","east","north","west"}) {
        if (File.Exists(Path.Combine(root,"Textures",tex+"_"+direction+".png"))) {
            textureCount++;
        } else if (direction == "west" && mirrorsEast) {
            mirroredWestCount++;
        } else {
            throw new Exception("Missing direction: "+name+"/"+direction);
        }
    }
    modelCount++;
}
foreach(string file in Directory.GetFiles(Path.Combine(root,"1.6/Languages/English/DefInjected"),"*.xml",SearchOption.AllDirectories)) {
    var type=Resolve(new DirectoryInfo(Path.GetDirectoryName(file)!).Name)??throw new Exception("Unknown DefInjected folder: "+file);
    foreach(var node in XDocument.Load(file).Root!.Elements()) {
        var parts=node.Name.LocalName.Split('.');Reference(type,parts[0]);
        if(parts.Length!=2||Field(type,parts[1])==null)throw new Exception("Unbound translation field: "+node.Name);
    }
}
int prepared=0;
foreach(var type in mod.GetTypes())foreach(var method in type.GetMethods(flags|BindingFlags.DeclaredOnly).Cast<MethodBase>().Concat(type.GetConstructors(flags|BindingFlags.DeclaredOnly))) {
    if(!method.ContainsGenericParameters){RuntimeHelpers.PrepareMethod(method.MethodHandle);prepared++;}
}
if(mod.GetReferencedAssemblies().Any(a=>a.Name!.Contains("Harmony")||a.Name!.Contains("MaidnoidAdventures")))throw new Exception("Unexpected runtime dependency.");
if(mod.GetTypes().SelectMany(t=>t.GetMethods(flags|BindingFlags.DeclaredOnly)).Any(m=>m.Name is "CompTick" or "CompTickRare" or "CompTickLong"))throw new Exception("Unexpected simulation tick owner.");
Console.WriteLine($"PASS actual 1.7 metadata/JIT: {prepared} methods/constructors; {fields} XML fields and {references} Def references, {modelCount} race-kind-profile-recipe bindings, {textureCount} textures, {mirroredWestCount} mirrored west directions and English injection targets.");
Console.WriteLine("No game/bootstrap/GUI/save methods invoked. This is static/native API validation, not an in-game result.");
