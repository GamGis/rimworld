using HarmonyLib;
using SpeciesDiversity;
using Verse;
using RimWorld;
using MengxiMagic;
int checks=0;
void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
Pawn P(int count,int max,bool female=false,bool soul=false)
{
    var p=new Pawn{Female=female,SoulLinked=soul,Ideo=new(){MaleMax=max,FemaleMax=max}};
    for(int i=0;i<count;i++)p.relations.Partners.Add(new(){Other=new Pawn(),Kind=new[]{"Lover","Fiance","Spouse"}[i%3]});
    return p;
}
var target=AccessTools.Method(typeof(MengxiUtility),nameof(MengxiUtility.IsBlockedPureLoveRomance));
ModsConfig.Active=false;MengxiRomanceCompatibility.Install();Check(Harmony.GetPatchInfo(target)==null,"Absent optional mod");
ModsConfig.Active=true;ModsConfig.IdeologyActive=false;MengxiRomanceCompatibility.Install();Check(Harmony.GetPatchInfo(target)==null,"Absent ideology");
ModsConfig.IdeologyActive=true;
var gamgi=P(1,99,soul:true);var candidate=P(0,1,true);
Check(MengxiUtility.IsBlockedPureLoveRomance(gamgi,candidate),"Original blocked harem fixture");
MengxiRomanceCompatibility.Install();MengxiRomanceCompatibility.Install();
Check(Harmony.GetPatchInfo(target).Owners.Count(x=>x=="GG.SpeciesDiversity.MengxiRomance")==1,"Idempotency");
Check(!MengxiUtility.IsBlockedPureLoveRomance(gamgi,candidate),"Unlimited male + single max-one female allowed");
var sharedIdeo=new Ideo{MaleMax=99,FemaleMax=1};gamgi.Ideo=sharedIdeo;candidate.Ideo=sharedIdeo;
Check(!MengxiUtility.IsBlockedPureLoveRomance(gamgi,candidate),"Same actual ideology: male unlimited, female max-one");
candidate.relations.Partners.Add(new(){Other=new Pawn()});
Check(MengxiUtility.IsBlockedPureLoveRomance(gamgi,candidate),"Same ideology female at her own cap still blocked");
candidate.relations.Partners.Clear();
object link=gamgi.LinkObject;
foreach(int firstMax in new[]{1,2,3,4,99})
foreach(int secondMax in new[]{1,2,3,4,99})
foreach(int firstCount in Enumerable.Range(0,7))
foreach(int secondCount in Enumerable.Range(0,7))
foreach(bool female in new[]{false,true})
foreach(bool soul in new[]{false,true})
{
    var a=P(firstCount,firstMax,female,soul);var b=P(secondCount,secondMax,!female,soul);
    bool expected=Math.Max(firstCount+1,soul?2:1)<=firstMax && Math.Max(secondCount+1,soul?2:1)<=secondMax;
    Check(MengxiUtility.IsBlockedPureLoveRomance(a,b)==!expected,"Both capacities/sex/counts/soul links respected");
    Check(a.GetLoveRelations().Count==firstCount && b.GetLoveRelations().Count==secondCount && a.SoulLinked==soul && b.SoulLinked==soul,"No relationship/link mutation");
}
var partnered=P(1,1,true);Check(MengxiUtility.IsBlockedPureLoveRomance(gamgi,partnered),"Recipient already max-one rejected");
var mono=P(1,1);Check(MengxiUtility.IsBlockedPureLoveRomance(mono,candidate),"Monogamous initiator rejection retained");
var soulOnly=P(0,1,soul:true);Check(MengxiUtility.IsBlockedPureLoveRomance(soulOnly,candidate),"Hidden soul partner is not a free mono slot");
soulOnly.Ideo.MaleMax=2;Check(!MengxiUtility.IsBlockedPureLoveRomance(soulOnly,candidate),"Hidden soul partner explicitly poly allowed");
var existingA=P(0,1);var existingB=P(0,1,true);
existingA.relations.Partners.Add(new(){Other=existingB,Kind="Fiance"});existingB.relations.Partners.Add(new(){Other=existingA,Kind="Fiance"});
Check(!MengxiUtility.IsBlockedPureLoveRomance(existingA,existingB),"Existing pair proposal does not count a second partner");
var deadPartner=P(0,1);deadPartner.relations.Partners.Add(new(){Other=new Pawn(),Dead=true});
Check(!MengxiUtility.IsBlockedPureLoveRomance(deadPartner,candidate),"Dead relations do not consume native slot");
var allowedOriginal=P(4,1);allowedOriginal.NativeBlocked=false;
int queries=HistoryEvent.Queries;Check(!MengxiUtility.IsBlockedPureLoveRomance(allowedOriginal,partnered) && HistoryEvent.Queries==queries,"Original allows unchanged even if ideology would reject");
var noIdeo=P(1,99);noIdeo.Ideo=null;Check(MengxiUtility.IsBlockedPureLoveRomance(noIdeo,candidate),"No ideology fails closed");
var noRelations=P(0,99);noRelations.relations=null;Check(MengxiUtility.IsBlockedPureLoveRomance(noRelations,candidate),"Incomplete relations fail closed");
var fault=P(1,99);fault.ReadError=true;Check(MengxiUtility.IsBlockedPureLoveRomance(fault,candidate),"Policy exception keeps rejection");
MengxiUtility.Throw=true;var optionalFault=P(0,99);Check(MengxiUtility.IsBlockedPureLoveRomance(optionalFault,candidate),"Optional exception keeps rejection");MengxiUtility.Throw=false;
Check(Log.Warnings.Count==1,"Diagnostic warning bounded");
ModsConfig.IdeologyActive=false;Check(MengxiUtility.IsBlockedPureLoveRomance(gamgi,candidate),"Runtime ideology-off leaves original");ModsConfig.IdeologyActive=true;
Check(!MengxiUtility.IsBlockedPureLoveRomance(null,candidate) && !MengxiUtility.IsBlockedPureLoveRomance(candidate,candidate),"Null/self original behavior");
// This hook only releases a mod veto; a caller's independent age/consent rules remain.
candidate.Age=14;bool eligible=!MengxiUtility.IsBlockedPureLoveRomance(gamgi,candidate) && candidate.Age>=16;
Check(!eligible && ReferenceEquals(link,gamgi.LinkObject),"Other caller gates and soul-link object unchanged");
Console.WriteLine($"PASS {checks} assertions: actual compatibility source/current Harmony; both sex/count limits, existing/dead partners, hidden soul bond, fail-closed missing data, optional absence/idempotency and no relation/link changes.");
Console.WriteLine("Fixture ideology and engine, not real game/save/romance execution; native API/JIT checked separately.");
