using System.Collections;
using System.Reflection;
using TorannMagic.ModOptions;
namespace RWoM.RegressionTests;
internal static class ReforgeRegistryTests
{
    static Type T(string name) => Check.NotNull(typeof(Settings).Assembly.GetType("TorannMagic.Reforge." + name), name);
    static object Get(object o, string p) => o.GetType().GetProperty(p)!.GetValue(o)!;
    static Array ArrayOf(string type, params object[] values) { var a=Array.CreateInstance(T(type),values.Length); for(int i=0;i<values.Length;i++) a.SetValue(values[i],i); return a; }
    static object Selector(string package="Owner.Mod", string trait="Fire", int degree=0) => Activator.CreateInstance(T("CareerSelector"),[package,trait,degree])!;
    static object Entry(string id="fire", string family="InnerFire", Array? selectors=null, string? provider="fire.reforge", string? version="v1", string ready="Ready", string[]? issues=null, string classic="fire.classic") => Activator.CreateInstance(T("CareerRegistration"),[id,family,selectors??ArrayOf("CareerSelector",Selector()),classic,provider,version,Enum.Parse(T("CareerReadiness"),ready),issues??[]])!;
    static object Registry(params object[] entries) => Activator.CreateInstance(T("CareerRegistry"),[ArrayOf("CareerRegistration",entries)])!;
    static object Resolve(object registry, string mode="Reforge", params object[] selectors) => registry.GetType().GetMethod("Resolve")!.Invoke(registry,[mode,ArrayOf("CareerSelector",selectors.Length==0?[Selector()]:selectors)])!;
    static void Result(object result, string kind, string reason, string? family=null, string? provider=null) {
        Check.Equal(kind,Get(result,"Owner").ToString(),"Single owner"); Check.Equal(reason,Get(result,"Reason").ToString(),"Decision reason");
        Check.Equal(family,(string?)Get(result,"FamilyId"),"Family"); Check.Equal(provider,(string?)Get(result,"ProviderId"),"Provider");
        if(kind!="Reforge") Check.Equal(null,(string?)Get(result,"ProviderVersion"),"No Reforge version on fallback");
    }
    static void Reject(Action action) { try { action(); } catch(TargetInvocationException e) when(e.InnerException is ArgumentException) { return; } throw new InvalidOperationException("Expected invalid registration rejection"); }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeRegistry.AliasesAndExactSelectors",f=>{
            var registry=Registry(Entry(selectors:ArrayOf("CareerSelector",Selector(),Selector(trait:"FireTitle",degree:2))));
            var result=Resolve(registry,"Reforge",Selector("OWNER.MOD"),Selector(trait:"FireTitle",degree:2),Selector());
            Result(result,"Reforge","Ready","InnerFire","fire.reforge"); Check.Equal("v1",(string)Get(result,"ProviderVersion"),"Exact version");
            foreach(var selector in new[]{Selector(trait:"fire"),Selector(degree:1),Selector("other.mod")}) Result(Resolve(registry,"Reforge",selector),"Classic","UnknownSelector",provider:"Classic.Compatibility");
        });
        yield return new("ReforgeRegistry.WholeCareerAndModes",f=>{
            var registry=Registry(Entry(),Entry("priest","Priest",ArrayOf("CareerSelector",Selector(trait:"Priest"))));
            Result(Resolve(registry,"Classic"),"Classic","ClassicMode","InnerFire","fire.classic");
            Result(Resolve(registry,"reforge"),"Suspended","InvalidMode");
            foreach(var pair in new[]{new[]{Selector(),Selector(trait:"Unknown")},new[]{Selector(trait:"Unknown"),Selector()}}) Result(Resolve(registry,"Reforge",pair),"Classic","UnknownSelector",provider:"Classic.Compatibility");
            Result(Resolve(registry,"Reforge",Selector(),Selector(trait:"Priest")),"Classic","ConflictingFamilies",provider:"Classic.Compatibility");
            Result(registry.GetType().GetMethod("Resolve")!.Invoke(registry,["Reforge",ArrayOf("CareerSelector")])!,"Suspended","InvalidQuery");
            Result(registry.GetType().GetMethod("Resolve")!.Invoke(registry,["Reforge",null])!,"Suspended","InvalidQuery");
            Result(Resolve(registry,"Reforge",Selector(),null!),"Suspended","InvalidQuery");
        });
        yield return new("ReforgeRegistry.ReadinessAndExceptions",f=>{
            foreach(string ready in new[]{"Pending","Unvalidated"}) Result(Resolve(Registry(Entry(ready:ready))),"Classic",ready,"InnerFire","fire.classic");
            Result(Resolve(Registry(Entry(provider:null,version:null,ready:"Pending"))),"Classic","MissingProvider","InnerFire","fire.classic");
            Result(Resolve(Registry(Entry(issues:["dependency.missing","def.incompatible"]))),"Classic","RegistrationException","InnerFire","fire.classic");
            foreach(string family in new[]{"InnerFire","Priest","Gladiator"}) Result(Resolve(Registry(Entry(family:family,ready:"Unvalidated"))),"Classic","Unvalidated",family,"fire.classic");
        });
        yield return new("ReforgeRegistry.RejectAmbiguityInEveryOrder",f=>{
            var first=Entry();
            foreach(var other in new[]{Entry(),Entry("fire","Other",ArrayOf("CareerSelector",Selector(trait:"Other"))),Entry("second","Other"),Entry("second","InnerFire",ArrayOf("CareerSelector",Selector(trait:"Title")),version:"v2")}) {
                Reject(()=>Registry(first,other)); Reject(()=>Registry(other,first));
            }
            Reject(()=>Entry(selectors:ArrayOf("CareerSelector",Selector(),Selector("OWNER.MOD"))));
        });
        yield return new("ReforgeRegistry.RequiredIdentityValidation",f=>{
            foreach(string invalid in new[]{""," "," Fire","Fire "}) { Reject(()=>Selector(trait:invalid)); Reject(()=>Selector(package:invalid)); Reject(()=>Entry(id:invalid)); Reject(()=>Entry(family:invalid)); Reject(()=>Entry(classic:invalid)); Reject(()=>Entry(provider:invalid)); Reject(()=>Entry(version:invalid)); }
            Reject(()=>Entry(selectors:ArrayOf("CareerSelector"))); Reject(()=>Entry(provider:null)); Reject(()=>Entry(version:null));
            Reject(()=>Entry(provider:null,version:null)); Reject(()=>Entry(issues:[""])); Reject(()=>Registry((object)null!));
            Result(Resolve(Registry(Entry(selectors:ArrayOf("CareerSelector",Selector(degree:-2)))),"Reforge",Selector(degree:-2)),"Reforge","Ready","InnerFire","fire.reforge");
        });
        yield return new("ReforgeRegistry.OrdinalContractsAndInvariantPackage",f=>{
            var previous=System.Globalization.CultureInfo.CurrentCulture;
            try {
                System.Globalization.CultureInfo.CurrentCulture=new System.Globalization.CultureInfo("tr-TR");
                var upper=Entry("Fire","InnerFire",ArrayOf("CareerSelector",Selector("OWNER.IDENTITY","Fire")),"Provider.V1","Version.A");
                var lower=Entry("fire","innerfire",ArrayOf("CareerSelector",Selector("owner.identity","fire")),"provider.v1","version.a");
                foreach(var registry in new[]{Registry(upper,lower),Registry(lower,upper)}) {
                    var result=Resolve(registry,"Reforge",Selector("owner.identity","Fire"));
                    Result(result,"Reforge","Ready","InnerFire","Provider.V1");
                    Check.Equal("Version.A",(string)Get(result,"ProviderVersion"),"Version keeps exact identity");
                    Result(Resolve(registry,"Reforge",Selector("OWNER.IDENTITY","fire")),"Reforge","Ready","innerfire","provider.v1");
                    var view=(IList)Get(registry,"Registrations"); Check.Equal("Fire",(string)Get(view[0]!,"RegistrationId"),"Ordinal ordering independent of source order");
                }
            } finally { System.Globalization.CultureInfo.CurrentCulture=previous; }
            Result(Resolve(Registry()),"Classic","UnknownSelector",provider:"Classic.Compatibility");
            Result(Resolve(Registry(Entry(ready:"Pending",issues:["dependency.missing"]))),"Classic","RegistrationException","InnerFire","fire.classic");
            Result(Resolve(Registry(Entry(issues:["dependency.missing"])),"Classic"),"Classic","ClassicMode","InnerFire","fire.classic");
            Reject(()=>Entry(ready:"999"));
        });
        yield return new("ReforgeRegistry.ImmutableSortedSnapshot",f=>{
            var selectors=ArrayOf("CareerSelector",Selector(trait:"Z"),Selector(trait:"A")); var issues=new[]{"z.issue","a.issue"};
            var entry=Entry("z",selectors:selectors,issues:issues); selectors.SetValue(Selector(trait:"Changed"),0); issues[0]="changed";
            var entries=ArrayOf("CareerRegistration",entry,Entry("a","Other",ArrayOf("CareerSelector",Selector(trait:"Other"))));
            var registry=Activator.CreateInstance(T("CareerRegistry"),[entries])!; entries.SetValue(null,0);
            var view=(IList)Get(registry,"Registrations"); Check.Equal("a",(string)Get(view[0]!,"RegistrationId"),"Stable registration ordering");
            var sorted=(IList)Get(view[1]!,"Selectors"); Check.Equal("A",(string)Get(sorted[0]!,"TraitDefName"),"Stable selector ordering"); Check.Equal("owner.mod",(string)Get(sorted[0]!,"PackageId"),"Canonical package");
            var exceptions=(IList)Get(view[1]!,"Exceptions"); Check.Equal("a.issue",(string)exceptions[0]!,"Stable exception ordering"); Check.Equal("z.issue",(string)exceptions[1]!,"Input isolation");
            foreach(IList list in new[]{view,sorted,exceptions}) { Check.Equal(true,list.IsReadOnly,"Immutable view"); try {list[0]=null; throw new InvalidOperationException("Mutation accepted");} catch(NotSupportedException){} }
            Result(Resolve(registry,"Reforge",Selector(trait:"Z")),"Classic","RegistrationException","InnerFire","fire.classic");
        });
    }
}
