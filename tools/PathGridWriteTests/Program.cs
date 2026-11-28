using GGLoadDiagnostics.FloorTrace;
using HarmonyLib;
using Verse;
using Verse.AI;
int checks=0;void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
IntVec3 cell=new(3);int Records()=>Log.Messages.Count(m=>m.StartsWith("[GG PathGridWrite] ")&&!m.Contains("installed"));
(Map map,PathGrid grid,Building wall) Setup(int floor=0){
    var map=new Map();foreach(int f in new[]{0,1,7}){var grid=new PathGrid(map);map.Layers[f]=new(){pathing=new(){Normal=new(){pathGrid=grid}}};}
    var wall=new Building{Floor=floor,Position=cell};map.Layers[floor].edificeGrid.Cells[cell]=wall;map.Layers[floor].thingGrid.Cells[cell]=[wall];
    var own=map.Layers[floor].pathing.Normal.pathGrid;own.Grid_Unsafe[map.cellIndices.CellToIndex(cell)]=10000;map.Context=floor;return(map,own,wall);
}
void Recalc(PathGrid grid,bool notified=false)=>grid.RecalculatePerceivedPathCostAt(cell,ref notified);
var method=AccessTools.DeclaredMethod(typeof(PathGrid),"RecalculatePerceivedPathCostAt",[typeof(IntVec3),typeof(bool).MakeByRefType()]);
ModsConfig.Active=false;PathGridWriteTrace.Install();Check(Harmony.GetPatchInfo(method)==null,"Absent optional mod installs nothing");
ModsConfig.Active=true;PathGridWriteTrace.Install();PathGridWriteTrace.Install();Check(Harmony.GetPatchInfo(method).Owners.Count(x=>x=="GG.LoadDiagnostics.PathGridWriteTrace")==1,"Idempotent observer");
var (map,grid,wall)=Setup();int count=Records();Recalc(grid);Check(Records()==count&&grid.Grid_Unsafe[3]==10000,"Correct wall remains impassable, no log");
map.Context=1;bool notified=false;grid.RecalculatePerceivedPathCostAt(cell,ref notified);
Check(grid.Grid_Unsafe[3]==30&&notified,"Original wrong-floor write/result retained, no repair");
Check(Records()==count+1,"Nested public/direct write has one report");
string record=Log.Messages.Last();Check(record.Contains("BECAME_PASSABLE")&&record.Contains("ownerFloor=0")&&record.Contains("before=10000 after=30")&&record.Contains("calculationPostContext=1")&&record.Contains("wall/Wall/f=0"),"Owner, actual wrong calculation context, old/new and wall retained");
Check(record.Contains("boundary=RecalculatePerceivedPathCostAt")&&record.Contains("calculatedCalls=1"),"Correct outer write boundary");
int calls=grid.Calls;Recalc(grid,true);Check(grid.Calls==calls+1&&Records()==count+2,"Public direct-assignment branch captured");
Recalc(grid,true);Check(Records()==count+2,"Repeated equivalent anomaly deduplicated");
var deferred=Setup();deferred.map.Context=1;deferred.grid.Dirty=true;int initial=Records();Recalc(deferred.grid);
Check(Records()==initial&&deferred.grid.Grid_Unsafe[3]==10000,"Deferred marking is not a write");
deferred.grid.ReEnableIncrementalDirtying();Check(Records()==initial+1&&deferred.grid.Grid_Unsafe[3]==30,"Dirty flush caller captured without preventing it");
Check(Log.Messages.Last().Contains("boundary=RecalcuateCellDirect")&&Log.Messages.Last().Contains("ReEnableIncrementalDirtying"),"Flush boundary and caller retained");
var upper=Setup(7);upper.map.Context=1;initial=Records();Recalc(upper.grid);Check(Records()==initial+1&&Log.Messages.Last().Contains("ownerFloor=7"),"Owner determined by identity/catalog, not current floor or fixed two-floor assumption");
var removed=Setup();removed.map.Context=1;removed.grid.DuringCalculation=()=>removed.wall.Spawned=false;initial=Records();Recalc(removed.grid);Check(Records()==initial,"Removed wall not blamed");
var door=Setup();door.map.Layers[0].edificeGrid.Cells[cell]=new RimWorld.Building_Door();initial=Records();Recalc(door.grid);Check(Records()==initial,"Doors filtered");
var nonNormal=Setup();nonNormal.grid.def.defName="Flying";nonNormal.map.Context=1;initial=Records();Recalc(nonNormal.grid);Check(Records()==initial&&nonNormal.grid.Grid_Unsafe[3]==30,"Other grids left alone");
var empty=Setup();empty.map.Layers[0].edificeGrid.Cells.Clear();empty.map.Context=1;initial=Records();Recalc(empty.grid);Check(Records()==initial,"Ordinary passable cells filtered");
var nested=Setup();nested.map.Context=1;var inner=Setup(7);inner.map.Context=1;nested.grid.DuringCalculation=()=>{nested.grid.DuringCalculation=null;Recalc(inner.grid);};initial=Records();Recalc(nested.grid);Check(Records()==initial+2,"Distinct nested writes restore outer frame");
foreach(bool after in new[]{false,true}){
    var errorCase=Setup();errorCase.map.Context=1;var error=new InvalidOperationException("native-original");
    if(after)errorCase.grid.AfterError=error;else errorCase.grid.BeforeError=error;
    bool same=false;try{Recalc(errorCase.grid);}catch(Exception e){same=ReferenceEquals(error,e);}Check(same,"Native error object preserved");
    errorCase.grid.AfterError=null;errorCase.grid.BeforeError=null;Recalc(errorCase.grid);
    Check(errorCase.grid.Grid_Unsafe[3]==30,"Exception frame cleanup leaves later write running");
}
var failure=Setup();failure.map.Context=1;failure.map.ReadError=true;Recalc(failure.grid);Check(failure.grid.Grid_Unsafe[3]==30,"Optional reader failure does not stop original");
failure.map.ReadError=false;failure.grid.Grid_Unsafe[3]=10000;Log.Throw=true;Recalc(failure.grid);Log.Throw=false;
Check(failure.grid.Grid_Unsafe[3]==30,"Logger failure does not stop original");Check(Log.Warnings.Count==1,"Observer failures warn once");
var capped=Setup();capped.map.Context=1;initial=Records();for(int i=0;i<100;i++){capped.grid.Forced=10+i;Recalc(capped.grid,true);}
Check(Records()-initial==24&&capped.grid.Calls==100&&capped.grid.Grid_Unsafe[3]==109,"Map detail cap does not cap native work");
for(int before=-1;before<11001;before+=100)for(int after=-1;after<11001;after+=100)foreach(bool calc in new[]{false,true})foreach(bool own in new[]{false,true}){
    bool expected=own&&after>=0&&after<10000&&(before!=after||calc);
    Check((PathGridWriteBudget.Classify(before,after,calc,own)!=null)==expected,"Classification boundary matrix");
}
var budget=new PathGridWriteBudget();Parallel.For(0,200,i=>budget.Take(i.ToString()));Check(budget.Count==24,"Concurrent diagnostic budget bounded");
Console.WriteLine($"PASS {checks} assertions: actual observer/current Harmony with fixture engine. Real wrong-floor normal-grid corruption reproduced; diagnostic preserves native writes/results/errors, captures normal/direct/deferred callers, nested scopes, catalog owner and bounded output.");
Console.WriteLine("Not a real settlement or culprit reproduction. Actual1.7 APIs/wrappers/IL write coverage checked separately.");
