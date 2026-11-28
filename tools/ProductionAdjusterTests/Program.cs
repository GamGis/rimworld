using System.Reflection;
using System.Reflection.Emit;
using Mono.Cecil;
using Mono.Cecil.Cil;
using CilCode = Mono.Cecil.Cil.Code;
using EmitCodes = System.Reflection.Emit.OpCodes;

if (args.Length != 4) throw new ArgumentException("Before PA, after PA, original Giver1.6, current Giver1.7 DLL paths required.");
using var before = AssemblyDefinition.ReadAssembly(args[0]);
using var after = AssemblyDefinition.ReadAssembly(args[1]);
var oldMethods = Methods(before); var newMethods = Methods(after);
Require(before.Name.FullName == after.Name.FullName, "Assembly identity changed");
Require(oldMethods.Keys.Order().SequenceEqual(newMethods.Keys.Order()), "Method identities changed: removed=" +
    string.Join("; ", oldMethods.Keys.Except(newMethods.Keys)) + " added=" + string.Join("; ", newMethods.Keys.Except(oldMethods.Keys)));
var changed = oldMethods.Keys.Where(k => Body(oldMethods[k]) != Body(newMethods[k])).ToArray();
Require(changed.Length == 1 && newMethods[changed[0]].Name == "GiverSpeedPrefix", "Change escaped Giver prefix: " + string.Join(", ", changed));
var oldPrefix = oldMethods[changed[0]]; var newPrefix = newMethods[changed[0]];
var oldPostfix = oldMethods.Values.Single(m => m.Name == "GiverSpeedPostfix");
var newPostfix = newMethods.Values.Single(m => m.Name == "GiverSpeedPostfix");
var guardStart = newPrefix.Body.Instructions.First(i => i.OpCode.Code == CilCode.Ret).Next;
var guardEnd = newPrefix.Body.Instructions.First(i => i.OpCode.Code == CilCode.Isinst).Previous.Previous;
var guard = newPrefix.Body.Instructions.SkipWhile(i => i != guardStart).TakeWhile(i => i != guardEnd).ToHashSet();
Require(guard.Count == 9 && guard.Any(i => i.Operand is MethodReference r && r.FullName == "System.Boolean Verse.Gen::IsHashIntervalTick(Verse.Thing,System.Int32)" &&
    (int)i.Previous.Operand == 250), "Expected exact 250-tick early guard");
Require(Body(oldPrefix) == Body(newPrefix, guard, guardEnd), "Removing only guard does not restore original prefix");
var oldFields = Types(before.MainModule.Types).SelectMany(t => t.Fields).ToDictionary(f => f.FullName);
var newFields = Types(after.MainModule.Types).SelectMany(t => t.Fields).ToDictionary(f => f.FullName);
Require(oldFields.Keys.All(newFields.ContainsKey), "Original field removed");
var added = newFields.Values.Where(f => !oldFields.ContainsKey(f.FullName)).ToArray();
Require(added.Length == 0 && oldFields.Keys.All(k => oldFields[k].Attributes == newFields[k].Attributes), "Unexpected field change");
foreach (string path in args.Skip(2))
{
    using var giver = AssemblyDefinition.ReadAssembly(path);
    var tick = giver.MainModule.GetType("seekiworks_GiverTheColonyHelper.ThingComp_GiverMedicationBag").Methods.Single(m => m.Name == "CompTick");
    var hashCall = tick.Body.Instructions.First(i => i.Operand is MethodReference r && r.Name == "IsHashIntervalTick");
    Require(hashCall.Previous.OpCode.Code == CilCode.Ldc_I4 && (int)hashCall.Previous.Operand == 250, "Giver interval no longer matches: " + path);
}
Console.WriteLine("PASS boundary: only GiverSpeedPrefix changes; stripping early guard restores original; all other methods/serialization/production arithmetic unchanged; both Giver versions update at250.");

// Run the actual before/after compiled prefix/postfix IL on the CLR, replacing
// only game/settings dependencies with instrumented fixtures. No game DLL runs.
var oldPre = CompilePrefix(oldPrefix); var newPre = CompilePrefix(newPrefix);
var oldPost = CompilePostfix(oldPostfix); var newPost = CompilePostfix(newPostfix);
int scenarios = 0;
foreach (float multiplier in new[] { 1f, 1.005f, 1.1f, 1.5f, 2f, 9.95784569f, 10f })
foreach (float initial in new[] { 0f, .35f, .99f, 1f })
foreach (bool eligible in new[] { false, true })
foreach (int offset in new[] { 0, 17, 249 })
{
    var left = new ModelComp(new ModelPawn { Eligible = eligible, Def = new ModelDef { Multiplier = multiplier }, Offset = offset }, initial);
    var right = new ModelComp(new ModelPawn { Eligible = eligible, Def = new ModelDef { Multiplier = multiplier }, Offset = offset }, initial);
    for (int tick = 0; tick < 3000; tick++)
    {
        Hooks.Tick = tick;
        // Live setting changes (same effective values on each side). Actual
        // version-cache getter body is separately asserted unchanged above.
        if (tick == 777) { left.Parent!.Def.Multiplier = 1.5f; right.Parent!.Def.Multiplier = 1.5f; }
        if (tick == 1777) { left.Parent!.Def.Multiplier = 1f; right.Parent!.Def.Multiplier = 1f; }
        foreach (var pair in new[] { (Comp: left, Pre: oldPre, Post: oldPost), (Comp: right, Pre: newPre, Post: newPost) })
        {
            pair.Pre(pair.Comp, out float state);
            // Game body fixture: only the original 250 hash ticks can mutate
            // herbs. Include positive terrain/caravan-like gains, full bag,
            // skipped/sleep/danger intervals and consumption resets.
            if (Hooks.IsHashIntervalTick(pair.Comp.Parent!, 250))
            {
                int step = (tick + offset) / 250;
                if (step % 7 == 0) pair.Comp.Herbs = 0f;
                else if (step % 5 != 0) pair.Comp.Herbs = Math.Min(1f, pair.Comp.Herbs + (step % 2 == 0 ? .004761905f : .0023809525f));
            }
            pair.Post(pair.Comp, state);
        }
        Require(BitConverter.SingleToInt32Bits(left.Herbs) == BitConverter.SingleToInt32Bits(right.Herbs), $"Numerical mismatch at{tick}, multiplier{multiplier}");
    }
    scenarios++;
}
Console.WriteLine($"PASS parity: {scenarios} scenarios x3000 ticks, bit-identical progress; multipliers1..10, offsets, reset/zero/clamp and live setting changes.");

foreach (var pre in new[] { oldPre, newPre })
{
    Hooks.HerbsField = null;
    pre(new ModelComp(new ModelPawn(), .25f), out float state);
    Require(state == -1f, "Absent Giver field must skip");
    Hooks.HerbsField = typeof(ModelComp).GetField(nameof(ModelComp.Herbs));
    pre(new ModelComp(null, .25f), out state);
    Require(state == -1f, "Null parent must skip");
}
var ordinary = new ModelComp(new ModelThing(), .25f);
Hooks.Tick = 0;
newPre(ordinary, out float ordinaryState);
Require(ordinaryState == -1f, "Non-pawn should not become eligible");

foreach (var pair in new[] { (Pre: oldPre, Post: oldPost, Name: "before"), (Pre: newPre, Post: newPost, Name: "after") })
{
    Hooks.Reads = Hooks.EligibilityChecks = 0;
    var c = new ModelComp(new ModelPawn { Eligible = true, Def = new ModelDef { Multiplier = 2f } }, .2f);
    for (int tick = 0; tick < 2500; tick++) { Hooks.Tick = tick; pair.Pre(c, out float state); pair.Post(c, state); }
    int expectedChecks = pair.Name == "before" ? 2500 : 10;
    Require(Hooks.EligibilityChecks == expectedChecks && Hooks.Reads == expectedChecks * 2, "Unexpected idle-tick work count");
    Console.WriteLine($"PASS work count {pair.Name}: checks={Hooks.EligibilityChecks}, field reads={Hooks.Reads}, no herb mutation on idle ticks.");
}
Console.WriteLine("No TPS/real-game timing claim: these are compiled-IL fixture call counts, not a live game profile.");

static Prefix CompilePrefix(MethodDefinition method) => (Prefix)Compile(method, true).CreateDelegate(typeof(Prefix));
static Action<ModelComp, float> CompilePostfix(MethodDefinition method) => (Action<ModelComp, float>)Compile(method, false).CreateDelegate(typeof(Action<ModelComp, float>));
static DynamicMethod Compile(MethodDefinition method, bool prefix)
{
    var dm = new DynamicMethod(method.Name, typeof(void), [typeof(ModelComp), prefix ? typeof(float).MakeByRefType() : typeof(float)], typeof(Hooks).Module, true);
    var il = dm.GetILGenerator();
    var labels = method.Body.Instructions.ToDictionary(i => i, _ => il.DefineLabel());
    foreach (var v in method.Body.Variables) il.DeclareLocal(v.VariableType.MetadataType == MetadataType.Single ? typeof(float) : typeof(ModelPawn));
    foreach (var i in method.Body.Instructions)
    {
        il.MarkLabel(labels[i]);
        var name = i.OpCode.Name.Replace('.', '_');
        var opcodeField = typeof(EmitCodes).GetFields().SingleOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (opcodeField == null) throw new Exception("Unmapped opcode " + i);
        var opcode = (System.Reflection.Emit.OpCode)opcodeField.GetValue(null)!;
        if (i.Operand is Instruction target) { il.Emit(opcode, labels[target]); continue; }
        if (i.Operand is float number) { il.Emit(opcode, number); continue; }
        if (i.Operand is int value) { il.Emit(opcode, value); continue; }
        if (i.Operand is TypeReference type)
        {
            Type mapped = type.FullName switch { "Verse.Pawn" => typeof(ModelPawn), "System.Single" => typeof(float), _ => throw new Exception("Unmapped type " + type) };
            il.Emit(opcode, mapped); continue;
        }
        if (i.Operand is FieldReference field)
        {
            var mapped = field.Name switch
            {
                "parent" => typeof(ModelComp).GetField(nameof(ModelComp.Parent)),
                "def" => typeof(ModelThing).GetField(nameof(ModelThing.Def)),
                "giverPickedHerbsField" => typeof(Hooks).GetField(nameof(Hooks.HerbsField)),
                "giverSpeedCache" => typeof(Hooks).GetField(nameof(Hooks.Cache)),
                _ => throw new Exception("Unmapped field " + field)
            };
            il.Emit(opcode, mapped!); continue;
        }
        if (i.Operand is MethodReference called)
        {
            MethodInfo mapped = called.Name switch
            {
                "IsHashIntervalTick" => typeof(Hooks).GetMethod(nameof(Hooks.IsHashIntervalTick))!,
                "IsValid" => typeof(Hooks).GetMethod(nameof(Hooks.IsValid))!,
                "Get" => typeof(ModelCache).GetMethod(nameof(ModelCache.Get))!,
                "Abs" => typeof(Math).GetMethod(nameof(Math.Abs), [typeof(float)])!,
                "Min" => typeof(Math).GetMethod(nameof(Math.Min), [typeof(float), typeof(float)])!,
                "GetValue" => typeof(Hooks).GetMethod(nameof(Hooks.Read))!,
                "SetValue" => typeof(Hooks).GetMethod(nameof(Hooks.Write))!,
                "op_Equality" => typeof(Hooks).GetMethod(nameof(Hooks.FieldsEqual))!,
                _ => throw new Exception("Unmapped method " + called)
            };
            il.Emit(mapped.IsStatic ? EmitCodes.Call : EmitCodes.Callvirt, mapped); continue;
        }
        if (i.Operand != null) throw new Exception("Unsupported operand " + i);
        il.Emit(opcode);
    }
    return dm;
}

static Dictionary<string, MethodDefinition> Methods(AssemblyDefinition a) => Types(a.MainModule.Types).SelectMany(t => t.Methods).ToDictionary(m => m.FullName);
static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> roots) => roots.SelectMany(t => new[] { t }.Concat(Types(t.NestedTypes)));
static string Body(MethodDefinition m, HashSet<Instruction>? omit = null, Instruction? resume = null)
{
    if (!m.HasBody) return "";
    var code = m.Body.Instructions.Where(i => omit?.Contains(i) != true).ToList();
    string Operand(object? value) => value switch
    {
        null => "", Instruction i => "target:" + code.IndexOf(omit?.Contains(i) == true ? resume! : i),
        Instruction[] list => string.Join(",", list.Select(i => code.IndexOf(i))), MemberReference r => r.FullName,
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""
    };
    return string.Join("\n", code.Select(i => i.OpCode.Name.Replace(".s", "") + ":" + Operand(i.Operand))) +
        "\nLocals:" + string.Join(";", m.Body.Variables.Select(v => v.VariableType.FullName)) +
        "\nEH:" + string.Join(";", m.Body.ExceptionHandlers.Select(h => $"{h.HandlerType}:{h.CatchType?.FullName}:{code.IndexOf(h.TryStart)}:{code.IndexOf(h.TryEnd)}:{code.IndexOf(h.HandlerStart)}:{code.IndexOf(h.HandlerEnd)}"));
}
static void Require(bool valid, string message) { if (!valid) throw new Exception(message); }
delegate void Prefix(ModelComp instance, out float state);
public class ModelDef { public float Multiplier = 2f; }
public class ModelThing { public ModelDef Def = new(); public int Offset; }
public class ModelPawn : ModelThing { public bool Eligible = true; }
public class ModelComp(ModelThing? parent, float herbs) { public ModelThing? Parent = parent; public float Herbs = herbs; }
public class ModelCache { public float Get(ModelDef def) => def.Multiplier; }
public static class Hooks
{
    public static FieldInfo? HerbsField = typeof(ModelComp).GetField(nameof(ModelComp.Herbs));
    public static ModelCache Cache = new();
    public static int Tick, Reads, EligibilityChecks;
    public static bool IsHashIntervalTick(ModelThing parent, int interval) => (Tick + parent.Offset) % interval == 0;
    public static bool IsValid(ModelPawn? pawn) { EligibilityChecks++; return pawn?.Eligible == true; }
    public static bool FieldsEqual(FieldInfo? a, FieldInfo? b) => a == b;
    public static object? Read(FieldInfo field, object instance) { Reads++; return field.GetValue(instance); }
    public static void Write(FieldInfo field, object instance, object value) => field.SetValue(instance, value);
}
