using System.Reflection;
using System.Xml;
using RimWorld;
using Verse;
namespace RWoM.RegressionTests;
internal static partial class ReforgePaidFireclawTests
{
    static void NativeFlight(World w,Projectile p,int start=161)
    {
        int tick=start;
        while(!p.Destroyed&&tick<start+100){Set(Find.TickManager,"ticksGameInt",tick++);typeof(Projectile).GetMethod("TickInterval",Instance)!.Invoke(p,[1]);}
        Check.Equal(true,p.Destroyed,"actual native flight reaches terminal path");
    }
    static IEnumerable<TestCase> FlightCases()
    {
        yield return new("ReforgePaidFireclaw.NativeFlight.InterceptorCallback",f=>Run(f,w=>{
            var def=new ThingDef{defName="PaidClawShield",thingClass=typeof(ThingWithComps),category=ThingCategory.Ethereal,comps=new List<CompProperties>{new(){compClass=typeof(CompProjectileInterceptor)}}};
            var shield=new ThingWithComps{def=def};var comp=new CompProjectileInterceptor{parent=shield,props=def.comps[0]};Set(shield,"comps",new List<ThingComp>{comp});w.Native.Map.listerThings.Add(shield);
            Check.Equal(1,w.Native.Map.listerThings.ThingsInGroup(ThingRequestGroup.ProjectileInterceptor).Count,"real native registration creates map-owned group");
            int callbacks=0;OnIntercept=p=>{callbacks++;Check.Equal(56,p.DamageAmount,"finalized overhead flight reaches native shield callback with owned damage");return true;};
            var p=Release(w);NativeFlight(w,p);Check.Equal(1,callbacks,"actual native interceptor enumeration invokes controlled shield collaborator");Check.Equal(0,Controllers.Count,"native blockedByShield path suppresses sweep");Check.Equal(.5f,w.Mana.CurLevel,"intercepted cast remains paid");
        }));
        foreach(string roof in new[]{"open","thin","addedThick"})yield return new("ReforgePaidFireclaw.NativeFlight."+roof,f=>Run(f,w=>{
            if(roof=="thin")w.Roof(false);var p=Release(w);if(roof=="addedThick")w.Roof(true);NativeFlight(w,p);
            Check.Equal(roof=="addedThick"?0:1,Controllers.Count,"native thick roof destroys before owned Impact");
            Check.Equal(roof=="thin"?1:0,(int)typeof(ReforgeFireclawNativeTests).GetField("RoofDrops",Static)!.GetValue(null)!,"native thin roof drop collaborator");
            Check.Equal(.5f,w.Mana.CurLevel,"native terminal result never refunds");Check.Equal("Completed",Get(w.Receipt!,"Status")!.ToString(),"finalized dispatch remains completed");
        }));
        yield return new("ReforgePaidFireclaw.NativeFlight.CapturedOriginAndDestination",f=>Run(f,w=>{
            var source=w.Pawn.Position;var chosen=w.Target.Position;var p=Release(w);
            w.Native.Map.thingGrid.Deregister(w.Target);Set(w.Target,"positionInt",new IntVec3(10,0,10));w.Native.Map.thingGrid.Register(w.Target);
            w.Native.Map.thingGrid.Deregister(w.Pawn);Set(w.Pawn,"positionInt",new IntVec3(4,0,4));w.Native.Map.thingGrid.Register(w.Pawn);Set(w.Pawn.stances.stunner,"stunTicksLeft",10);
            NativeFlight(w,p);Check.Equal(1,Controllers.Count,"movement/stun after finalized release is no channel requirement");Check.Equal(chosen,p.Position,"native carrier is not homing");
            var binding=Controllers.Single().GetType().GetField("binding",Instance)!.GetValue(Controllers.Single());
            Check.Equal(source,(IntVec3)binding!.GetType().GetField("Source",Instance)!.GetValue(binding)!,"accepted actual launch origin retained");
        }));
        yield return new("ReforgePaidFireclaw.NativeFlight.Location",f=>Run(f,w=>{
            Check.Equal(true,w.BeginClaw(target:new LocalTargetInfo(new IntVec3(6,0,5))),"tagged location");Strip(w.Driver);Advance(w,160);var p=Created.Single();NativeFlight(w,p);Check.Equal(new IntVec3(6,0,5),p.Position,"native location landing");Check.Equal(1,Controllers.Count,"one location controller");
        }));
        yield return new("ReforgePaidFireclaw.ShieldBlockedNoRefund",f=>Run(f,w=>{var p=Release(w);Impact(p,true);Check.Equal(0,Controllers.Count,"native Impact shield parameter suppresses sweep");Impact(p);Check.Equal(0,Controllers.Count,"spent shielded carrier cannot replay");Check.Equal(.5f,w.Mana.CurLevel,"shield outcome no refund");}));
        foreach(bool clawFirst in new[]{false,true})yield return new("ReforgePaidFireclaw.SharedCooldownAndOlderFlight."+clawFirst,f=>Run(f,w=>{
            var first=Release(w,clawFirst);int deadline=clawFirst?1360:1390;w.Mana.CurLevel=1;
            Set(Find.TickManager,"ticksGameInt",deadline-1);Check.Equal(false,clawFirst?w.Shared.Begin(2,2):w.BeginClaw(2,2),"shared CD-1 refuses other alternative");
            var second=Release(w,!clawFirst,2,2,deadline);Check.Equal(.5f,w.Mana.CurLevel,"same .50 nominal price for peer");Check.Equal(2L,(long)Get(w.Receipt!,"Sequence")!,"one shared paid sequence");
            Check.Equal(56,first.DamageAmount,"finalized older carrier independent of new receipt");Check.Equal(56,second.DamageAmount,"new snapshot");
            Load(f,w,Save(f,w));Check.Equal(56,Created.Single().DamageAmount,"paid Fireclaw flight Scribe after newer shared receipt");Check.Equal(56,Balls.Single().DamageAmount,"paid Fireball flight Scribe after peer receipt");
        }));
        foreach(bool clawFirst in new[]{false,true})yield return new("ReforgePaidFireclaw.DispatchReentryOrder."+clawFirst,f=>Run(f,w=>{
            Action<Projectile> callback=p=>{Check.Equal(false,clawFirst?w.Shared.Begin(2,2):w.BeginClaw(2,2),"opposite alternative blocked during dispatch");Check.Equal(.5f,w.Mana.CurLevel,"only current dispatch debit");};
            if(clawFirst)OnLaunch=callback;else typeof(ReforgePaidFireballTests).GetField("OnLaunch",Static)!.SetValue(null,callback);
            Release(w,clawFirst);Check.Equal(1L,(long)Get(w.Receipt!,"Sequence")!,"one paid sequence");
        }));
        yield return new("ReforgePaidFireclaw.PaidControllerSurvivesNewReceipt",f=>Run(f,w=>{
            var p=Release(w);NativeFlight(w,p);var controller=Controllers.Single();w.Native.Round(controller,163);var children=(List<Explosion>)typeof(ReforgeFireclawNativeTests).GetField("Created",Static)!.GetValue(null)!;var child=children.Single();
            var save=typeof(ReforgeFireclawNativeTests).GetMethod("SaveBundle",Static)!;var load=typeof(ReforgeFireclawNativeTests).GetMethod("LoadBundle",Static)!;
            string xml=(string)save.Invoke(null,[f,w.Native,new Thing[]{controller,child}])!;var doc=new XmlDocument();doc.LoadXml(xml);
            Check.Equal("1",doc.SelectSingleNode("/root/data/thing0/TM_ReforgeFireclawController/schema")!.InnerText,"controller keeps schema1");Check.Equal("2",doc.SelectSingleNode("/root/data/thing0/TM_ReforgeFireclawController/binding/schema")!.InnerText,"only nested binding carries paid schema2");
            load.Invoke(null,[f,w.Native,new Thing[]{controller,child},xml]);w.Mana.CurLevel=1;Release(w,false,2,2,1360);
            w.Native.Tick(child,1451);var hits=(List<(Thing Target,DamageInfo Info)>)typeof(ReforgeFireclawNativeTests).GetField("Hits",Static)!.GetValue(null)!;Check.Equal(1,hits.Count,"old paid native child retains authority after newer receipt");
        }));
        yield return new("ReforgePaidFireclaw.CandidateWrongLoadedType",f=>Run(f,w=>{Release(w);string xml=Change(Save(f,w),d=>((XmlElement)d.SelectSingleNode("/root/data/bolts/li")!).SetAttribute("Class","TorannMagic.Reforge.Projectile_Fireball"));Load(f,w,xml);Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"generalized saved candidate refuses wrong exact concrete class");}));
    }
}
