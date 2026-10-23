using System.Reflection;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;

// Native Pawn/map/Allied policy and Scribe run unchanged. The existing Circle
// fixture controls health/cache collaborators; this suite never invokes damage.
internal static class ReforgePriestBarrierTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type T(string n) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + n), "owned finite barrier " + n);
    static object? Call(object o,string n,params object?[] a)=>o.GetType().GetMethod(n,F)!.Invoke(o,a);
    static V Get<V>(object o,string n)=>(V)o.GetType().GetProperty(n,F)!.GetValue(o)!;
    static void Set(object o,string n,object v)=>FleshStatTests.Set(o,n,v);
    static void Near(float expected,float actual,string why)=>FleshStatTests.Near(expected,actual,why);
    static object Binding(string family="Priest")=>Activator.CreateInstance(T("CareerProviderBinding"),F,null,[1,"circle-lineage","circle-registration",family,"circle-provider","v1",true],null)!;
    sealed class World:IDisposable
    {
        internal readonly object Native;
        internal readonly Pawn Caster,Patient;
        internal readonly Map Map;
        internal readonly object Binding;
        internal World(){Native=Activator.CreateInstance(typeof(ReforgePriestHealingCircleTests).GetNestedType("World",F)!,true)!;Caster=Field<Pawn>("Caster");Patient=Field<Pawn>("Patient");Map=Field<Map>("Map");Binding=Field<object>("Binding");}
        internal V Field<V>(string n)=>(V)Native.GetType().GetField(n,F)!.GetValue(Native)!;
        internal Pawn Add(int id)=>(Pawn)Call(Native,"Add",id,new IntVec3(20,0,20))!;
        internal void Hostile(bool value)=>Call(Native,"Hostile",value);
        public void Dispose()=>((IDisposable)Native).Dispose();
    }
    static object? Create(World w,int kind=0,int rank=1,int sanctuary=0,long cast=7,int start=100,IReadOnlyList<Pawn>? patients=null,Pawn? caster=null,object? binding=null)
        =>T("PriestBarrierPool").GetMethod("Create",F)!.Invoke(null,[caster??w.Caster,w.Map,patients??new[]{w.Patient},Enum.ToObject(T("PriestBarrierKind"),kind),rank,sanctuary,cast,binding??w.Binding,start]);
    static object Ready(World w,int kind=0,int rank=1,int sanctuary=0,long cast=7,int start=100,IReadOnlyList<Pawn>? patients=null,Pawn? caster=null)
        =>Check.NotNull(Create(w,kind,rank,sanctuary,cast,start,patients,caster),"closed barrier created");
    static object Candidate(World w,object pool,Func<bool>? authority=null,Pawn? caster=null,object? binding=null,long cast=7,string profile="Priest.tree.v1")
        =>Activator.CreateInstance(T("PriestBarrierPool").GetNestedType("Candidate",F)!,F,null,[pool,caster??w.Caster,w.Map,cast,binding??w.Binding,profile,authority??(()=>true)],null)!;
    static object Hit(World w,float damage,int now,params object[] candidates)
    {Set(Find.TickManager,"ticksGameInt",now);var type=T("PriestBarrierPool");var array=Array.CreateInstance(type.GetNestedType("Candidate",F)!,candidates.Length);for(int i=0;i<candidates.Length;i++)array.SetValue(candidates[i],i);return type.GetMethod("AbsorbOne",F)!.Invoke(null,[array,w.Patient,damage,now])!;}
    static void Result(object result,float absorbed,float remainder,string why){Near(absorbed,Get<float>(result,"Absorbed"),why+" absorbed");Near(remainder,Get<float>(result,"Remainder"),why+" remainder");}
    static string Save(RuntimeFixture f,World w,object pool)=>(string)typeof(ReforgePriestHealingCircleTests).GetMethod("Save",F)!.Invoke(null,[f,w.Native,pool])!;
    static object Load(RuntimeFixture f,World w,string xml)
    {
        string path=Path.Combine(f.WorkingDirectory,"barrier-load.xml");File.WriteAllText(path,xml);var value=Activator.CreateInstance(T("PriestBarrierPool"),true)!;ReforgePriestHealingCircleTests.Envelope? e=null;
        try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",value);var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var x in w.Field<List<Pawn>>("Pawns").Cast<ILoadReferenceable>().Append(w.Map))dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[x]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}return value;
    }
    static string Edit(string xml,Action<XmlDocument,XmlNode> edit){var d=new XmlDocument();d.LoadXml(xml);edit(d,d.SelectSingleNode("/root/data")!);return d.OuterXml;}
    public static IEnumerable<TestCase> Cases()=>Core().Select(t=>new TestCase(t.Name,f=>{T("PriestBarrierPool");t.Body(f);}));
    static IEnumerable<TestCase> Core()
    {
        // A per-patient budget or nominal capacity return breaks this shared depletion proof.
        yield return new("ReforgePriestBarrier.SharedFiniteRanksAndFractionalExcess",f=>{
            foreach(var row in new[]{(1,30f),(2,45f),(3,60f)}){using var w=new World();var second=w.Add(53);var third=w.Add(54);var p=Ready(w,rank:row.Item1,patients:new[]{w.Patient,second,third});var c=Candidate(w,p);Result(Hit(w,12.5f,100,c),12.5f,0,"first patient");
                var method=T("PriestBarrierPool").GetMethod("AbsorbOne",F)!;var a=Array.CreateInstance(T("PriestBarrierPool").GetNestedType("Candidate",F)!,1);a.SetValue(c,0);Result(method.Invoke(null,[a,second,row.Item2,100])!,row.Item2-12.5f,12.5f,"different patient shares remainder");Result(Hit(w,1,100,c),0,1,"exhausted");Near(0,Get<float>(p,"Remaining"),"exact depletion");Near(row.Item2,Get<float>(p,"OriginalCapacity"),"immutable original");}
            using var v=new World();var vigil=Ready(v,kind:1);Result(Hit(v,101,100,Candidate(v,vigil)),100,1,"Vigil authored shared100");
            // Reported protection must fit the actual persisted Single debit, including
            // repeated sub-ULP and ordinary fractional hits. Exact double comparisons
            // expose rounding gaps; Near's tolerance must never hide free absorption.
            var errors=new List<string>();
            foreach(float request in new[]{1e-7f,float.Epsilon,.3f,.1f}){
                using var small=new World();object pool=Ready(small);double reported=0;float initial=Get<float>(pool,"Remaining");
                for(int i=0;i<32;i++){
                    float before=Get<float>(pool,"Remaining");var result=Hit(small,request,100+i,Candidate(small,pool));float amount=Get<float>(result,"Absorbed");float after=Get<float>(pool,"Remaining");double debit=(double)before-(double)after;
                    if(!float.IsFinite(amount)||amount<0||(double)amount>(double)request||(double)amount>debit||after<0||after>before)errors.Add($"request={request:R}, hit={i}, absorbed={(double)amount:R}, durableDebit={debit:R}");
                    if(request<=1e-7f&&(amount!=0f||Get<float>(result,"Remainder")!=request||after!=before))errors.Add("under-resolution request must pass through in full with zero absorption and no debit");
                    reported+=(double)amount;
                    if(reported>(double)initial-(double)after)errors.Add("cumulative reported absorption exceeds durable consumption");
                    if(i==15||i==31){string xml=Save(f,small,pool);var d=new XmlDocument();d.LoadXml(xml);float saved=float.Parse(d.SelectSingleNode("//remaining")!.InnerText,System.Globalization.CultureInfo.InvariantCulture);if(saved!=after||reported>(double)initial-(double)saved)errors.Add("saved remaining cannot fund reported absorption");pool=Load(f,small,xml);pool=Load(f,small,Save(f,small,pool));if(Get<float>(pool,"Remaining")!=after)errors.Add("roundtrip/resave changes durable remaining");}
                }
            }
            Check.Equal(0,errors.Count,"finite spending uses exact durable debit: "+string.Join("; ",errors.Take(8)));
        });
        // Replacing supplied cohort, accepting foreign scalar ranks or ID aliases breaks admission.
        yield return new("ReforgePriestBarrier.ClosedCohortAndNativeZeroIdentity",_=>{
            using var w=new World();w.Map.uniqueID=0;w.Patient.thingIDNumber=0;var list=new List<Pawn>{w.Patient};var p=Ready(w,patients:list);list.Clear();list.Add(w.Add(55));Result(Hit(w,1,100,Candidate(w,p)),1,0,"caller list copied; map/patient0 supported");
            foreach(var row in new[]{(-1,1,0),(2,1,0),(0,0,0),(0,4,0),(0,1,4),(1,2,0),(1,1,1)})Check.Equal<object?>(null,Create(w,row.Item1,row.Item2,row.Item3),"closed kind/rank/doctrine");
            Check.Equal<object?>(null,Create(w,patients:Array.Empty<Pawn>()),"empty");Check.Equal<object?>(null,Create(w,patients:new[]{w.Patient,w.Patient}),"duplicate reference");var alias=w.Add(0);Check.Equal<object?>(null,Create(w),"ambiguous native ID across spawned list");alias.thingIDNumber=56;
            var four=new[]{w.Patient,w.Add(57),w.Add(58),w.Add(59)};Check.Equal<object?>(null,Create(w,patients:four),"Ward max3");Check.NotNull(Create(w,kind:1,patients:four),"Vigil max4");Check.Equal<object?>(null,Create(w,binding:Binding("FireMage")),"source family");w.Caster.thingIDNumber=0;Check.Equal<object?>(null,Create(w),"native caster positive restriction");
        });
        // Wrong original-cap ordering, local-cast chronology or remainder stacking fails these hits.
        yield return new("ReforgePriestBarrier.OnePoolOriginalCapacityAndCrossOwnerOrder",_=>{
            using var w=new World();var ward=Ready(w,rank:3);var vigil=Ready(w,kind:1,cast:8);Result(Hit(w,99,100,Candidate(w,vigil,cast:8)),99,0,"drain larger");Result(Hit(w,10,101,Candidate(w,ward),Candidate(w,vigil,cast:8)),1,9,"larger ORIGINAL wins without stack");Result(Hit(w,10,102,Candidate(w,vigil,cast:8),Candidate(w,ward)),10,0,"exhausted larger skipped");Near(50,Get<float>(ward,"Remaining"),"smaller untouched by previous remainder");
            var olderOwner=w.Add(61);var newerOwner=w.Add(60);var older=Ready(w,cast:99,start:90,caster:olderOwner);var newer=Ready(w,cast:1,start:100,caster:newerOwner);Result(Hit(w,1,103,Candidate(w,newer,caster:newerOwner,cast:1),Candidate(w,older,caster:olderOwner,cast:99)),1,0,"commit chronology before local sequence");Near(29,Get<float>(older,"Remaining"),"older consumed");Near(30,Get<float>(newer,"Remaining"),"newer unspent");
            var idTie=Ready(w,cast:2,start:90,caster:newerOwner);Hit(w,1,104,Candidate(w,older,caster:olderOwner,cast:99),Candidate(w,idTie,caster:newerOwner,cast:2));Near(29,Get<float>(idTie,"Remaining"),"cast ID second tie");var nativeTie=Ready(w,cast:2,start:90,caster:olderOwner);Hit(w,1,105,Candidate(w,nativeTie,caster:olderOwner,cast:2),Candidate(w,idTie,caster:newerOwner,cast:2));Near(28,Get<float>(idTie,"Remaining"),"native caster ID final tie");
        });
        yield return new("ReforgePriestBarrier.FiniteRequestsClockAndExactDuration",_=>{
            using(var w=new World()){var p=Ready(w);foreach(float request in new[]{0,-1,float.NaN,float.PositiveInfinity,float.NegativeInfinity})Near(0,Get<float>(Hit(w,request,100,Candidate(w,p)),"Absorbed"),"invalid amount");Near(30,Get<float>(p,"Remaining"),"invalid amounts never spend");Result(Hit(w,float.MaxValue,100,Candidate(w,p)),30,float.MaxValue,"finite huge request");}
            foreach(var row in new[]{(0,1,0,1000),(0,3,3,1360),(1,1,0,1600)}){using var w=new World();var p=Ready(w,row.Item1,row.Item2,row.Item3);Result(Hit(w,1,row.Item4-1,Candidate(w,p)),1,0,"last live tick");Result(Hit(w,1,row.Item4,Candidate(w,p)),0,1,"expiry exclusive");Check.Equal(true,Get<bool>(p,"Ended"),"expiry terminal");}
            foreach(int tick in new[]{99,110}){using var w=new World();var p=Ready(w);Hit(w,1,120,Candidate(w,p));Result(Hit(w,1,tick,Candidate(w,p)),0,1,"rewind refused");Result(Hit(w,1,121,Candidate(w,p)),0,1,"rewind cannot revive");}
            using var overflow=new World();Check.Equal<object?>(null,Create(overflow,start:int.MaxValue-899),"expiry arithmetic overflow");
        });
        yield return new("ReforgePriestBarrier.StickyAuthorityAndAllCandidateReentryGuards",_=>{
            using var w=new World();var large=Ready(w,kind:1,cast:8);var small=Ready(w);int denied=0;var denial=Candidate(w,large,()=>{denied++;return false;},cast:8);Result(Hit(w,4,100,denial,Candidate(w,small)),4,0,"known denial falls back");Result(Hit(w,4,101,denial,Candidate(w,small)),4,0,"denial terminal");Check.Equal(1,denied,"no revival callback");
            var a=Ready(w,rank:2,cast:9);var b=Ready(w,cast:10);object[] nested=[];int calls=0;var first=Candidate(w,a,()=>{calls++;Result(Hit(w,10,102,nested),0,10,"all candidate guards acquired");return true;},cast:9);nested=[first,Candidate(w,b,cast:10)];Result(Hit(w,5,102,nested),5,0,"one outer spend");Near(40,Get<float>(a,"Remaining"),"selected spent once");Near(30,Get<float>(b,"Remaining"),"nested never spent other guarded pool");Check.Equal(1,calls,"authority once per invocation");
        });
        yield return new("ReforgePriestBarrier.CallbackMutationDenialAndUnknownBatchFailClosed",_=>{
            foreach(string mutation in new[]{"identity","health","map","clock","retire"}){using var w=new World();var p=Ready(w);var c=Candidate(w,p,()=>{if(mutation=="identity")w.Patient.thingIDNumber=99;if(mutation=="health")w.Patient.health=new Pawn_HealthTracker(w.Patient);if(mutation=="map")Set(w.Patient,"mapIndexOrState",(sbyte)-1);if(mutation=="clock")Set(Find.TickManager,"ticksGameInt",101);if(mutation=="retire")Call(p,"Retire");return true;});Result(Hit(w,5,100,c),0,5,"postcallback "+mutation);Near(30,Get<float>(p,"Remaining"),"validation never burns amount");Check.Equal(true,Get<bool>(p,"Ended"),"mutation retires source");}
            using var x=new World();var good=Ready(x);var bad=Ready(x,kind:1,cast:8);try{Result(Hit(x,3,100,Candidate(x,good),Candidate(x,bad,()=>throw new InvalidOperationException("unknown authority"),cast:8)),0,3,"unknown batch");}catch(TargetInvocationException e)when(e.InnerException is InvalidOperationException){}Near(30,Get<float>(good,"Remaining"),"exception never grants earlier candidate success");Near(100,Get<float>(bad,"Remaining"),"exception never spends");
        });
        yield return new("ReforgePriestBarrier.MonotonicMemberRetirementAndExactSource",f=>{
            foreach(string reason in new[]{"dead","leave","alliance"}){using var w=new World();var p=Ready(w);if(reason=="dead")Set(w.Patient.health,"healthState",PawnHealthState.Dead);if(reason=="leave")Set(w.Patient,"mapIndexOrState",(sbyte)-1);if(reason=="alliance")w.Hostile(true);Result(Hit(w,1,100,Candidate(w,p)),0,1,"member loss");Set(w.Patient.health,"healthState",PawnHealthState.Mobile);Set(w.Patient,"mapIndexOrState",(sbyte)0);w.Hostile(false);Result(Hit(w,1,101,Candidate(w,p)),0,1,"no recovered/replaced membership");var restored=Load(f,w,Save(f,w,p));restored=Load(f,w,Save(f,w,restored));Result(Hit(w,1,102,Candidate(w,restored)),0,1,"member retirement persists across resave after native return");}
            foreach(string mismatch in new[]{"cast","profile","binding","caster"}){using var w=new World();var p=Ready(w);Result(Hit(w,1,100,Candidate(w,p,cast:mismatch=="cast"?9:7,profile:mismatch=="profile"?"foreign":"Priest.tree.v1",binding:mismatch=="binding"?Binding("FireMage"):null,caster:mismatch=="caster"?w.Patient:null)),0,1,"exact "+mismatch);Result(Hit(w,1,101,Candidate(w,p)),0,1,"source mismatch terminal");}
        });
        yield return new("ReforgePriestBarrier.ScribeSpentAndAuthorityTimeSave",f=>{
            using var w=new World();var p=Ready(w);string? during=null;Result(Hit(w,8,100,Candidate(w,p,()=>{during=Save(f,w,p);return true;})),8,0,"commit after authority");var unspent=Load(f,w,during!);Near(30,Get<float>(unspent,"Remaining"),"authority-time save precedes absorption");var loaded=Load(f,w,Save(f,w,p));Near(22,Get<float>(loaded,"Remaining"),"returned result already durably spent");Result(Hit(w,30,101,Candidate(w,loaded)),22,8,"reload finite remainder");Call(loaded,"Retire");var retired=Load(f,w,Save(f,w,loaded));Result(Hit(w,1,102,Candidate(w,retired)),0,1,"retirement survives");
            var missing=Load(f,w,Edit(during!,(d,n)=>{n["cohort"]!["li"]!["patient"]!.RemoveAll();n["cohort"]!["li"]!["patient"]!.Attributes!.Append(d.CreateAttribute("IsNull")).Value="True";}));Check.Equal(true,Get<bool>(missing,"IsValid"),"historical missing patient allowed terminal");Result(Hit(w,1,103,Candidate(w,missing)),0,1,"missing historical slot no effect");Check.Equal("52",string.Join(',',Get<IEnumerable<int>>(missing,"CohortIds")),"identity retained");
        });
        yield return new("ReforgePriestBarrier.StrictScalarSchemaTamperingPersistsInvalidity",f=>{
            using var w=new World();var original=Save(f,w,Ready(w));foreach(var change in new[]{("schema","2"),("invalid","True"),("kind","2"),("rank","0"),("sanctuaryRank","4"),("castIdentity","0"),("casterId","99"),("mapId","99"),("commitTick","2147483647"),("expiryTick","999"),("lastObservedTick","98"),("originalCapacity","45"),("remaining","NaN"),("remaining","31"),("profile","foreign"),("patientId","51"),("terminal","perhaps")}){var bad=Load(f,w,Edit(original,(d,n)=>d.SelectSingleNode("//"+change.Item1)!.InnerText=change.Item2));Check.Equal(false,Get<bool>(bad,"IsValid"),"strict scalar "+change);Result(Hit(w,1,100,Candidate(w,bad)),0,1,"invalid cannot absorb");Check.Equal(false,Get<bool>(Load(f,w,Save(f,w,bad)),"IsValid"),"invalid resave "+change);}
            foreach(string shape in new[]{"unknown","duplicate","missing","nullscalar","foreignattribute","duplicatepatient","missingcaster","missingmap","nullcohort"}){var bad=Load(f,w,Edit(original,(d,n)=>{if(shape=="unknown")n.AppendChild(d.CreateElement("foreign"));if(shape=="duplicate")n.AppendChild(n["schema"]!.CloneNode(true));if(shape=="missing")n.RemoveChild(n["rank"]!);if(shape=="foreignattribute")n["rank"]!.Attributes!.Append(d.CreateAttribute("foreign")).Value="1";if(shape=="duplicatepatient")n["cohort"]!.AppendChild(n["cohort"]!.FirstChild!.CloneNode(true));string? key=shape=="nullscalar"?"rank":shape=="missingcaster"?"caster":shape=="missingmap"?"map":shape=="nullcohort"?"cohort":null;if(key!=null){n[key]!.RemoveAll();n[key]!.Attributes!.Append(d.CreateAttribute("IsNull")).Value="True";}}));Check.Equal(false,Get<bool>(bad,"IsValid"),"closed shape "+shape);Check.Equal(false,Get<bool>(Load(f,w,Save(f,w,bad)),"IsValid"),"closed shape remains invalid "+shape);}
        });
        yield return new("ReforgePriestBarrier.SelectionEnvelopeAndDormantBoundary",_=>{
            using var w=new World();var p=Ready(w);var c=Candidate(w,p);Result(Hit(w,2,100,c,c),0,2,"duplicate pool cannot spend");Near(30,Get<float>(p,"Remaining"),"malformed batch unchanged");Check.Equal(true,p is IExposable,"strict saved domain");Check.Equal(false,p is Thing||p is MapComponent,"no automatic native owner");Check.Equal(0,w.Caster.health.hediffSet.hediffs.Count,"factory no native effect");Check.Equal(0,w.Patient.health.hediffSet.hediffs.Count,"no marker/healing/authority admission");
        });
    }
}
