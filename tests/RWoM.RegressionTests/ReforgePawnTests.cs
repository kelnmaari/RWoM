using System.Reflection;
using System.Xml;
using TorannMagic.ModOptions;
using Verse;
using RimWorld;
using TorannMagic;
namespace RWoM.RegressionTests;
internal static class ReforgePawnTests
{
    const string NodeName="TM_ReforgeCareer";
    static Type T(string n)=>Check.NotNull(typeof(Settings).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Repo(string m,params object[] args)=>Check.NotNull(T("PawnCareerRepository").GetMethod(m,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static),m).Invoke(null,args);
    static object Get(object o,string n)=>o.GetType().GetProperty(n)!.GetValue(o)!;
    static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n)!.Invoke(o,args)!;
    static Pawn Pawn(int id=101) { var def=(ThingDef)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ThingDef)); def.defName="Human"; def.race=new RaceProperties(); return new Pawn {thingIDNumber=id,def=def}; }
    static object Ledger(){ var l=Activator.CreateInstance(T("ProgressionLedger"),["career-101"] )!; Call(l,"ActivateFamily","InnerFire"); var r=Activator.CreateInstance(T("ContributionReceipt"),["event",1L,"InnerFire","Work",100000L,"project",2500L])!; Call(l,"Credit",r,1L); Call(l,"PurchaseRank","InnerFire","Core1",false); var profile=T("ReforgeProfile").GetMethod("ForFamily")!.Invoke(null,["InnerFire"])!; string trial=((IEnumerable<string>)Get(profile,"TrialIds")).First(); Call(l,"RecordTrial","InnerFire","InnerFire.tree.v1",trial); return l; }
    static object Attach(Pawn p)=>Check.NotNull(Repo("Attach",p,Ledger()),"attached");
    public sealed class Envelope:IExposable {readonly Pawn pawn; public Envelope(Pawn p){pawn=p;} public void ExposeData()=>Repo("Expose",pawn);}
    static string Save(RuntimeFixture f,Pawn p){string path=Path.Combine(f.WorkingDirectory,"save.xml");var e=new Envelope(p);try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",p);Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);}
    static void Load(RuntimeFixture f,Pawn p,string xml){string path=Path.Combine(f.WorkingDirectory,"load.xml");File.WriteAllText(path,xml);Envelope? e=null;try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",p);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}Check.NotNull(e,"envelope");}
    public static IEnumerable<TestCase> Cases(){
      yield return new("ReforgePawn.SaveHook",f=>{var t=T("PawnCareerSavePatch");var a=t.CustomAttributes.Single(a=>a.AttributeType.Name=="HarmonyPatch");Check.Equal(typeof(Pawn),a.ConstructorArguments[0].Value,"Pawn target");Check.Equal("ExposeData",a.ConstructorArguments[1].Value as string,"save target");Check.NotNull(t.GetMethod("Postfix",BindingFlags.NonPublic|BindingFlags.Static),"postfix");});
      yield return new("ReforgePawn.AbsenceBothModes",f=>{var config=T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;var field=config.GetType().GetField("<ActiveMode>k__BackingField",BindingFlags.Instance|BindingFlags.NonPublic)!;var before=field.GetValue(config);try{foreach(string mode in new[]{"Classic","Reforge"}){field.SetValue(config,mode);var p=Pawn();Load(f,p,"<root><data/></root>");Check.Equal<object?>(null,Repo("TryGet",p),"no old pawn enrollment");Check.Equal(false,Save(f,p).Contains(NodeName),"untouched save emits no marker");}}finally{field.SetValue(config,before);}});
      yield return new("ReforgePawn.AttachOnceAndIdentity",f=>{var p=Pawn();var a=Attach(p);Check.Same(a,Repo("TryGet",p),"object state");Check.Equal<object?>(null,Repo("TryGet",Pawn()),"same ID separate game isolated");try{Attach(p);throw new Exception("replacement allowed");}catch(TargetInvocationException e){Check.Equal(true,e.InnerException is InvalidOperationException,"no reset");}try{Attach(Pawn(0));throw new Exception("bad ID allowed");}catch(TargetInvocationException e){Check.Equal(true,e.InnerException is ArgumentException,"stable identity required");}Check.Equal(0,T("PawnCareerRepository").GetMethods().Count(m=>m.Name=="Attach"),"no public enrollment");});
      yield return new("ReforgePawn.SharedLedgerCannotAttachTwice",f=>{var l=Ledger();Repo("Attach",Pawn(),l);try{Repo("Attach",Pawn(102),l);throw new Exception("shared ledger attached twice");}catch(TargetInvocationException e){Check.Equal(true,e.InnerException is InvalidOperationException,"no ledger ownership transfer");}Attach(Pawn());});
      yield return new("ReforgePawn.RoundTripEarnedStateAndStaleClear",f=>{var p=Pawn();Attach(p);string xml=Save(f,p);Load(f,p,xml);var a=Repo("TryGet",p)!;Check.Equal(true,(bool)Get(a,"IsValid"),"valid roundtrip");var l=Get(a,"Ledger");var family=Call(l,"GetFamily","InnerFire");Check.Equal(100000L,(long)Get(family,"LifetimeUnits"),"earned XP");Check.Equal(1L,(long)Get(family,"ServiceMarks"),"service marks");Check.Equal(1,(int)Call(Get(family,"Build"),"Rank","Core1"),"rank");Check.Equal(1,((IEnumerable<string>)Get(Get(family,"Build"),"TrialReceipts")).Count(),"trial");Load(f,p,"<root><data/></root>");Check.Equal<object?>(null,Repo("TryGet",p),"stale cache removed");var other=Pawn(102);Load(f,other,xml);Check.Equal(false,(bool)Get(Repo("TryGet",other)!,"IsValid"),"cross pawn rejected");Load(f,other,Save(f,other));Check.Equal(false,(bool)Get(Repo("TryGet",other)!,"IsValid"),"mismatch permanent");});
      yield return new("ReforgePawn.DormantDeadTraitRemovedBothModes",f=>{
        var p=Pawn();p.health=new Pawn_HealthTracker(p);p.story=new Pawn_StoryTracker(p);p.story.traits=new TraitSet(p);
        p.story.traits.allTraits.Add(new Trait(new TraitDef{defName="FireMage"}));Attach(p);
        p.story.traits.allTraits.Clear();p.Name=new NameSingle("Changed alias");
        typeof(Pawn_HealthTracker).GetField("healthState",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(p.health,PawnHealthState.Dead);
        Check.Equal(true,p.Dead,"dead holder");Check.Equal(false,p.Spawned,"offmap holder");
        var config=T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;
        var modeField=config.GetType().GetField("<ActiveMode>k__BackingField",BindingFlags.Instance|BindingFlags.NonPublic)!;var before=modeField.GetValue(config);
        try{foreach(string mode in new[]{"Classic","Reforge"}){modeField.SetValue(config,mode);Load(f,p,Save(f,p));Check.Equal(true,(bool)Get(Repo("TryGet",p)!,"IsValid"),"retained dead traitless archive "+mode);}}
        finally{modeField.SetValue(config,before);}
      });
      yield return new("ReforgePawn.ClassicDataUnchanged",f=>{
        var p=Pawn();var magic=new MagicData();var might=new MightData();magic.MagicUserXP=135;might.MightUserXP=246;
        var mc=new CompAbilityUserMagic{parent=p};var sc=new CompAbilityUserMight{parent=p};
        typeof(CompAbilityUserMagic).GetField("magicData",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(mc,magic);
        typeof(CompAbilityUserMight).GetField("mightData",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(sc,might);
        typeof(ThingWithComps).GetField("comps",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)!.SetValue(p,new List<ThingComp>{mc,sc});
        Attach(p);Load(f,p,Save(f,p));Check.Same(magic,mc.MagicData,"same Classic magic owner");Check.Same(might,sc.MightData,"same Classic might owner");
        Check.Equal(135,magic.MagicUserXP,"Classic magic XP unchanged");Check.Equal(246,might.MightUserXP,"Classic might XP unchanged");
      });
      foreach(string mutation in new[]{"nullArchive","duplicateArchive","missingSchema","schema","missingOwner","missingLineage","lineageMismatch","missingLedger","nullLedger","duplicateLedger","ledgerCorrupt","badSchemaText","badInvalidText","nullInvalid","duplicateInvalid","duplicateOwner","nullOwner","nullLineage"})
      yield return new("ReforgePawn.Corrupt."+mutation,f=>{var p=Pawn();Attach(p);var x=new XmlDocument();x.LoadXml(Save(f,p));var a=x.SelectSingleNode("/root/data/"+NodeName)!;var l=a.SelectSingleNode("ledger")!;switch(mutation){case "badSchemaText":a.SelectSingleNode("schema")!.InnerText="bad";break;case "badInvalidText":var bad=x.CreateElement("invalid");bad.InnerText="bad";a.AppendChild(bad);break;case "nullInvalid":var ni=x.CreateElement("invalid");ni.SetAttribute("IsNull","True");a.AppendChild(ni);break;case "duplicateInvalid":a.InnerXml+="<invalid>false</invalid><invalid>false</invalid>";break;case "duplicateOwner":a.AppendChild(a.SelectSingleNode("originalPawnId")!.CloneNode(true));break;case "nullOwner":((XmlElement)a.SelectSingleNode("originalPawnId")!).SetAttribute("IsNull","True");break;case "nullLineage":((XmlElement)a.SelectSingleNode("lineageId")!).SetAttribute("IsNull","True");break;case "nullArchive":a.RemoveAll();((XmlElement)a).SetAttribute("IsNull","True");break;case "duplicateArchive":a.ParentNode!.AppendChild(a.CloneNode(true));break;case "missingSchema":a.RemoveChild(a.SelectSingleNode("schema")!);break;case "schema":a.SelectSingleNode("schema")!.InnerText="99";break;case "missingOwner":a.RemoveChild(a.SelectSingleNode("originalPawnId")!);break;case "missingLineage":a.RemoveChild(a.SelectSingleNode("lineageId")!);break;case "lineageMismatch":a.SelectSingleNode("lineageId")!.InnerText="wrong";break;case "missingLedger":a.RemoveChild(l);break;case "nullLedger":l.RemoveAll();((XmlElement)l).SetAttribute("IsNull","True");break;case "duplicateLedger":a.AppendChild(l.CloneNode(true));break;case "ledgerCorrupt":l.SelectSingleNode("daily")!.InnerText="-1";break;}
        Load(f,p,x.OuterXml);Check.Equal(false,(bool)Get(Check.NotNull(Repo("TryGet",p),"invalid remains present"),"IsValid"),mutation);Load(f,p,Save(f,p));var invalid=Repo("TryGet",p)!;Check.Equal(false,(bool)Get(invalid,"IsValid"),"resave preserves invalid");if(mutation!="nullArchive"&&mutation!="nullLedger"&&mutation!="missingLedger")Check.Equal(100000L,(long)Get(Call(Get(invalid,"Ledger"),"GetFamily","InnerFire"),"LifetimeUnits"),"earned XP preserved");try{Attach(p);throw new Exception("invalid reset");}catch(TargetInvocationException e){Check.Equal(true,e.InnerException is InvalidOperationException,"invalid cannot replace");}});
    }
}
