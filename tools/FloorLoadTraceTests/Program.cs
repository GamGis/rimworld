using GGLoadDiagnostics.FloorTrace;
using HarmonyLib;
using Verse;

int assertions = 0;
void Check(bool ok, string message) { assertions++; if(!ok) throw new Exception(message); }
Building B(int f = 1) => new() { ThingID="fridge", def=new() {defName="fridge"}, Floor=f };
Map M(bool blocked=true) => new() { uniqueID=42, Grid=blocked ? [new Thing { ThingID="wall-id", def=new(){defName="wall"}, Floor=0 }] : [] };
int Details() => Log.Messages.Count(x=>x.Contains("REFUND map="));
void Run(Map m, Building b, bool load=true) { m.Load=()=>GenSpawn.SpawnBuildingAsPossible(b,m,load); m.FinalizeLoading(); }
var target = AccessTools.Method(typeof(GenSpawn),nameof(GenSpawn.SpawnBuildingAsPossible));
ModsConfig.Active=false; FloorLoadRefundTrace.Install();
Check(Harmony.GetPatchInfo(target)==null,"Absent mod must install nothing");
var baseline=B(); Run(M(),baseline); Check(baseline.Refunded,"Fixture original refund");
ModsConfig.Active=true; FloorLoadRefundTrace.Install(); FloorLoadRefundTrace.Install();
Check(Harmony.GetPatchInfo(target).Owners.Count(x=>x=="GG.LoadDiagnostics.FloorTrace")==1,"Idempotent owner");
int initial=Details(); var fridge=B(2); Run(M(),fridge);
Check(fridge.Refunded && !fridge.Spawned,"Observation must not prevent refund");
Check(Details()==initial+1,"One detailed record");
var detail=Log.Messages.Last(x=>x.Contains("REFUND map="));
Check(detail.Contains("savedFloor=2") && detail.Contains("readContext=0") && detail.Contains("wall-id/wall/floor=0"),"Actual wrong-floor occupant recorded");
Check(detail.Contains("SpawningWipes=true") && detail.Contains("SpawnBuildingAsPossible"),"Decision/caller recorded");
Check(fridge.Floor==2,"Diagnostic must not change membership");
foreach(int floor in new[]{0,11}) { int n=Details(); var b=B(floor); Run(M(),b); Check(b.Refunded && Details()==n,"Ground/basement filtered"); }
int outside=Details(); var noLoad=B(); Run(M(),noLoad,false); Check(noLoad.Refunded && Details()==outside,"Normal runtime filtered");
var free=B(); int start=Details(); Run(M(false),free); Check(free.Spawned && !free.Refunded && Details()==start,"Successful native placement retained");
GenSpawn.SpawnBuildingAsPossible(B(),M(),true); Check(Details()==start,"No map-load scope filtered");

// Nested ground spawn must not be attributed to an upper building.
int nestedStart=Details(); var outer=B(); var inner=B(0); var nestedMap=M(false);
outer.DuringSpawn=()=>GenSpawn.SpawnBuildingAsPossible(inner,M(),true);
Run(nestedMap,outer);
Check(inner.Refunded && outer.Spawned && Details()==nestedStart,"Nested unrelated attempt isolated");

// A separate map load restores both session and outer attempt.
var innerMap=M(); var outerMap=M(); var nestedUpper=B(2); var outerUpper=B();
outerUpper.DuringSpawn=()=>Run(innerMap,nestedUpper);
int mapStart=Details(); Run(outerMap,outerUpper);
Check(Details()==mapStart+2 && nestedUpper.Refunded && outerUpper.Refunded,"Nested map scopes restored");

// The native exception instance must survive both diagnostic finalizers.
var original = new InvalidOperationException("native refund failed"); GenSpawn.NativeError=original;
bool caught=false; try {Run(M(),B());} catch(Exception e) { caught=ReferenceEquals(e,original); }
Check(caught,"Original exception preserved"); GenSpawn.NativeError=null;
int restored=Details(); GenSpawn.SpawnBuildingAsPossible(B(),M(),true); Check(Details()==restored,"Exception scope cleanup");

// Optional-reader/logging failure never changes the original gameplay result.
var bad=B(); bad.FailRead=true; Run(M(),bad); Check(bad.Refunded,"Reader failure does not suppress original");
Log.Throw=true; var badLog=B(); Run(M(),badLog); Check(badLog.Refunded,"Logger failure does not suppress original"); Log.Throw=false;
int capStart=Details(); var capMap=M(); capMap.Load=()=>{for(int i=0;i<100;i++) GenSpawn.SpawnBuildingAsPossible(B(),capMap,true);};
capMap.FinalizeLoading(); Check(Details()-capStart==FloorLoadRefundTrace.DetailLimit,"Per-load detail cap");
Check(Log.Messages.Last().Contains("refunds=100") && Log.Messages.Last().Contains("detailed=64"),"Capped counts stay accurate");
int next=Details(); Run(M(),B()); Check(Details()==next+1,"Budget resets next load");
Check(GenSpawn.Calls==GenSpawn.RefundCalls+2,"Only fixture's two free placements avoid native refund");
Console.WriteLine($"PASS {assertions} assertions: observation preserves native placement/refund and exception; optional absence, idempotency, actual blocker/context/caller, nested scopes, logger failure, normal play filtering and per-load cap.");
Console.WriteLine("Actual diagnostic source and current Harmony; fixture engine only. No real save/game loaded.");
