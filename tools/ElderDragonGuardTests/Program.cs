using System.Reflection;
using System.Runtime.CompilerServices;
using GGLoadDiagnostics.Compatibility;
using HarmonyLib;
using Verse;

int assertions = 0;
void Check(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
var target = AccessTools.DeclaredMethod(typeof(ElderDragonMaid.Patch_LoverGuard), "Postfix");
ElderDragonLoverGuardCompatibility.Install();
Check(Harmony.GetPatchInfo(target) == null, "Absent mod patched");
ModsConfig.Active = true;
ElderDragonLoverGuardCompatibility.Install();
ElderDragonLoverGuardCompatibility.Install();
Check(Harmony.GetPatchInfo(target).Owners.Count(o => o == ElderDragonLoverGuardCompatibility.Owner) == 1, "Double install");
var tracker = new object();
for (int i = 0; i < 1000; i++) {
    Pawn victim = new Pawn { relations = (i % 2 == 0 ? null : tracker) };
    var attacker = new Pawn(); var damage = new DamageInfo { Attacker = attacker };
    int before = ElderDragonMaid.Patch_LoverGuard.Calls;
    target.Invoke(null, new object[] { victim, damage, i });
    Check(ElderDragonMaid.Patch_LoverGuard.Calls == before + (victim.relations == null ? 0 : 1), "Wrong callback exclusion");
    Check(ReferenceEquals(victim.relations, i % 2 == 0 ? null : tracker), "Tracker modified");
    if (victim.relations != null) {
        Check(ReferenceEquals(ElderDragonMaid.Patch_LoverGuard.LastPawn, victim), "Victim changed");
        Check(ReferenceEquals(ElderDragonMaid.Patch_LoverGuard.LastDamage.Attacker, attacker), "Damage changed");
        Check(ElderDragonMaid.Patch_LoverGuard.LastAmount == i, "Damage amount changed");
    }
}
int nullBefore = ElderDragonMaid.Patch_LoverGuard.Calls;
target.Invoke(null, new object[] { null, default(DamageInfo), 1f });
Check(ElderDragonMaid.Patch_LoverGuard.Calls == nullBefore, "Null victim allowed");
Check(Log.Warnings == 0, "Unexpected install warning");
new Harmony(ElderDragonLoverGuardCompatibility.Owner).Unpatch(target, HarmonyPatchType.All, ElderDragonLoverGuardCompatibility.Owner);
Console.WriteLine($"PASS {assertions} production guard/Harmony assertions: absent mod, idempotency, null/missing tracker, tracked non-humanlike victims, unchanged callback inputs/state. Fixture engine only.");

namespace Verse {
    [AttributeUsage(AttributeTargets.Class)] public sealed class StaticConstructorOnStartupAttribute : Attribute { }
    public sealed class Pawn { public object relations; }
    public struct DamageInfo { public Pawn Attacker; }
    public static class ModsConfig { public static bool Active; public static bool IsActive(string id) => Active && id == "Minaduk1.ElderDragonMaid"; }
    public static class Log { public static int Warnings; public static void Message(string text) { } public static void Warning(string text) { Warnings++; } }
}
namespace ElderDragonMaid {
    public static class Patch_LoverGuard {
        public static int Calls; public static Pawn LastPawn; public static DamageInfo LastDamage; public static float LastAmount;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Postfix(Pawn pawn, DamageInfo damage, float amount) {
            _ = pawn.relations.ToString(); Calls++; LastPawn = pawn; LastDamage = damage; LastAmount = amount;
        }
    }
}
