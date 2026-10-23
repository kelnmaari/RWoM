using System.Reflection;
using RimWorld;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;
internal static partial class ReforgePaidFireclawTests
{
    static List<Thing> Controllers=>(List<Thing>)typeof(ReforgeFireclawNativeTests).GetField("Controllers",Static)!.GetValue(null)!;
    static void Impact(Projectile p,bool shield=false)=>T("Projectile_Fireclaw").GetMethod("Impact",Instance)!.Invoke(p,[null,shield]);
    static IEnumerable<TestCase> DispatchCases()
    {
        foreach(string changed in new[]{"roof","origin","paidSequence","generation","passive","source","targetTag"})yield return new("ReforgePaidFireclaw.PostStampMutation."+changed,f=>Run(f,w=>{
            OnStamp=p=>{var b=p.GetType().GetField("binding",Instance)!.GetValue(p)!;switch(changed){case "roof":w.Roof(true);break;case "origin":Set(p,"origin",new UnityEngine.Vector3(6.5f,0,5.5f));break;case "paidSequence":Set(b,"paidSequence",2L);break;case "generation":Set(b,"preparationGeneration",2L);break;case "passive":Set(b,"Passive",1);break;case "source":Set(b,"Source",new IntVec3(6,0,5));break;case "targetTag":Set(p,"usedTarget",new LocalTargetInfo(w.Target.Position));break;}};
            Check.Equal(true,w.Begin(),"begin");Strip(w.Driver);Advance(w,160);Check.Equal("Faulted",Get(w.Receipt!,"Status")!.ToString(),"post-stamp verification rejects changed immutable/native snapshot");Check.Equal(1,Created.Count,"post-stamp retained observation; create="+CreateEntries+" spawn="+SpawnEntries+" stamp="+StampEntries+" candidate="+Get(w.Pending!,"Candidate")+" diagnostic="+Get(w.Receipt!,"FaultDiagnostic"));Check.Equal(0,Created.Single().DamageAmount,"mutated snapshot revoked");Check.Equal(.5f,w.Mana.CurLevel,"accepted cost retained");
        }));
        foreach(string phase in new[]{"spawn","launch","stamp"})yield return new("ReforgePaidFireclaw.PaidSink."+phase,f=>Run(f,w=>{
            Action<Projectile> observe=p=>{
                Check.Equal(.5f,w.Mana.CurLevel,"debit precedes callbacks");Check.Equal("Executing",Get(w.Receipt!,"Status")!.ToString(),"receipt accepted");Check.Equal("Dispatching",Get(w.Pending!,"Status")!.ToString(),"preparation consumed");
                Check.Equal(0,p.DamageAmount,"partial paid carrier inert");Check.Equal(false,Primitive(w,p),"primitive authority route denies latch");
                var value=T("FireclawBinding").GetMethod("Create",Static)!.Invoke(null,[p,w.Pawn,Get(w.Archive,"Binding"),0,w.Pawn.Position]);
                Check.Equal(false,(bool)T("Projectile_Fireclaw").GetMethod("TryStamp",Instance)!.Invoke(p,[value])!,"primitive stamp sink independently rejects paid latch");
                Check.Equal(false,w.BeginClaw(2,2),"reentrant alternate refused");Check.Equal(false,w.Shared.Begin(2,2),"reentrant Fireball refused");
            };
            if(phase=="spawn")OnSpawn=observe;else if(phase=="launch")OnLaunch=observe;else OnStamp=observe;
            Release(w);Check.Equal(56,Created.Single().DamageAmount,"finalized only after callbacks return");
        }));
        foreach(string phase in new[]{"spawn","launch","stamp"})yield return new("ReforgePaidFireclaw.EarlyImpact."+phase,f=>Run(f,w=>{
            Action<Projectile> early=p=>Impact(p);if(phase=="spawn")OnSpawn=early;else if(phase=="launch")OnLaunch=early;else OnStamp=early;
            Check.Equal(true,w.Begin(),"begin");Strip(w.Driver);Advance(w,160);Check.Equal("Faulted",Get(w.Receipt!,"Status")!.ToString(),"partial impact cannot finalize");Check.Equal(0,Controllers.Count,"partial impact no controller");Check.Equal(.5f,w.Mana.CurLevel,"accepted debit retained");Check.Equal(0,Created.Single().DamageAmount,"candidate consumed");
        }));
        foreach(string phase in new[]{"spawn","launch","stamp"})foreach(bool withoutPending in new[]{false,true})yield return new($"ReforgePaidFireclaw.PartialSave.{phase}.{withoutPending}",f=>Run(f,w=>{
            string? saved=null;Action<Projectile> save=p=>{saved=Save(f,w);Check.Equal(0,p.DamageAmount,"saving does not authorize partial candidate");};
            if(phase=="spawn")OnSpawn=save;else if(phase=="launch")OnLaunch=save;else OnStamp=save;
            Release(w);Check.Equal(56,Created.Single().DamageAmount,"saving does not cancel continuing original");OnSpawn=OnLaunch=OnStamp=null;
            if(withoutPending)saved=Change(saved!,d=>{var a=d.SelectSingleNode("/root/data/TM_ReforgeCareer")!;a.RemoveChild(a["fireballPreparation"]!);a.RemoveChild(a["fireballPreparationCommitted"]!);});
            BeforeDestroy=p=>{Check.Equal(0,p.DamageAmount,"revoked before throwing native cleanup");throw new InvalidOperationException("retain disabled partial for resave");};
            Load(f,w,saved!);Check.Equal(0,Created.Single().DamageAmount,"partial save refuses loaded continuation");Check.Equal(false,Primitive(w,Created.Single()),"partial cannot primitive stamp");
            if(!withoutPending)Check.Equal(false,w.Rebind(),"dispatch cannot rebind");Load(f,w,Save(f,w));Check.Equal(0,Created.Single().DamageAmount,"partial invalid sticky on resave");BeforeDestroy=null;Impact(Created.Single());Check.Equal(0,Controllers.Count,"partial loaded carrier never emits");Check.Equal(.5f,w.Mana.CurLevel,"no refund");
        }));
        foreach(string mutation in new[]{"origin","originY","nanDestination","cover","equipment","equipmentDef","friendlyFire","lifetime","extraDamage","override","requestedFlags","targetTag","targetIdentity","targetMove","sourceMove","rank","passive","authority","tick","roof","candidateDef","candidateType","job"})yield return new("ReforgePaidFireclaw.CallbackMutation."+mutation,f=>Run(f,w=>{
            OnLaunch=p=>{
                switch(mutation){
                    case "origin":Set(p,"origin",new UnityEngine.Vector3(6.5f,0,5.5f));break;
                    case "originY":Set(p,"origin",new UnityEngine.Vector3(5.5f,1,5.5f));break;
                    case "nanDestination":Set(p,"destination",new UnityEngine.Vector3(float.NaN,0,5.5f));break;
                    case "cover":Set(p,"targetCoverDef",w.Target.def);break;
                    case "equipment":Set(p,"equipment",w.Target);break;
                    case "equipmentDef":Set(p,"equipmentDef",w.Target.def);break;
                    case "friendlyFire":Set(p,"preventFriendlyFire",true);break;
                    case "lifetime":Set(p,"lifetime",0);break;
                    case "extraDamage":p.extraDamages.Add(new ExtraDamage{def=w.Native.Damage,amount=1});break;
                    case "override":Set(p,"damageDefOverride",w.Native.Damage);break;
                    case "requestedFlags":Set(p,"desiredHitFlags",ProjectileHitFlags.None);Check.Equal(ProjectileHitFlags.None,p.HitFlags,"effective flags alone cannot reveal mutation");break;
                    case "targetTag":Set(p,"usedTarget",new LocalTargetInfo(w.Target.Position));break;
                    case "targetIdentity":Set(p,"intendedTarget",new LocalTargetInfo(w.Pawn));break;
                    case "targetMove":Set(w.Target,"positionInt",new IntVec3(10,0,5));break;
                    case "sourceMove":Set(w.Pawn,"positionInt",new IntVec3(5,0,6));break;
                    case "rank":Rank(w,2);break;
                    case "passive":Check.Equal(true,(bool)w.Native.Base.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.Native.Base.Ledger,["InnerFire","Passive2",false])!,"valid rank increase in callback");break;
                    case "authority":w.Archive.GetType().GetMethod("Reject",Instance)!.Invoke(w.Archive,null);break;
                    case "tick":Set(Find.TickManager,"ticksGameInt",161);break;
                    case "roof":w.Roof(true);break;
                    case "candidateDef":p.def=DefDatabase<ThingDef>.GetNamed("TM_ReforgeFireballProjectile");break;
                    case "candidateType":Set(w.Pending!,"candidate",w.Native.Ball);break;
                    case "job":w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);Set(w.Pawn.jobs,"curJob",JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TM_ReforgeFireball"),w.Target));break;
                }
            };
            Check.Equal(true,w.Begin(),"begin");Strip(w.Driver);Advance(w,160);Check.Equal("Faulted",Get(w.Receipt!,"Status")!.ToString(),"exact native/snapshot context rejected");Check.Equal(1360,(int)Get(w.Receipt!,"CooldownUntil")!,"accepted shared cooldown retained");Check.Equal(.5f,w.Mana.CurLevel,"accepted dispatch never refunds");Check.Equal(0,Created.Single().DamageAmount,"candidate revoked");Check.Equal(0,Controllers.Count,"no premature effect");
        }));
        foreach(string phase in new[]{"debit","create","candidate","spawn","spawnReturn","launch","stamp"})yield return new("ReforgePaidFireclaw.Fault."+phase,f=>Run(f,w=>{
            Action<Projectile> fail=p=>throw new InvalidOperationException("primary "+phase);
            if(phase=="debit")BeforeDebit=()=>w.Mana.CurLevel=.25f;else if(phase=="create")BeforeCreate=()=>throw new InvalidOperationException("primary create");else if(phase=="candidate")OnCandidate=fail;else if(phase=="spawn")OnSpawn=fail;else if(phase=="spawnReturn")WrongSpawnReturn=true;else if(phase=="launch")OnLaunch=fail;else OnStamp=fail;
            Check.Equal(true,w.Begin(),"begin");Strip(w.Driver);Advance(w,160);Check.Equal("Faulted",Get(w.Receipt!,"Status")!.ToString(),"accepted fault terminal");Check.Equal(1360,(int)Get(w.Receipt!,"CooldownUntil")!,"fault retains shared cooldown");Check.Equal(phase=="debit"?.25f:.5f,w.Mana.CurLevel,"native debit result retained");if(Get(w.Pending!,"Candidate") is Projectile p)Check.Equal(0,p.DamageAmount,"retained exact candidate inert");Check.Equal(0,Controllers.Count,"failure never emits");
        }));
        yield return new("ReforgePaidFireclaw.RevokeBeforeThrowingCleanup",f=>Run(f,w=>{
            OnStamp=p=>{typeof(ReforgeFireclawNativeTests).GetField("ThrowDestroy",Static)!.SetValue(null,true);throw new InvalidOperationException("primary stamp failure");};
            Check.Equal(true,w.Begin(),"begin");Strip(w.Driver);Advance(w,160);Check.Equal("Faulted",Get(w.Receipt!,"Status")!.ToString(),"accepted failure retained");Check.Equal(0,Created.Single().DamageAmount,"irrevocable carrier revocation");Check.Equal(true,((string)Get(w.Receipt!,"FaultDiagnostic")!).Contains("primary stamp failure"),"primary fault retained");
        }));
    }
}
