using System.Collections;
using System.Xml;
using TorannMagic.ModOptions;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgeReservationTests
{
    static Type T(string n) => Check.NotNull(typeof(Settings).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object Call(object o,string n,params object[] a)=>Check.NotNull(o.GetType().GetMethod(n),n).Invoke(o,a)!;
    static object Get(object o,string n)=>Check.NotNull(o.GetType().GetProperty(n),n).GetValue(o)!;
    static Array Inputs(params (string id,long max,long total)[] values) {
        var a=Array.CreateInstance(T("ResourcePoolSnapshot"),values.Length);
        for(int i=0;i<values.Length;i++) a.SetValue(Activator.CreateInstance(T("ResourcePoolSnapshot"),[values[i].id,values[i].max,values[i].total]),i);
        return a;
    }
    static object New(params (string id,long max,long total)[] values)=>Activator.CreateInstance(T("UltimateReservationAccount"),["lineage",Inputs(values.Length==0?[("native.mana",100L,100L)]:values)])!;
    static bool Begin(object a,long seq=1,long tick=0,string family="InnerFire")=>(bool)Call(a,"Begin","lineage",seq,family,"ultimate",tick);
    static bool End(object a,bool cancel=false,long seq=1,long tick=300)=>(bool)Call(a,cancel?"Cancel":"Commit","lineage",seq,tick);
    static object Pool(object a,int i=0)=>((IEnumerable)Get(a,"Pools")).Cast<object>().ElementAt(i);
    static long Value(object a,string n,int i=0)=>(long)Get(Pool(a,i),n);
    static object Round(object a,RuntimeFixture f,Action<XmlDocument>? edit=null) {
        string path=Path.Combine(f.WorkingDirectory,"reservation.xml");
        Scribe.saver.InitSaving(path,"account"); ((IExposable)a).ExposeData(); Scribe.saver.FinalizeSaving();
        if(edit!=null){var xml=new XmlDocument();xml.Load(path);edit(xml);xml.Save(path);}
        var b=Activator.CreateInstance(T("UltimateReservationAccount"))!;
        Scribe.loader.InitLoading(path);((IExposable)b).ExposeData();Scribe.loader.FinalizeLoading();return b;
    }
    static XmlNode Node(XmlDocument x,string p)=>Check.NotNull(x.SelectSingleNode("/account/"+p),p);
    public static IEnumerable<TestCase> Cases() {
        yield return new("ReforgeReservation.SingleAtomicWarmup",f=>{
            var a=New();Check.Equal(true,Begin(a),"Begin");
            Check.Equal(100L,Value(a,"Total"),"Hold isn't spend");Check.Equal(60L,Value(a,"Held"),"60% hold");Check.Equal(40L,Value(a,"Available"),"Available");
            Check.Equal(false,(bool)Call(a,"Spend","lineage","native.mana",41L,1L),"Held excluded");
            Check.Equal(true,(bool)Call(a,"Spend","lineage","native.mana",40L,1L),"Available spend");
            Check.Equal(false,End(a,tick:299),"Warmup299");Check.Equal(true,End(a),"Warmup300 success");
            Check.Equal(0L,Value(a,"Total"),"Full frozen cost deducted");Check.Equal(false,End(a),"No duplicate success");
            Check.Equal(false,End(a,true),"No cancel after success");
            Check.Equal(100L,(long)Call(a,"Gain","lineage","native.mana",long.MaxValue,301L),"Gain capped");
            Check.Equal(false,Begin(a,2,120299,"Priest"),"Across family cooldown");Check.Equal(true,Begin(a,2,120300,"Priest"),"Exact cooldown");
        });
        yield return new("ReforgeReservation.DualAndCancellation",f=>{
            var a=New(("mana",100,100),("stamina",100,39));Check.Equal(false,Begin(a),"Insufficient second");Check.Equal(0L,Value(a,"Held"),"No partial hold");
            Call(a,"Gain","lineage","stamina",61L,0L);Check.Equal(true,Begin(a),"Dual begin");
            Check.Equal(40L,Value(a,"Held"),"First40");Check.Equal(40L,Value(a,"Held",1),"Second40");
            Check.Equal(true,End(a,true,tick:20),"Cancel");Check.Equal(96L,Value(a,"Total"),"First4 spent");Check.Equal(96L,Value(a,"Total",1),"Second4 spent");
            Check.Equal(false,End(a,true,tick:20),"Cancel once");Check.Equal(false,End(a,tick:300),"Cancel cannot commit");
            Check.Equal(false,Begin(a,1,6020),"Replay");Check.Equal(false,Begin(a,2,6019),"Lockout");Check.Equal(true,Begin(a,2,6020),"Boundary");
            var single=New();Begin(single);End(single,true,tick:1);Check.Equal(94L,Value(single,"Total"),"Single6 fee");
        });
        yield return new("ReforgeReservation.IdentityTimeAndPrecision",f=>{
            var a=New(("native",1,1));Check.Equal(false,Begin(a,1,-1),"Negative tick");Check.Equal(false,Begin(a,2),"Must next sequence");Check.Equal(true,Begin(a),"Start");
            Check.Equal(1L,Value(a,"Held"),"Tiny ceil");Check.Equal(false,Begin(a,2,1),"Concurrent");
            Check.Equal(false,(bool)Call(a,"Commit","other",1L,300L),"Wrong lineage");Check.Equal(false,End(a,seq:2),"Wrong attempt");
            Check.Equal(true,End(a,true,tick:1),"Tiny cancel");Check.Equal(0L,Value(a,"Total"),"Ceil fee");
            Check.Equal(0L,(long)Call(a,"Gain","lineage","native",1L,0L),"Rewind gain");
            var huge=New(("native",long.MaxValue,long.MaxValue));Check.Equal(false,Begin(huge,tick:long.MaxValue-299),"Warmup overflow");Check.Equal(0L,Value(huge,"Held"),"Overflow atomic");
            Check.Equal(true,Begin(huge),"Huge pool valid");Check.Equal(5534023222112865485L,Value(huge,"Held"),"Overflow safe60%");Check.Equal(false,End(huge,tick:long.MaxValue),"Cooldown overflow");Check.Equal(true,End(huge),"Overflow did not settle");
        });
        yield return new("ReforgeReservation.ScribeActiveAndSettled",f=>{
            foreach(bool cancel in new[]{false,true}) {
                var a=New();Begin(a,tick:10);a=Round(a,f);Check.Equal(true,(bool)Get(a,"IsValid"),"Valid active load");Check.Equal(60L,Value(a,"Held"),"Hold persists");
                Check.Equal(false,End(a,tick:309),"Loaded warmup");Check.Equal(true,End(a,cancel,tick:310),"Loaded settlement");
                a=Round(a,f);Check.Equal(false,End(a,tick:310),"Loaded settled no effect");Check.Equal(cancel?94L:40L,Value(a,"Total"),"No refill");
                Check.Equal(false,Begin(a,1,cancel?6310:120310),"Loaded replay");Call(a,"Gain","lineage","native.mana",100L,cancel?6310L:120310L);Check.Equal(true,Begin(a,2,cancel?6310:120310,"Priest"),"Loaded sequence and family");
            }
        });
        yield return new("ReforgeReservation.CorruptionStaysClosed",f=>{
            var source=New(("mana",100,100),("stamina",100,100));Begin(source,tick:10);
            foreach(string change in new[]{"schema","missing","negative","overcapacity","held","duplicatePool","deadline","sequence","duplicateField","state","lineage"}) {
                var a=Round(source,f,x=>{switch(change){
                    case "schema":Node(x,"schema").InnerText="99";break;
                    case "missing":var n=Node(x,"lastTick");n.ParentNode!.RemoveChild(n);break;
                    case "negative":Node(x,"pools/li/total").InnerText="-1";break;
                    case "overcapacity":Node(x,"pools/li/total").InnerText="101";break;
                    case "held":Node(x,"pools/li/held").InnerText="39";break;
                    case "duplicatePool":Node(x,"pools/li[2]/id").InnerText="mana";break;
                    case "deadline":Node(x,"readyTick").InnerText="309";break;
                    case "sequence":Node(x,"sequence").InnerText="0";break;
                    case "duplicateField":Node(x,"schema").ParentNode!.AppendChild(Node(x,"schema").CloneNode(true));break;
                    case "state":Node(x,"state").InnerText="7";break;
                    case "lineage":Node(x,"lineage").InnerText="";break;
                }});
                Check.Equal(false,(bool)Get(a,"IsValid"),change);a=Round(a,f);Check.Equal(false,(bool)Get(a,"IsValid"),"Resave "+change);
                Check.Equal(false,End(a,tick:310),"No corrupt success");Check.Equal(0L,(long)Call(a,"Gain","lineage","mana",10L,310L),"No corrupt gain");
            }
            var empty=Activator.CreateInstance(T("UltimateReservationAccount"))!;Check.Equal(false,Begin(empty),"Serialization constructor inert");
        });
        yield return new("ReforgeReservation.HeldGainsAndExhaustion",f=>{
            var a=New();Begin(a);Call(a,"Spend","lineage","native.mana",20L,1L);
            Check.Equal(20L,(long)Call(a,"Gain","lineage","native.mana",long.MaxValue,2L),"Gain counts held toward cap");
            Check.Equal(100L,Value(a,"Total"),"No overshoot");Check.Equal(60L,Value(a,"Held"),"Frozen hold");
            a=Round(a,f,x=>Node(x,"sequence").InnerText=long.MaxValue.ToString());
            Check.Equal(true,(bool)Get(a,"IsValid"),"Final sequence is valid");Check.Equal(true,End(a,seq:long.MaxValue),"Final attempt settles");
            Call(a,"Gain","lineage","native.mana",100L,120300L);
            Check.Equal(false,Begin(a,long.MinValue,120300),"No wrapped sequence");Check.Equal(false,Begin(a,long.MaxValue,120300),"No replay at exhaustion");
            var cancel=New();Begin(cancel);Check.Equal(false,End(cancel,true,tick:long.MaxValue-5999),"Cancel deadline overflow");
            Check.Equal(60L,Value(cancel,"Held"),"Rejected cancellation retains hold");Check.Equal(true,End(cancel,true,tick:long.MaxValue-6000),"Exact last cancel deadline");
        });
        yield return new("ReforgeReservation.RequiredSaveValues",f=>{
            var source=New();Begin(source,tick:10);
            foreach(string field in new[]{"schema","invalid","lineage","pools","state","sequence","lastTick","startTick","readyTick","cooldownUntil","family","ability","pools/li/id","pools/li/maximum","pools/li/total","pools/li/held","pools/li/cost","pools/li/invalid"}) {
                var a=Round(source,f,x=>{var n=Node(x,field);n.ParentNode!.RemoveChild(n);});
                Check.Equal(false,(bool)Get(a,"IsValid"),"Missing "+field);a=Round(a,f);Check.Equal(false,(bool)Get(a,"IsValid"),"Persist missing "+field);
            }
            var fresh=Round(New(),f);Check.Equal(true,(bool)Get(fresh,"IsValid"),"Fresh roundtrip");Check.Equal(true,Begin(fresh),"Fresh loaded can begin");
            foreach(bool cancelled in new[]{false,true}){
                var settled=New();Begin(settled,tick:10);End(settled,cancelled,tick:310);
                settled=Round(settled,f,x=>Node(x,"cooldownUntil").InnerText="1");
                Check.Equal(false,(bool)Get(settled,"IsValid"),"Invalid settled deadline");
            }
        });
        yield return new("ReforgeReservation.BeginRequiresRepresentableCompletionCooldown",f=>{
            var a=New();
            Check.Equal(false,Begin(a,tick:long.MaxValue-300),"Reject attempt that can never settle");
            Check.Equal(false,Begin(a,tick:long.MaxValue-120299),"Reject one tick beyond completion deadline capacity");
            Check.Equal(0L,Value(a,"Held"),"Rejected attempt has no hold");
            Check.Equal(100L,Value(a,"Total"),"Rejected attempt preserves resources");
            Check.Equal(0L,(long)Get(a,"LastAcceptedSequence"),"Rejected attempt preserves sequence");
            Check.Equal(true,Begin(a,tick:long.MaxValue-120300),"Last safe begin tick accepted");
            Check.Equal(true,End(a,tick:long.MaxValue-120000),"Last safe attempt completes");
            Check.Equal(long.MaxValue,(long)Get(a,"CooldownUntil"),"Completion deadline exactly representable");
            Check.Equal(40L,Value(a,"Total"),"Last safe attempt paid once");
            var active=New();Begin(active);
            active=Round(active,f,x=>{
                Node(x,"startTick").InnerText=(long.MaxValue-300).ToString();
                Node(x,"lastTick").InnerText=(long.MaxValue-300).ToString();
                Node(x,"readyTick").InnerText=long.MaxValue.ToString();
            });
            Check.Equal(false,(bool)Get(active,"IsValid"),"Loaded impossible attempt rejected");
        });
        yield return new("ReforgeReservation.MalformedScalarCannotNormalize",f=>{
            foreach(bool preparing in new[]{false,true})
            foreach(string field in new[]{"schema","state","sequence","lastTick","startTick","readyTick","cooldownUntil","invalid","pools/li/maximum","pools/li/total","pools/li/held","pools/li/cost","pools/li/invalid"})
            foreach(string malformed in new[]{"null","garbage","overflow"}) {
                var source=New();if(preparing)Begin(source);
                var a=Round(source,f,x=>{
                    var n=(XmlElement)Node(x,field);
                    if(malformed=="null")n.SetAttribute("IsNull","True");
                    else n.InnerText=malformed=="garbage"?"garbage":"9223372036854775808";
                });
                Check.Equal(false,(bool)Get(a,"IsValid"),$"Reject scalar {preparing}/{field}/{malformed}");
                a=Round(a,f);Check.Equal(false,(bool)Get(a,"IsValid"),"Malformed scalar remains invalid after resave");
                Check.Equal(false,Begin(a),"No fresh entitlement");Check.Equal(false,End(a),"No malformed completion");
            }
        });
        yield return new("ReforgeReservation.ResourceMutationCannotStrandHoldAtTimeExhaustion",f=>{
            foreach(string operation in new[]{"Spend","Gain"}){
                var a=New();Begin(a);
                var result=Call(a,operation,"lineage","native.mana",0L,long.MaxValue);
                if(operation=="Spend")Check.Equal(false,(bool)result,"Rejected out-of-range spend");
                else Check.Equal(0L,(long)result,"Rejected out-of-range gain");
                Check.Equal(60L,Value(a,"Held"),"Hold preserved");
                Check.Equal(true,End(a,true,tick:long.MaxValue-6000),"Rejected operation did not strand cancellation");
            }
            var boundary=New();Begin(boundary);
            Check.Equal(true,(bool)Call(boundary,"Spend","lineage","native.mana",0L,long.MaxValue-6000),"Last cancellable mutation tick accepted");
            Check.Equal(false,End(boundary,tick:long.MaxValue-6000),"Too late for success cooldown");
            Check.Equal(true,End(boundary,true,tick:long.MaxValue-6000),"Late cancellation still possible");
        });
        yield return new("ReforgeReservation.InputIsolationAndValidation",f=>{
            var inputs=Inputs(("mana",100,100));var a=Activator.CreateInstance(T("UltimateReservationAccount"),["lineage",inputs])!;inputs.SetValue(null,0);Check.Equal(true,Begin(a),"Own input copy");
            var view=Pool(a);Check.Equal(false,view.GetType().GetProperties().Any(p=>p.SetMethod?.IsPublic==true),"Immutable pool view");
            foreach(var values in new[]{Array.Empty<(string,long,long)>(),new[]{("a",0L,0L)},new[]{("a",1L,2L)},new[]{("a",1L,-1L)},new[]{("a",1L,1L),("a",1L,1L)},new[]{("a",1L,1L),("b",1L,1L),("c",1L,1L)}}){
                bool rejected=false;try{Activator.CreateInstance(T("UltimateReservationAccount"),["lineage",Inputs(values)]);}catch(System.Reflection.TargetInvocationException e) when(e.InnerException is ArgumentException){rejected=true;}
                Check.Equal(true,rejected,"Invalid snapshot rejected");
            }
        });
    }
}





