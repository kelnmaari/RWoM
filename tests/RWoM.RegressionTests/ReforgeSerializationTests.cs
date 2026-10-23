using System.Xml;
using TorannMagic.ModOptions;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgeSerializationTests
{
    static Type T(string name) => typeof(Settings).Assembly.GetType("TorannMagic.Reforge." + name)!;
    static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name)!.Invoke(target,args)!;
    static object Get(object target,string name) => target.GetType().GetProperty(name)!.GetValue(target)!;
    static object New(bool active=true) { var ledger=Activator.CreateInstance(T("ProgressionLedger"),["serialization-lineage"])!; if(active) Call(ledger,"ActivateFamily","InnerFire"); return ledger; }
    static long Credit(object ledger,string source="Book",string id="book") {var receipt=Activator.CreateInstance(T("ContributionReceipt"),[id,1L,"InnerFire",source,240000L,"project",2500L])!; return (long)Call(ledger,"Credit",receipt,1L);}
    static long CreditAt(object ledger,string id,string source,long units,long tick) {var receipt=Activator.CreateInstance(T("ContributionReceipt"),[id,tick,"InnerFire",source,units,"project",2500L])!;return (long)Call(ledger,"Credit",receipt,tick);}
    static object Round(object value,RuntimeFixture f,Action<XmlDocument>? edit=null)
    {
        string path=Path.Combine(f.WorkingDirectory,"serialization.xml");
        Scribe.saver.InitSaving(path,"ledger"); ((IExposable)value).ExposeData(); Scribe.saver.FinalizeSaving();
        if(edit!=null) {var xml=new XmlDocument();xml.Load(path);edit(xml);xml.Save(path);}
        var loaded=Activator.CreateInstance(T("ProgressionLedger"))!;
        Scribe.loader.InitLoading(path);((IExposable)loaded).ExposeData();Scribe.loader.FinalizeLoading();return loaded;
    }
    static void Mutate(XmlDocument xml,string path,string kind)
    {
        var node=(XmlElement)xml.SelectSingleNode("/ledger/"+path)!;
        if(kind=="duplicate") node.ParentNode!.AppendChild(node.CloneNode(true));
        else if(kind=="invalid-second") {var ignored=(XmlElement)node.CloneNode(true);ignored.SetAttribute("IsNull","True");node.ParentNode!.AppendChild(ignored);}
        else if(kind=="empty-first") node.ParentNode!.InsertBefore(xml.CreateElement(node.Name),node);
        else if(kind=="missing") node.ParentNode!.RemoveChild(node);
        else {node.RemoveAll(); if(kind=="null") node.SetAttribute("IsNull","True"); else if(kind=="null-false") node.SetAttribute("IsNull","False"); else if(kind=="child") node.InnerXml="<value>0</value>"; else node.InnerText=kind;}
    }
    static void Closed(object ledger,RuntimeFixture f,string reason)
    {
        for(int round=0;round<2;round++) {
            Check.Equal(false,(bool)Get(ledger,"IsValid"),reason+" invalid round "+round);
            Check.Equal(0L,Credit(ledger,id:"retry"),reason+" no credit");
            Check.Equal(false,(bool)Call(ledger,"RecordTrial","InnerFire","InnerFire.tree.v1","InnerFire.protect-allies"),reason+" no trial");
            Check.Equal(false,(bool)Call(ledger,"PurchaseRank","InnerFire","Core1",true),reason+" no purchase");
            if(round==0) ledger=Round(ledger,f);
        }
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeSerialization.Collection.ReceiptsCannotReplay",f=>{
            var ledger=New();Check.Equal(100000L,CreditAt(ledger,"same-work","Work",100000,1),"Initial useful work");
            ledger=Round(ledger,f,x=>Mutate(x,"receipts","empty-first"));
            Check.Equal(0L,CreditAt(ledger,"same-work","Work",100000,1),"Duplicate collection cannot erase receipt identity and replay useful work");Closed(ledger,f,"duplicate receipt container");
        });
        yield return new("ReforgeSerialization.Collection.EncountersCannotReopenLifetimeCap",f=>{
            var ledger=New();Check.Equal(300000L,CreditAt(ledger,"encounter-day-zero","Encounter",300000,1),"Initial encounter cap");
            ledger=Round(ledger,f,x=>Mutate(x,"encounters","empty-first"));
            Check.Equal(0L,CreditAt(ledger,"encounter-day-one","Encounter",300000,60001),"Duplicate collection cannot reopen lifetime encounter cap on a later day");Closed(ledger,f,"duplicate encounter container");
        });
        foreach(string path in new[]{"families","receipts","encounters","families/li/projects","families/li/encounters","families/li/build/ranks","families/li/build/trials"})
        foreach(string kind in new[]{"duplicate","empty-first","invalid-second","missing","null","null-false","child","garbage"}) {
            string p=path,k=kind;
            yield return new("ReforgeSerialization.Collection."+p.Replace('/','.')+"."+k,f=>{var ledger=New();Credit(ledger,"Encounter");Call(ledger,"PurchaseRank","InnerFire","Core1",true);Call(ledger,"RecordTrial","InnerFire","InnerFire.tree.v1","InnerFire.protect-allies");Closed(Round(ledger,f,x=>Mutate(x,p,k)),f,p+" "+k);});
        }
        yield return new("ReforgeSerialization.Collection.ValidEmptyAndOldMissingBuild",f=>{
            foreach(bool active in new[]{false,true}) {var ledger=Round(New(active),f);Check.Equal(true,(bool)Get(ledger,"IsValid"),"Empty collections remain valid");if(active)Check.Equal(240000L,Credit(ledger),"Empty active collections remain writable");}
            var old=Round(New(),f,x=>Mutate(x,"families/li/build","missing"));Check.Equal(true,(bool)Get(old,"IsValid"),"Old 1B ledger without build remains supported");Check.Equal(240000L,Credit(old),"Old ledger remains writable");
        });
        yield return new("ReforgeSerialization.BookNullCannotRestoreSubcap",f=> {var ledger=New();Credit(ledger);ledger=Round(ledger,f,x=>Mutate(x,"books","null")); Check.Equal(0L,Credit(ledger,id:"second-book"),"IsNull books must not restore the spent book subcap");Closed(ledger,f,"book null");});
        foreach(string path in new[]{"schema","curve","day","lastTick","daily","books","training","fallback","families/li/lifetime","families/li/marks","families/li/qualifiedDays","families/li/day","families/li/contribution","families/li/participation","families/li/dayMarks","families/li/build/schema","families/li/projects/li/units","families/li/encounters/li/units","families/li/build/ranks/li/units","encounters/li/units"})
        foreach(string kind in new[]{"null","duplicate","missing","garbage","9223372036854775808","child"}) {
            string p=path,k=kind;
            yield return new("ReforgeSerialization.Scalar."+p.Replace('/','.')+"."+k,f=>{var ledger=New();Credit(ledger,"Encounter");Call(ledger,"PurchaseRank","InnerFire","Core1",true);Closed(Round(ledger,f,x=>Mutate(x,p,k)),f,p+" "+k);});
        }
        foreach(string path in new[]{"invalid","families/li/invalid","families/li/invalidBuild","families/li/build/invalid","families/li/projects/li/invalid"})
        foreach(string kind in new[]{"null","garbage","duplicate","True"}) {
            string p=path,k=kind;
            yield return new("ReforgeSerialization.Flag."+p.Replace('/','.')+"."+k,f=>{var ledger=New();Credit(ledger,"Encounter");Closed(Round(ledger,f,x=>{var split=p.LastIndexOf('/');var parent=x.SelectSingleNode("/ledger"+(split<0?"":"/"+p.Substring(0,split)))!;var n=x.CreateElement(p.Substring(split+1));n.InnerText="False";parent.AppendChild(n);Mutate(x,p,k);}),f,p+" "+k);});
        }
        yield return new("ReforgeSerialization.CleanLegacyWithoutFlags",f=>{
            foreach(bool active in new[]{false,true}) {var ledger=Round(New(active),f,x=>{foreach(XmlNode n in x.SelectNodes("//invalid | //invalidBuild")!.Cast<XmlNode>().ToArray())n.ParentNode!.RemoveChild(n);});Check.Equal(true,(bool)Get(ledger,"IsValid"),"Legacy absent flags and day -1"); if(active) Check.Equal(240000L,Credit(ledger),"Legacy credit");}
            var zero=Round(New(),f,x=>{var n=x.SelectSingleNode("/ledger/encounters")!;n.InnerXml="<li><id>zero</id><units>0</units></li>";});Check.Equal(true,(bool)Get(zero,"IsValid"),"Zero counter valid");
        });
    }
}
