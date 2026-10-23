using System.Reflection;
using System.Xml;
using TorannMagic.ModOptions;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgeAuthorityTests
{
    static Type T(string n)=>Check.NotNull(typeof(Settings).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Get(object o,string n)=>o.GetType().GetProperty(n)!.GetValue(o);
    static object? PawnHelper(string n,params object[] args)=>typeof(ReforgePawnTests).GetMethod(n,BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,args);
    static Pawn Pawn()=> (Pawn)PawnHelper("Pawn",101)!;
    static object Attach(Pawn p)=>PawnHelper("Attach",p)!;
    static string Save(RuntimeFixture f,Pawn p)=>(string)PawnHelper("Save",f,p)!;
    static void Load(RuntimeFixture f,Pawn p,string xml)=>PawnHelper("Load",f,p,xml);
    static object Archive(Pawn p)=>T("PawnCareerRepository").GetMethod("TryGet")!.Invoke(null,[p])!;
    static Array Items(string type,params object[] values){var a=Array.CreateInstance(T(type),values.Length);for(int i=0;i<values.Length;i++)a.SetValue(values[i],i);return a;}
    static object Selector(string trait="Fire")=>Activator.CreateInstance(T("CareerSelector"),["Owner.Mod",trait,0])!;
    static object Entry(string id="fire",string family="InnerFire",string? provider="fire.reforge",string? version="v1",string ready="Ready",string[]? issues=null)=>Activator.CreateInstance(T("CareerRegistration"),[id,family,Items("CareerSelector",Selector(),Selector("Title")),"fire.classic",provider,version,Enum.Parse(T("CareerReadiness"),ready),issues??[]])!;
    static object Registry(params object[] entries)=>Activator.CreateInstance(T("CareerRegistry"),[Items("CareerRegistration",entries)])!;
    static object Resolution(object r,string mode="Reforge")=>r.GetType().GetMethod("Resolve")!.Invoke(r,[mode,Items("CareerSelector",Selector())])!;
    static void Bind(object a,object resolution)=>Check.NotNull(a.GetType().GetMethod("AttachBinding",BindingFlags.NonPublic|BindingFlags.Instance),"internal one-time binding").Invoke(a,[resolution]);
    static object Decide(object? a,object? r,string mode="Reforge",params object[] selectors)=>Check.NotNull(T("CareerAuthority").GetMethod("Resolve"),"authority resolve").Invoke(null,[a,r,mode,Items("CareerSelector",selectors.Length==0?[Selector()]:selectors)])!;
    static void Assert(object d,string owner,string reason){Check.Equal(owner,Get(d,"Owner")!.ToString(),"owner");Check.Equal(reason,Get(d,"Reason")!.ToString(),"reason");if(owner!="Reforge")Check.Equal(owner=="Classic"?"Classic.Compatibility":null,(string?)Get(d,"ProviderId"),"provider");}
    static void Reject(Action action){try{action();}catch(TargetInvocationException e)when(e.InnerException is ArgumentException or InvalidOperationException){return;}throw new Exception("invalid binding accepted");}
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeAuthority.LegacyPart1FHasNeitherBindingNode",f=>{
            var p=Pawn();Attach(p);var r=Registry(Entry());var x=new XmlDocument();x.LoadXml(Save(f,p));
            var archive=x.SelectSingleNode("/root/data/TM_ReforgeCareer")!;
            foreach(string name in new[]{"binding","bindingCommitted"})
                foreach(XmlNode node in archive.SelectNodes(name)!) archive.RemoveChild(node);
            Load(f,p,x.OuterXml);Check.Equal(true,(bool)Get(Archive(p),"IsValid")!,"legacy archive remains valid");
            Assert(Decide(Archive(p),r),"Classic","Unbound");
            Load(f,p,Save(f,p));Assert(Decide(Archive(p),r),"Classic","Unbound");
        });
        foreach(string mutation in new[]{"missing","false"})
        yield return new("ReforgeAuthority.RetainedBindingMarker."+mutation,f=>{
            var p=Pawn();var r=Registry(Entry());Bind(Attach(p),Resolution(r));
            var x=new XmlDocument();x.LoadXml(Save(f,p));var archive=x.SelectSingleNode("/root/data/TM_ReforgeCareer")!;
            var marker=archive.SelectSingleNode("bindingCommitted")!;
            if(mutation=="missing")archive.RemoveChild(marker);else marker.InnerText="false";
            Check.NotNull(archive.SelectSingleNode("binding/providerId"),"binding payload retained");
            Load(f,p,x.OuterXml);Assert(Decide(Archive(p),r),"Suspended","InvalidArchive");
            Load(f,p,Save(f,p));Assert(Decide(Archive(p),r),"Suspended","InvalidArchive");
            Reject(()=>Bind(Archive(p),Resolution(r)));
        });
        yield return new("ReforgeAuthority.WholeQueryAndExpiredResave",f=>{
            var p=Pawn();var r=Registry(Entry());var a=Attach(p);Bind(a,Resolution(r));
            var other=Activator.CreateInstance(T("CareerRegistration"),["priest","Priest",Items("CareerSelector",Selector("Priest")),"priest.classic","priest.reforge","v1",Enum.Parse(T("CareerReadiness"),"Ready"),Array.Empty<string>()])!;
            Assert(Decide(a,Registry(Entry(),other),"Reforge",Selector(),Selector("Priest")),"Suspended","ConflictingFamilies");
            foreach(object? query in new object?[]{null,Items("CareerSelector"),Items("CareerSelector",new object[]{null!})})
                Assert(T("CareerAuthority").GetMethod("Resolve")!.Invoke(null,[a,r,"Reforge",query])!,"Suspended","InvalidQuery");
            var expired=Registry(Entry(version:"V1"));
            Assert(Decide(a,expired),"Suspended","ProviderVersionMismatch");
            Load(f,p,Save(f,p));Assert(Decide(Archive(p),expired),"Suspended","ProviderVersionMismatch");
            Assert(Decide(Archive(p),r),"Reforge","Ready");
            Check.Equal("v1",(string)Get(Get(Archive(p),"Binding")!,"ProviderVersion")!,"expired binding never upgraded");
        });
        yield return new("ReforgeAuthority.InvalidArchiveAndWrongFamilyCannotBind",f=>{
            var p=Pawn();var a=Attach(p);var r=Registry(Entry());
            Reject(()=>Bind(a,null!));Reject(()=>Bind(a,Resolution(Registry(Entry(family:"Priest")))));
            Check.Equal<object?>(null,Get(a,"Binding"),"rejection leaves unbound");
            var x=new XmlDocument();x.LoadXml(Save(f,p));x.SelectSingleNode("/root/data/TM_ReforgeCareer/lineageId")!.InnerText="wrong";
            Load(f,p,x.OuterXml);Assert(Decide(Archive(p),r),"Suspended","InvalidArchive");Reject(()=>Bind(Archive(p),Resolution(r)));
        });
        yield return new("ReforgeAuthority.DiscoveryNeverEnrolls",f=>{var r=Registry(Entry());Assert(Decide(null,r),"Classic","Unenrolled");var p=Pawn();var a=Attach(p);Assert(Decide(a,r),"Classic","Unbound");Check.Equal<object?>(null,Get(a,"Binding"),"no automatic binding");Load(f,p,Save(f,p));Assert(Decide(Archive(p),r),"Classic","Unbound");});
        yield return new("ReforgeAuthority.ExactAliasAndOnceOnly",f=>{var p=Pawn();var a=Attach(p);var r=Registry(Entry());Bind(a,Resolution(r));var b=Get(a,"Binding")!;Check.Equal("career-101",(string)Get(b,"LineageId")!,"lineage");Check.Equal("v1",(string)Get(b,"ProviderVersion")!,"version");var before=Save(f,p);Assert(Decide(a,r,"Reforge",Selector("Title")),"Reforge","Ready");Assert(Decide(a,r,"Classic"),"Suspended","ClassicMode");Check.Equal(before,Save(f,p),"decisions preserve XP ranks receipts and binding");Reject(()=>Bind(a,Resolution(r)));Load(f,p,before);Assert(Decide(Archive(p),r),"Reforge","Ready");Reject(()=>Bind(Archive(p),Resolution(r)));Check.Equal(0,a.GetType().GetMethods().Count(m=>m.Name=="AttachBinding"),"no public enrollment");});
        yield return new("ReforgeAuthority.FactoryRejectsFallback",f=>{var a=Attach(Pawn());Reject(()=>Bind(a,Resolution(Registry(Entry()),"Classic")));Check.Equal<object?>(null,Get(a,"Binding"),"failed bind unchanged");Bind(a,Resolution(Registry(Entry())));});
        foreach(string scenario in new[]{"missing","unknown","version","provider","registration","family","pending","unvalidated","exception","invalidmode","nullregistry"})
        yield return new("ReforgeAuthority.Refusal."+scenario,f=>{var p=Pawn();var a=Attach(p);var original=Registry(Entry());Bind(a,Resolution(original));object? r=original;string reason="",mode="Reforge";object selector=Selector();switch(scenario){case "missing":r=Registry(Entry(provider:null,version:null,ready:"Pending"));reason="MissingProvider";break;case "unknown":r=Registry();reason="UnknownSelector";break;case "version":r=Registry(Entry(version:"v2"));reason="ProviderVersionMismatch";break;case "provider":r=Registry(Entry(provider:"other"));reason="ProviderMismatch";break;case "registration":r=Registry(Entry(id:"other"));reason="RegistrationMismatch";break;case "family":r=Registry(Entry(family:"Priest"));reason="FamilyMismatch";break;case "pending":r=Registry(Entry(ready:"Pending"));reason="Pending";break;case "unvalidated":r=Registry(Entry(ready:"Unvalidated"));reason="Unvalidated";break;case "exception":r=Registry(Entry(issues:["dependency"]));reason="RegistrationException";break;case "invalidmode":mode="invalid";reason="InvalidMode";break;case "nullregistry":r=null;reason="MissingRegistry";break;}var before=Save(f,p);Assert(Decide(a,r,mode,selector),"Suspended",reason);Check.Equal(before,Save(f,p),"refusal preserves archive");});
        foreach(string field in new[]{"schema","lineageId","registrationId","familyId","providerId","providerVersion"})
        foreach(string mutation in new[]{"missing","null","duplicate","bad"})
        yield return new("ReforgeAuthority.Corrupt."+field+"."+mutation,f=>{var p=Pawn();var a=Attach(p);var r=Registry(Entry());Bind(a,Resolution(r));var x=new XmlDocument();x.LoadXml(Save(f,p));var binding=x.SelectSingleNode("/root/data/TM_ReforgeCareer/binding")!;var node=binding.SelectSingleNode(field)!;switch(mutation){case "missing":binding.RemoveChild(node);break;case "null":((XmlElement)node).SetAttribute("IsNull","True");break;case "duplicate":binding.AppendChild(node.CloneNode(true));break;case "bad":node.InnerText=field=="schema"?"99":" ";break;}Load(f,p,x.OuterXml);Assert(Decide(Archive(p),r),"Suspended","InvalidArchive");Load(f,p,Save(f,p));Assert(Decide(Archive(p),r),"Suspended","InvalidArchive");Reject(()=>Bind(Archive(p),Resolution(r)));});
        foreach(string mutation in new[]{"null","missing","duplicate","lineage","family","invalidFlag","badMarker","nullMarker","duplicateMarker","nestedSchema"})
        yield return new("ReforgeAuthority.Envelope."+mutation,f=>{var p=Pawn();var r=Registry(Entry());Bind(Attach(p),Resolution(r));var x=new XmlDocument();x.LoadXml(Save(f,p));var b=x.SelectSingleNode("/root/data/TM_ReforgeCareer/binding")!;if(mutation=="missing")b.ParentNode!.RemoveChild(b);else if(mutation=="badMarker")b.ParentNode!.SelectSingleNode("bindingCommitted")!.InnerText="bad";else if(mutation=="nullMarker")((XmlElement)b.ParentNode!.SelectSingleNode("bindingCommitted")!).SetAttribute("IsNull","True");else if(mutation=="duplicateMarker")b.ParentNode!.AppendChild(b.ParentNode.SelectSingleNode("bindingCommitted")!.CloneNode(true));else if(mutation=="nestedSchema")b.ParentNode!.SelectSingleNode("schema")!.InnerXml="<value>1</value>";else if(mutation=="null"){b.RemoveAll();((XmlElement)b).SetAttribute("IsNull","True");}else if(mutation=="duplicate")b.ParentNode!.AppendChild(b.CloneNode(true));else if(mutation=="invalidFlag")b.InnerXml+="<invalid>bad</invalid>";else b.SelectSingleNode(mutation=="lineage"?"lineageId":"familyId")!.InnerText="other";Load(f,p,x.OuterXml);Assert(Decide(Archive(p),r),"Suspended","InvalidArchive");Load(f,p,Save(f,p));Assert(Decide(Archive(p),r),"Suspended","InvalidArchive");});
    }
}


