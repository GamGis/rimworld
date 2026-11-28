using HarmonyLib;
using Verse;
using SpeciesDiversity;
using LogicalFloors;
using PumpkinLib.Flight;
int checks=0;
void Check(bool v,string why){checks++;if(!v)throw new Exception(why);}
var spawn=AccessTools.Method(typeof(GenSpawn),nameof(GenSpawn.SpawnBuildingAsPossible));
var pumpkin=AccessTools.Method(typeof(PumpkinFlightPatch_SpawnBuilding),"Prefix");
var dd=AccessTools.Method(typeof(BuildingLoadScope),"Prefix");
var p=new Harmony("pumpkin.pumpkinlibrary.flight"); var d=new Harmony("moont.dd.logicalfloors");
void InstallExternal(bool ddFirst)
{
    p.Unpatch(spawn,HarmonyPatchType.All,p.Id);d.Unpatch(spawn,HarmonyPatchType.All,d.Id);
    void P()=>p.Patch(spawn,prefix:new HarmonyMethod(pumpkin));
    void D()=>d.Patch(spawn,prefix:new HarmonyMethod(dd),postfix:new HarmonyMethod(typeof(BuildingLoadScope),"Postfix"));
    if(ddFirst){D();P();}else{P();D();}
}
Map MapWith(int floor=0)=>new(){Grids={ [floor]=[new Thing{Floor=floor}] }};
InstallExternal(false);
var old=new Building{Floor=2}; var map=MapWith(); GenSpawn.SpawnBuildingAsPossible(old,map,true);
Check(old.Refunded && old.RefundFloor==0 && BuildingLoadScope.Entries==0,"Reproduce actual false ground collision and skipped DDLF prefix");
PumpkinFloorLoadingCompatibility.Install();Check(Harmony.GetPatchInfo(pumpkin)==null,"Absent integrations install nothing");
ModsConfig.Active.Add("moont.dd.logicalfloors");PumpkinFloorLoadingCompatibility.Install();Check(Harmony.GetPatchInfo(pumpkin)==null,"Pumpkin absent installs nothing");
ModsConfig.Active.Add("pumpkin.pumpkinlibrary");PumpkinFloorLoadingCompatibility.Install();PumpkinFloorLoadingCompatibility.Install();
Check(Harmony.GetPatchInfo(pumpkin).Owners.Count(x=>x=="GG.SpeciesDiversity.PumpkinFloorLoading")==1,"Idempotent wrapper");
foreach(bool ddFirst in new[]{false,true})
{
    InstallExternal(ddFirst);
    foreach(int floor in new[]{1,2,11})
    for(int i=0;i<30;i++)
    {
        var m=MapWith();var b=new Building{Floor=floor};GenSpawn.SpawnBuildingAsPossible(b,m,true);
        Check(b.Spawned && !b.Refunded && b.SpawnFloor==floor,"Upper placement ignores projected ground only");
        Check(m.Context==0 && FloorScope.Active==0,"Normal scope cleanup");
        var blocked=MapWith(floor);var c=new Building{Floor=floor};GenSpawn.SpawnBuildingAsPossible(c,blocked,true);
        Check(c.Refunded && !c.Spawned && c.RefundFloor==floor,"Genuine same-floor blockers still refund");
        Check(blocked.Context==0 && FloorScope.Active==0,"Refund scope cleanup");
    }
    foreach(bool flying in new[]{false,true})
    {
        var m=new Map{Grids={ [2]=[new Thing{Floor=2,Pawn=true,Flying=flying}] }};
        var b=new Building{Floor=2};GenSpawn.SpawnBuildingAsPossible(b,m,true);
        Check(b.Spawned==flying && b.Refunded!=flying,"Pumpkin high-flight exemption retained");
    }
    int queue=BuildingLoadScope.Queued,bodies=PumpkinFlightPatch_SpawnBuilding.Bodies;
    var stair=new Building{Floor=1,Stair=true};var sm=MapWith(1);GenSpawn.SpawnBuildingAsPossible(stair,sm,true);
    Check(BuildingLoadScope.Queued==queue+1 && !stair.Spawned && !stair.Refunded,"Native DDLF stair deferral exactly once");
    Check(PumpkinFlightPatch_SpawnBuilding.Bodies==bodies && sm.Context==0 && FloorScope.Active==0,"Deferred stair skips Pumpkin body and restores context");
    var ordinary=new Building{Floor=2}; var om=new Map();int entries=BuildingLoadScope.Entries;
    GenSpawn.SpawnBuildingAsPossible(ordinary,om,false);
    Check(ordinary.Spawned && BuildingLoadScope.Entries==entries+1 && om.Context==0,"Non-load uses only original DDLF policy");
    var ground=new Building();int before=BuildingLoadScope.Entries;
    GenSpawn.SpawnBuildingAsPossible(ground,new Map(),true);
    Check(ground.Spawned && BuildingLoadScope.Entries==before+(ddFirst?1:0),"Ground behavior unchanged");
    var nestedMap=MapWith();var inner=new Building{Floor=2};
    var outer=new Building{Floor=1,During=()=>{GenSpawn.SpawnBuildingAsPossible(inner,nestedMap,true);Check(nestedMap.Context==1,"Nested restoration to outer layer");}};
    GenSpawn.SpawnBuildingAsPossible(outer,nestedMap,true);
    Check(outer.Spawned && inner.Spawned && nestedMap.Context==0 && FloorScope.Active==0,"Nested loading retained");
}
// Exception tests use the observed Pumpkin-first order. The canonical bridge must
// retain an out scope assigned before a throw, without reflection copy-back.
InstallExternal(false);
foreach(string point in new[]{"canonical-before","canonical-after","pumpkin"})
{
    var error=new InvalidOperationException(point);var m=MapWith();var b=new Building{Floor=2};
    if(point=="canonical-before")BuildingLoadScope.BeforeError=error;
    if(point=="canonical-after")BuildingLoadScope.AfterError=error;
    if(point=="pumpkin")b.Error=error;
    bool caught=false;try{GenSpawn.SpawnBuildingAsPossible(b,m,true);}catch(Exception actual){caught=ReferenceEquals(actual,error);}
    Check(caught,"Original exception instance retained: "+point);
    Check(m.Context==0 && FloorScope.Active==0,"Exceptional scope cleanup: "+point);
    BuildingLoadScope.BeforeError=null;BuildingLoadScope.AfterError=null;
}
Check(GenSpawn.NativeCalls==2,"Native original only runs for two non-load fixtures");
Console.WriteLine($"PASS {checks} checks: original conflict reproduced; both prefix orders; same-floor collisions, high-flying pawn rule, canonical stair deferral, normal/ground paths, nested loading and original exceptions retained.");
Console.WriteLine("Actual compatibility source and current Harmony, fixture game/mod models only. No real save/game loaded.");
