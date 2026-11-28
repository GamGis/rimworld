using System.Reflection;
using HarmonyLib;
using RimWorld;
using SpeciesDiversity;
using Verse;

int assertions = 0;
void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
void Throws(Action action, string message)
{
    bool threw = false; try { action(); } catch (NullReferenceException) { threw = true; }
    Check(threw, message);
}
Map MakeMap(int id, int lights)
{
    var map = new Map { uniqueID = id };
    map.powerNetManager = new PowerNetManager { map = map };
    for (int i = 0; i < lights; i++)
    {
        var thing = new Thing { ThingID = "lamp" + i, Map = map };
        thing.Glower = new CompGlower { parent = thing, Lit = true };
        thing.Trader = new CompPowerTrader { parent = thing };
        map.Things.Add(thing);
    }
    return map;
}
var mapInit = AccessTools.Method(typeof(Map), "FinalizeInit");
var reconnect = AccessTools.Method(typeof(LogicalFloors.FloorPowerUpdate), "ConnectionsOnOwnFloor");
var lighting = AccessTools.Method(typeof(CompGlower), "UpdateLit");
ModsConfig.Active = false;
LogicalFloorLightingCompatibility.Install();
Check(new[] { mapInit, reconnect, lighting }.All(x => Harmony.GetPatchInfo(x) == null), "Absent mod added global patches");
var failed = MakeMap(1, 1);
Throws(failed.FinalizeInit, "Original early lighting failure not reproduced");
Check(!failed.Initialized && failed.Things[0].Trader.Reconnects == 0, "Original fixture did not abort before reconnect");
var validate = AccessTools.Method(typeof(LogicalFloorLightingCompatibility), "ValidateNativeRefreshOwner");
bool rejected = false;
try { validate.Invoke(null, new object[] { AccessTools.Method(typeof(Map), "InvalidFinalize") }); }
catch (TargetInvocationException exception) when (exception.InnerException is NotSupportedException) { rejected = true; }
Check(rejected, "Unknown native refresh ownership accepted");
ModsConfig.Active = true;
LogicalFloorLightingCompatibility.Install();
LogicalFloorLightingCompatibility.Install();
foreach (var target in new[] { mapInit, reconnect, lighting })
    Check(Harmony.GetPatchInfo(target).Owners.Count(x => x == "GG.SpeciesDiversity.LogicalFloorLighting") == 1, "Missing/duplicate patch owner");

for (int count = 0; count <= 64; count++)
{
    var map = MakeMap(100 + count, count);
    map.FinalizeInit();
    Check(map.Initialized && map.powerNetManager.Runs == 1, "Finalization/reconnection did not complete");
    foreach (var thing in map.Things)
    {
        Check(!thing.Trader.PowerOn && thing.Trader.Reconnects == 1, "Original power mutation/reconnection lost");
        Check(thing.OtherSignalReceivers == 1, "Non-light power signals suppressed");
        Check(!thing.Glower.Lit && thing.Glower.Updates == 1, "Native late lighting refresh lost");
        thing.Trader.PowerOn = true;
        Check(thing.Glower.Lit && thing.Glower.Updates == 2, "Normal runtime lighting no longer immediate");
    }
}
Check(Log.Warnings.Count == 0, "Healthy initialization emitted warnings");
var outside = MakeMap(300, 1);
Throws(() => outside.Things[0].Glower.UpdateLit(null), "Null-map error outside the boundary was swallowed");
Throws(() => outside.powerNetManager.UpdatePowerNetsAndConnections_First(), "Non-initialization reconnection was guarded");
var before = MakeMap(301, 1);
before.BeforePower = () => before.Things[0].Glower.UpdateLit(null);
Throws(before.FinalizeInit, "Non-reconnection error during map initialization was swallowed");

var outer = MakeMap(400, 1);
var inner = MakeMap(401, 2);
outer.powerNetManager.ReconnectHook = () => inner.FinalizeInit();
outer.FinalizeInit();
Check(outer.Initialized && inner.Initialized, "Nested map frames not restored");
Check(outer.Things[0].Glower.Updates == 1 && inner.Things.All(x => x.Glower.Updates == 1), "Nested native refresh changed");
var mismatch = MakeMap(500, 1);
var other = MakeMap(501, 1); other.ManagersReady = true;
mismatch.powerNetManager.ReconnectHook = () => other.Things[0].Glower.UpdateLit(other);
mismatch.FinalizeInit();
Check(other.Things[0].Glower.Updates == 1, "Unrelated map lighting suppressed");

var exceptional = MakeMap(600, 1);
var original = new InvalidOperationException("fixture unrelated map initialization error");
exceptional.ThrowAfterPower = original;
Exception observed = null;
try { exceptional.FinalizeInit(); } catch (Exception exception) { observed = exception; }
Check(ReferenceEquals(observed, original), "Original map exception replaced/swallowed");
Throws(() => exceptional.Things[0].Glower.UpdateLit(null), "Initialization context leaked after failure");
var reconnectFailure = MakeMap(601, 1);
reconnectFailure.powerNetManager.ReconnectHook = () => throw original;
observed = null;
try { reconnectFailure.FinalizeInit(); } catch (Exception exception) { observed = exception; }
Check(ReferenceEquals(observed, original), "Original reconnect exception replaced/swallowed");
Throws(() => reconnectFailure.Things[0].Glower.UpdateLit(null), "Reconnection context leaked after failure");

var nullArgument = MakeMap(700, 1);
nullArgument.powerNetManager.ReconnectHook = () => nullArgument.Things[0].Glower.UpdateLit(null);
nullArgument.FinalizeInit();
Check(nullArgument.Initialized && nullArgument.Things[0].Glower.Updates == 1, "Null early argument did not recover through native PostMapInit");
Check(Log.Messages.Any(x => x.Contains("null-map=True")), "Null-argument diagnostic missing");
Check(Log.Warnings.Any(x => x.Contains("original error retained")), "Failed-init diagnostic missing");
Console.WriteLine($"PASS {assertions} assertions: actual RN source/real Harmony; 0..64 lights, native final refresh, original power/reconnection/non-light signals, normal runtime/unrelated-map lighting, nested scopes, original exceptions and context cleanup.");
Console.WriteLine("Fixture game/power/lighting only; actual game/save and real map rendering not invoked.");
