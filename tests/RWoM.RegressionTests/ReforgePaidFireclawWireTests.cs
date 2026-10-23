using System.Reflection;
using System.Xml;
using RimWorld;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;
internal static partial class ReforgePaidFireclawTests
{
    static List<Projectile> Balls=>(List<Projectile>)typeof(ReforgePaidFireballTests).GetField("Created",Static)!.GetValue(null)!;
    public sealed class Envelope : IExposable
    {
        readonly World world;Job? job;JobDriver? driver;List<Projectile> bolts;
        public Envelope(World w){world=w;job=w.Pawn.CurJob;driver=w.Driver;bolts=Created.Concat(Balls).Distinct().ToList();}
        public void ExposeData()
        {
            T("PawnCareerRepository").GetMethod("Expose",Static)!.Invoke(null,[world.Pawn]);world.Mana.ExposeData();
            Scribe_Deep.Look(ref job,"job");Scribe_Deep.Look(ref driver,"driver");Scribe_Collections.Look(ref bolts,"bolts",LookMode.Deep);
            if(Scribe.mode==LoadSaveMode.LoadingVars){Set(world.Pawn.jobs,"curJob",job!);Set(world.Pawn.jobs,"curDriver",driver!);if(driver!=null){driver.pawn=world.Pawn;driver.job=job!;}}
            if(Scribe.mode==LoadSaveMode.PostLoadInit){Created.Clear();Balls.Clear();foreach(var bolt in bolts){if(bolt.GetType()==T("Projectile_Fireclaw"))Created.Add(bolt);else Balls.Add(bolt);if(!bolt.Destroyed)Set(bolt,"mapIndexOrState",(sbyte)0);}}
        }
    }
    static string Save(RuntimeFixture f,World w)
    {
        var path=Path.Combine(f.WorkingDirectory,"paid-fireclaw-save.xml");Envelope? e=new(w);
        try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",w);foreach(var value in new ILoadReferenceable[]{w.Pawn,w.Target,w.Native.Map})Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(value,value.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}
        finally{Scribe.ForceStop();}return File.ReadAllText(path);
    }
    static void Load(RuntimeFixture f,World w,string xml)
    {
        var path=Path.Combine(f.WorkingDirectory,"paid-fireclaw-load.xml");File.WriteAllText(path,xml);Envelope? e=null;
        try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",w);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",Instance)!.GetValue(Scribe.loader.crossRefs)!;foreach(var value in new ILoadReferenceable[]{w.Pawn,w.Target,w.Native.Map})directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[value]);Scribe.loader.FinalizeLoading();if(w.Driver!=null)Strip(w.Driver);}
        finally{Scribe.ForceStop();}
    }
    static string Change(string xml,Action<XmlDocument> change){var doc=new XmlDocument();doc.LoadXml(xml);change(doc);return doc.OuterXml;}
    static XmlElement Prep(XmlDocument d)=>(XmlElement)d.SelectSingleNode("/root/data/TM_ReforgeCareer/fireballPreparation")!;
    static XmlElement Carrier(XmlDocument d)=>(XmlElement)d.SelectSingleNode("/root/data/bolts/li/TM_ReforgeFireclawCarrier")!;
    static IEnumerable<TestCase> WireCases()
    {
        yield return new("ReforgePaidFireclaw.PrimitiveExactLegacyWire",f=>Run(f,w=>{
            Check.Equal(true,w.Native.Stamp(),"existing primitive stamp");var save=typeof(ReforgeFireclawNativeTests).GetMethod("Save",Static)!;var load=typeof(ReforgeFireclawNativeTests).GetMethod("Load",Static)!;
            string xml=(string)save.Invoke(null,[f,w.Native,w.Native.Ball])!;var d=new XmlDocument();d.LoadXml(xml);var c=d.SelectSingleNode("/root/data/TM_ReforgeFireclawCarrier")!;
            Check.Equal(4,c.ChildNodes.Count,"exact legacy carrier four-field wrapper");Check.Equal(15,c["binding"]!.ChildNodes.Count,"exact legacy binding fifteen fields");Check.Equal("1",c["binding"]!["schema"]!.InnerText,"primitive binding remains schema1");
            load.Invoke(null,[f,w.Native,w.Native.Ball,xml]);var resaved=new XmlDocument();resaved.LoadXml((string)save.Invoke(null,[f,w.Native,w.Native.Ball])!);Check.Equal(c.OuterXml,resaved.SelectSingleNode("/root/data/TM_ReforgeFireclawCarrier")!.OuterXml,"legacy wrapper field/value shape unchanged on resave");Check.Equal(56,w.Native.Ball.DamageAmount,"legacy primitive still owned");
        }));
        foreach(string status in new[]{"active","canceled","launched","faulted"})yield return new("ReforgePaidFireclaw.GenuineLegacySchema1."+status,f=>Run(f,w=>{
            string xml=File.ReadAllText(Path.Combine(f.Repository,"tests/RWoM.RegressionTests/Fixtures/PaidFireballLegacy",status+".xml"));Set(Find.TickManager,"ticksGameInt",status=="active"?125:190);Load(f,w,xml);
            Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"genuine pre-W baseline archive loads");var before=new XmlDocument();before.LoadXml(xml);var after=new XmlDocument();after.LoadXml(Save(f,w));
            Check.Equal(Prep(before).OuterXml,Prep(after).OuterXml,"valid legacy preparation field/value shape preserved on real Scribe resave");Check.Equal(0,Prep(after).SelectNodes("castKind")!.Count,"legacy does not acquire schema2 discriminator");
            Check.Equal("Fireball",Get(w.Pending!,"Kind")!.ToString(),"schema1 strictly Fireball");Check.Equal(90,(int)Get(w.Pending!,"Duration")!,"legacy retains90 throughout");
            if(status=="active"){Check.Equal(true,w.Rebind(false),"trusted Fireball rebind");Advance(w,189,126);Check.Equal(1f,w.Mana.CurLevel,"legacy elapsed89 unpaid");w.Tick(190);Check.Equal(.5f,w.Mana.CurLevel,"legacy elapsed90 pays");Check.Equal(56,Balls.Single().DamageAmount,"legacy native release");}
            else Check.Equal(false,w.Rebind(false),"terminal legacy never resumes");
        }));
        foreach(bool rebind in new[]{false,true})foreach(int at in new[]{100,125,159})yield return new($"ReforgePaidFireclaw.LoadPreparation.{rebind}.{at}",f=>Run(f,w=>{
            Check.Equal(true,w.Begin(),"begin");Strip(w.Driver);Advance(w,at,100);int left=w.Driver.ticksLeftThisToil,index=w.Driver.CurToilIndex;
            Load(f,w,Save(f,w));Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"closed schema2 archive valid");Check.Equal(left,w.Driver.ticksLeftThisToil,"saved remaining native wait");Check.Equal(index,w.Driver.CurToilIndex,"saved phase");
            if(rebind){Check.Equal(false,w.Rebind(false),"Fireball entry cannot rebind alternate");Check.Equal(true,w.Rebind(),"trusted alternate runtime rebind");}
            Advance(w,160,at+1);Check.Equal(rebind?.5f:1f,w.Mana.CurLevel,"load never creates evidence");Check.Equal(rebind?1:0,Created.Count,"only trusted rebind releases");
        }));
        foreach(bool claw in new[]{false,true})foreach(string bad in new[]{"missing","duplicate","malformed","null","zero","unknown","legacyContradiction","wrongJob","wrongDuration"})yield return new($"ReforgePaidFireclaw.ClosedKind.{claw}.{bad}",f=>Run(f,w=>{
            Check.Equal(true,claw?w.Begin():w.Shared.Begin(),"begin");Strip(w.Driver);
            string xml=Change(Save(f,w),d=>{var p=Prep(d);var kind=p["castKind"]!;switch(bad){case "missing":p.RemoveChild(kind);break;case "duplicate":p.AppendChild(kind.CloneNode(true));break;case "null":kind.RemoveAll();kind.SetAttribute("IsNull","True");break;case "malformed":kind.InnerText="x";break;case "zero":kind.InnerText="0";break;case "unknown":kind.InnerText="3";break;case "legacyContradiction":p["schema"]!.InnerText="1";kind.InnerText="2";break;case "wrongJob":d.SelectSingleNode("/root/data/job/def")!.InnerText=claw?"TM_ReforgeFireball":"TM_ReforgeFireclaw";break;case "wrongDuration":d.SelectSingleNode("/root/data/driver/ticksLeftThisToil")!.InnerText=claw?"90":"60";break;}});
            Load(f,w,xml);bool rebound=w.Rebind(claw);Check.Equal(false,rebound,"malformed or mismatched preparation cannot bind");
            if(bad!="wrongJob"&&bad!="wrongDuration")Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"closed wire invalid");
            Load(f,w,Save(f,w));Check.Equal(false,w.Rebind(claw),"invalid stays disabled after resave");Check.Equal(1f,w.Mana.CurLevel,"no payment");
        }));
        foreach(bool claw in new[]{false,true})yield return new("ReforgePaidFireclaw.ExactArchiveDeadline."+claw,f=>Run(f,w=>{Release(w,claw);string xml=Change(Save(f,w),d=>{var c=d.SelectSingleNode("/root/data/TM_ReforgeCareer/fireballCast")!;c["lastTick"]!.InnerText=claw?"190":"160";c["cooldownUntil"]!.InnerText=claw?"1390":"1360";});Load(f,w,xml);Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"peer's otherwise valid cooldown cannot correlate this kind");}));
        foreach(string bad in new[]{"markersMissing","finalMissing","paidMissing","duplicatePaid","duplicateFinal","paidFalse","finalFalse","nullPaid","malformedFinal","bindingLegacy","bindingUnknown","sequenceMissing","sequenceZero","sequenceOverflow","generationNegative","generationDuplicate","schema1Extra"})yield return new("ReforgePaidFireclaw.PaidWire."+bad,f=>Run(f,w=>{
            Release(w);string xml=Change(Save(f,w),d=>{var c=Carrier(d);var b=c["binding"]!;switch(bad){case "markersMissing":c.RemoveChild(c["paid"]!);c.RemoveChild(c["paidLaunched"]!);break;case "finalMissing":c.RemoveChild(c["paidLaunched"]!);break;case "paidMissing":c.RemoveChild(c["paid"]!);break;case "duplicatePaid":c.AppendChild(c["paid"]!.CloneNode(true));break;case "duplicateFinal":c.AppendChild(c["paidLaunched"]!.CloneNode(true));break;case "paidFalse":c["paid"]!.InnerText="0";break;case "finalFalse":c["paidLaunched"]!.InnerText="0";break;case "nullPaid":c["paid"]!.RemoveAll();c["paid"]!.SetAttribute("IsNull","True");break;case "malformedFinal":c["paidLaunched"]!.InnerText="True";break;case "bindingLegacy":b["schema"]!.InnerText="1";b.RemoveChild(b["paidSequence"]!);b.RemoveChild(b["preparationGeneration"]!);break;case "bindingUnknown":b["schema"]!.InnerText="3";break;case "sequenceMissing":b.RemoveChild(b["paidSequence"]!);break;case "sequenceZero":b["paidSequence"]!.InnerText="0";break;case "sequenceOverflow":b["paidSequence"]!.InnerText="9223372036854775808";break;case "generationNegative":b["preparationGeneration"]!.InnerText="-1";break;case "generationDuplicate":b.AppendChild(b["preparationGeneration"]!.CloneNode(true));break;case "schema1Extra":b["schema"]!.InnerText="1";c.RemoveChild(c["paid"]!);c.RemoveChild(c["paidLaunched"]!);break;}});
            Load(f,w,xml);Check.Equal(0,Created.Single().DamageAmount,"corrupt paid carrier inert");Check.Equal(false,Primitive(w,Created.Single()),"cannot borrow primitive authority");Load(f,w,Save(f,w));Check.Equal(0,Created.Single().DamageAmount,"sticky invalid resave");
        }));
        yield return new("ReforgePaidFireclaw.FinalizedWire",f=>Run(f,w=>{Release(w);var xml=Save(f,w);var d=new XmlDocument();d.LoadXml(xml);var c=Carrier(d);Check.Equal(6,c.ChildNodes.Count,"paid wrapper exact six fields");Check.Equal("2",c["binding"]!["schema"]!.InnerText,"paid binding version");Check.Equal("1",c["paid"]!.InnerText,"paid latch retained");Check.Equal("1",c["paidLaunched"]!.InnerText,"finalized marker");Load(f,w,xml);Check.Equal(56,Created.Single().DamageAmount,"finalized flight restores without preparation rebind");Check.Equal("Completed",Get(w.Receipt!,"Status")!.ToString(),"receipt terminal unchanged");}));
    }
    static bool Primitive(World w,Projectile p)=>(bool)T("FireclawLaunchAuthority").GetMethod("TryStamp",Static)!.Invoke(null,[p,w.Pawn,w.Native.Base.Registry,"Reforge",w.Native.Base.Selectors])!;
}
