using System.Reflection;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeResourceDisciplineTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type? Optional(string n) => typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + n);
    static Type T(string n) => Check.NotNull(Optional(n), n);
    static object? Call(string t, string m, params object?[] a) => T(t).GetMethod(m,F)!.Invoke(null,a);
    static object Get(object o, string n) => o.GetType().GetProperty(n,F)!.GetValue(o)!;
    static object Field(object o, string n) => o.GetType().GetField(n,F)!.GetValue(o)!;
    static void Set(object o,string n,object v) => FleshStatTests.Set(o,n,v);
    static void Near(float expected,float actual,string label) => Check.Equal(true,Math.Abs(expected-actual)<.000001f,$"{label}: expected {expected}, got {actual}");
    static object Archive(ReforgeInnerFireSourceTests.World w) => Call("PawnCareerRepository","TryGet",w.Pawn)!;
    static object Ledger(ReforgeInnerFireSourceTests.World w) => Get(Archive(w),"Ledger");
    static object Build(ReforgeInnerFireSourceTests.World w) => Get(Ledger(w).GetType().GetMethod("GetFamily")!.Invoke(Ledger(w),["InnerFire"])!,"Build");
    static void Rank(ReforgeInnerFireSourceTests.World w,int rank)
    {
        var build=Build(w); var counters=(System.Collections.IList)Field(build,"ranks");
        var counter=counters.Cast<object>().SingleOrDefault(c=>(string)Field(c,"id")=="ResourceDiscipline");
        if(rank==0) { if(counter!=null)counters.Remove(counter);return; }
        if(counter!=null) { Set(counter,"units",(long)rank);return; }
        for(int i=0;i<rank;i++)Check.Equal(true,(bool)Ledger(w).GetType().GetMethod("PurchaseRank")!.Invoke(Ledger(w),["InnerFire","ResourceDiscipline",false])!,"earned Discipline purchase");
    }
    static bool Bind(ReforgeInnerFireSourceTests.World w,bool rebind=false,string mode="Reforge")
        => (bool)Call("ResourceDiscipline",rebind?"TryRebind":"TryBind",w.Pawn,Archive(w),w.W.W.Registry,mode,w.W.W.Selectors)!;
    static object? Revision(ReforgeInnerFireSourceTests.World w)
    {
        object?[] a=[w.Pawn,null];return (bool)Call("ResourceDiscipline","TryGetRevision",a)!?a[1]:null;
    }
    static object Prepare(ReforgeInnerFireSourceTests.World w)
    {
        object?[] a=[w.Pawn,"InnerFire.Firebolt",null];
        Check.Equal(true,(bool)Call("NativeManaPayment","TryPrepareFor",a)!,"real native payment preparation");return a[2]!;
    }
    static bool Debit(object payment)=>(bool)payment.GetType().GetMethod("TryDebit",F)!.Invoke(payment,null)!;
    static string Save(RuntimeFixture f,ReforgeInnerFireSourceTests.World w)=>(string)typeof(ReforgePawnTests).GetMethod("Save",F)!.Invoke(null,[f,w.Pawn])!;
    static void Load(RuntimeFixture f,ReforgeInnerFireSourceTests.World w,string xml)=>typeof(ReforgePawnTests).GetMethod("Load",F)!.Invoke(null,[f,w.Pawn,xml]);
    static void Hook(string field,Action? a)=>typeof(ReforgeInnerFireSourceTests).GetField(field,F)!.SetValue(null,a);

    static void MasterBuild(ReforgeInnerFireSourceTests.World w,bool ultimate=true)
    {
        var ledger=Ledger(w);
        var family=ledger.GetType().GetMethod("GetFamily")!.Invoke(ledger,["InnerFire"])!;
        int day=checked((int)(long)Field(ledger,"day")+1);
        while((int)Get(family,"Level")<60)
            typeof(ReforgeTreeTests).GetMethod("CreditDay",F)!.Invoke(null,[ledger,day++,"InnerFire"]);
        foreach(var pair in new[]{("Core1",3),("Core2",3),("Core3",3),("ActiveA",3),("ActiveB",3),
            ("Passive1",5),("Passive2",5),("Passive3",5),("ResourceDiscipline",5),("DoctrineA",3)})
            while((int)Build(w).GetType().GetMethod("Rank")!.Invoke(Build(w),[pair.Item1])!<pair.Item2)
                Check.Equal(true,(bool)ledger.GetType().GetMethod("PurchaseRank")!.Invoke(ledger,["InnerFire",pair.Item1,true])!,"legal earned complete build");
        foreach(string trial in new[]{"InnerFire.protect-allies","InnerFire.safe-firebreaks","InnerFire.support-days"})
            ledger.GetType().GetMethod("RecordTrial")!.Invoke(ledger,["InnerFire","InnerFire.tree.v1",trial]);
        if(ultimate)Check.Equal(true,(bool)ledger.GetType().GetMethod("PurchaseRank")!.Invoke(ledger,["InnerFire","Ultimate",true])!,"earned ultimate");
        Check.Equal(true,(bool)Get(Archive(w),"IsValid"),"valid completed fixture career");
    }
    static void MasterLevel(ReforgeInnerFireSourceTests.World w,int level)
    {
        var family=Ledger(w).GetType().GetMethod("GetFamily")!.Invoke(Ledger(w),["InnerFire"])!;
        Set(family,"lifetime",Call("CareerCurve","CumulativeUnits",level)!);
        Check.Equal(true,(bool)Get(Archive(w),"IsValid"),"valid fixture level transition");
    }

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeResourceDiscipline.Mastery.Completion",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            MasterBuild(w,false);w.Mana.CurLevel=.7f;Check.Equal(true,Bind(w),"bind incomplete veteran");
            w.Comp.ResolveEnchantments();Near(1.1f,w.Comp.maxMP,"unfinished veteran receives Discipline only");
            Check.Equal(true,(bool)Ledger(w).GetType().GetMethod("PurchaseRank")!.Invoke(Ledger(w),["InnerFire","Ultimate",true])!,"last earned point");
            w.Comp.ResolveEnchantments();Near(1.25f,w.Comp.maxMP,"complete level60 base+Discipline+mastery");
            Check.Equal(.7f,w.Mana.CurLevel,"mastery activation never refills");Check.Equal(1f,w.Comp.mpRegenRate,"mastery never increases recovery rate");
        }));
        yield return new("ReforgeResourceDiscipline.Mastery.ReconcileAndLoad",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            MasterBuild(w);Check.Equal(true,Bind(w),"bind veteran");w.Comp.ResolveEnchantments();Near(1.25f,w.Comp.maxMP,"native mastery");
            w.Mana.CurLevel=1.8f;MasterLevel(w,40);w.Comp.ResolveEnchantments();Near(1.1f,w.Comp.maxMP,"mastery removed at40");
            Near(1.1f*(1.8f/1.25f),w.Mana.CurLevel,"conservative overcharge loss");float amount=w.Mana.CurLevel;
            MasterLevel(w,60);w.Comp.ResolveEnchantments();Check.Equal(amount,w.Mana.CurLevel,"regained capacity no refill");
            Load(f,w,Save(f,w));w.Comp.maxMP=1f;Check.Equal(true,Bind(w,true),"trusted saved veteran rebind");
            w.Comp.ResolveEnchantments();Near(1.25f,w.Comp.maxMP,"rebuild from saved career, not effective baseline");Check.Equal(amount,w.Mana.CurLevel,"load preserves exact amount");
        }));
        yield return new("ReforgeResourceDiscipline.Mastery.StalePayment",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            MasterBuild(w);Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();var pending=Prepare(w);
            MasterLevel(w,50);Check.Equal(false,Debit(pending),"mastery change invalidates old price before resolver");
            w.Comp.ResolveEnchantments();Near(1.2f,w.Comp.maxMP,"level50 additive native maximum");
            w.Mana.CurLevel=1f;Check.Equal(true,Debit(Prepare(w)),"new native payment");Near(1f-.15f*1.2f,w.Mana.CurLevel,"cost follows actual nominal maximum");
        }));
        yield return new("ReforgeResourceDiscipline.Mastery.ActiveAura",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            MasterBuild(w);Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();w.Activate();Near(.85f,w.Comp.maxMP,"mastery before fixed aura reservation");
            w.Mana.CurLevel=1.6f;float old=w.Mana.MaxLevel;MasterLevel(w,40);w.Comp.ResolveEnchantments();
            Check.Equal(true,w.Installed,"aura survives coherent conservative decrease");Near(.7f,w.Comp.maxMP,"only Discipline remains before aura");
            Near(w.Mana.MaxLevel*(1.6f/old),w.Mana.CurLevel,"aura and mastery use one amount reconciliation");Check.Equal(.7f,w.Comp.mpRegenRate,"fixed aura recovery remains unchanged");
        }));
        for(int rank=0;rank<=5;rank++) { int r=rank;yield return new("ReforgeResourceDiscipline.NativeRank."+r,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,r);w.Mana.CurLevel=.5f;
            if(Optional("ResourceDiscipline")!=null)Check.Equal(true,Bind(w),"explicit trusted bind");
            w.Comp.ResolveEnchantments();Near(1f+.02f*r,w.Comp.maxMP,"base-one additive rank contribution");
            Check.Equal(1f,w.Comp.mpRegenRate,"no regeneration increase");Check.Equal(.5f,w.Mana.CurLevel,"growth grants no mana");
            var revision=Revision(w);for(int i=0;i<4;i++)w.Comp.ResolveEnchantments();
            Check.Same(revision!,Revision(w),"unchanged resolver preserves revision");Check.Equal(.5f,w.Mana.CurLevel,"no repeated amount rounding");
        })); }
        foreach(float amount in new[]{0f,.5f,1f,1.8f,2f})yield return new("ReforgeResourceDiscipline.Conservative."+amount,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);w.Mana.CurLevel=amount;Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();
            Check.Equal(amount,w.Mana.CurLevel,"growth preserves actual overcharge");
            Rank(w,0);w.Comp.ResolveEnchantments();float expected=Math.Min(amount,1f*(amount/1.1f));
            Check.Equal(expected,w.Mana.CurLevel,"loss uses raw actual nominal fraction");
            Rank(w,5);w.Comp.ResolveEnchantments();Check.Equal(expected,w.Mana.CurLevel,"reacquisition cannot recover lost mana");
        }));
        yield return new("ReforgeResourceDiscipline.ActiveAuraDecrease",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();w.Activate();
            Near(.7f,w.Comp.maxMP,"fixed .4 capacity upkeep");Check.Equal(.7f,w.Comp.mpRegenRate,"fixed .3 regen upkeep");
            w.Mana.CurLevel=1.3f;float old=w.Mana.MaxLevel;Rank(w,0);w.Comp.ResolveEnchantments();
            Check.Equal(true,w.Installed,"prospective amount passes every active aura budget");Near(.6f,w.Comp.maxMP,"reduced capacity");
            Check.Equal(Math.Min(1.3f,w.Mana.MaxLevel*(1.3f/old)),w.Mana.CurLevel,"one coherent final candidate");
            float remaining=w.Mana.CurLevel;w.Off();Near(1f,w.Comp.maxMP,"exact aura release retains new Discipline baseline");Check.Equal(remaining,w.Mana.CurLevel,"release grants no current mana");
        }));
        yield return new("ReforgeResourceDiscipline.DowningAndDespawn",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();float amount=w.Mana.CurLevel;
            Set(w.Pawn.health,"healthState",PawnHealthState.Down);w.Comp.ResolveEnchantments();Near(1.1f,w.Comp.maxMP,"capacity survives downing");
            Set(w.Pawn.health,"healthState",PawnHealthState.Mobile);Set(w.Pawn,"mapIndexOrState",(sbyte)-1);w.Comp.ResolveEnchantments();
            Near(1.1f,w.Comp.maxMP,"permanent capacity survives despawn");Check.Equal(amount,w.Mana.CurLevel,"no recovery toggle drain");
            w.Pawn.Faction.def.isPlayer=false;w.Comp.ResolveEnchantments();Near(1.1f,w.Comp.maxMP,"exact provider owns adult NPC capacity independently of faction");
        }));
        yield return new("ReforgeResourceDiscipline.NativePaymentAndRevision",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Check.Equal(true,Bind(w),"rank zero bind");w.Comp.ResolveEnchantments();var old=Prepare(w);var version=Revision(w);
            Rank(w,5);Check.Equal(false,Debit(old),"rank mutation invalidates preparation even before refresh");
            w.Comp.ResolveEnchantments();Check.Equal(false,ReferenceEquals(version,Revision(w)),"capacity creates a fresh opaque revision");
            w.Mana.CurLevel=1.8f;var payment=Prepare(w);Check.Equal(true,Debit(payment),"actual payment");
            Check.Equal(1.8f-.15f*w.Mana.MaxLevel,w.Mana.CurLevel,"nominal fraction rather than amount or storage ceiling");
        }));
        yield return new("ReforgeResourceDiscipline.AdditiveAndSaturation",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);Check.Equal(true,Bind(w),"bind");w.Inputs.maxMP=.7f;w.Inputs.mpRegenRate=.2f;w.Comp.ResolveEnchantments();
            Near(1.8f,w.Comp.maxMP,"native external offsets stay additive");Near(1.2f,w.Comp.mpRegenRate,"native external regen unaffected");
            w.Inputs.maxMP=4.5f;w.Comp.ResolveEnchantments();Check.Equal(5f,w.Comp.maxMP,"native upper clamp retained");
            w.Mana.CurLevel=8f;Rank(w,0);w.Comp.ResolveEnchantments();Check.Equal(8f,w.Mana.CurLevel,"same effective capacity avoids arithmetic");
        }));
        foreach(string fault in new[]{"amount","rank","reentry","need"})yield return new("ReforgeResourceDiscipline.Precommit."+fault,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();w.Mana.CurLevel=.9f;Rank(w,0);
            Hook("BeforeAssignment",()=>{Hook("BeforeAssignment",null);switch(fault){case "amount":w.Mana.CurLevel=.3f;break;case "rank":Rank(w,1);break;case "need":w.Pawn.needs.AllNeeds.Remove(w.Mana);break;default:w.Comp.ResolveEnchantments();break;}});
            w.Comp.ResolveEnchantments();Check.Equal(fault=="amount"?.3f:.9f,w.Mana.CurLevel,"stale frame cannot debit or refund");
            Check.Equal<object?>(null,Revision(w),"conflict retires publication");
        }));
        yield return new("ReforgeResourceDiscipline.SaveRebindAndProfileVersion",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();w.Mana.CurLevel=1.8f;
            string xml=Save(f,w);Check.Equal(true,xml.Contains("InnerFire.mana.ordinary-adult.v1"),"saved explicit base profile");
            string nativePath=Path.Combine(f.WorkingDirectory,"native-mana.xml");
            try { Scribe.saver.InitSaving(nativePath,"nativeNeed");w.Mana.ExposeData();Scribe.saver.FinalizeSaving(); }
            finally { Scribe.ForceStop(); }
            w.Mana.CurLevel=0f;
            try { Scribe.loader.InitLoading(nativePath);w.Mana.ExposeData();Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            Check.Equal(1.8f,w.Mana.CurLevel,"actual Need_Mana serialization preserves native overcharge amount");
            Load(f,w,xml);Check.Equal<object?>(null,Revision(w),"load discards runtime evidence");
            // Native comp coefficients are not archive provenance. Supply a default reconstruction state.
            w.Comp.maxMP=1f;Check.Equal(true,Bind(w,true),"explicit trusted reconstruction");w.Comp.ResolveEnchantments();
            Near(1.1f,w.Comp.maxMP,"frozen base is not loaded effective coefficient");Check.Equal(1.8f,w.Mana.CurLevel,"first rebuilt profile preserves loaded amount");
            Check.Equal(true,Bind(w,true),"repeat exact rebind");w.Comp.ResolveEnchantments();Check.Equal(1.8f,w.Mana.CurLevel,"repeat rebuild no arithmetic drain");
            Load(f,w,xml.Replace("InnerFire.mana.ordinary-adult.v1","unsupported"));Check.Equal(false,Bind(w,true),"unsupported profile refuses");
            Load(f,w,Save(f,w));Check.Equal(false,Bind(w,true),"unsupported descriptor remains invalid after resave");Check.Equal(1.8f,w.Mana.CurLevel,"invalid profile never repairs mana");
        }));
        yield return new("ReforgeResourceDiscipline.LegacyAbsenceAndInvalidAuthority",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);string legacy=Save(f,w);Load(f,w,legacy);Check.Equal(true,(bool)Get(Archive(w),"IsValid"),"old dormant absence stays valid");
            Check.Equal(false,Bind(w,true),"no descriptor cannot reconstruct itself");Check.Equal(false,Bind(w,mode:"Classic"),"Classic cannot create profile");
            w.Comp.ResolveEnchantments();Check.Equal(1f,w.Comp.maxMP,"no authority means no bonus");
            Check.Equal(true,Bind(w),"explicit first binding");w.Comp.ResolveEnchantments();float amount=w.Mana.CurLevel;
            Set(Archive(w),"invalid",true);Check.Equal<object?>(null,Revision(w),"authority loss refuses revision");Check.Equal(amount,w.Mana.CurLevel,"authority loss never guesses a refund or transition debit");
            Set(Archive(w),"invalid",false);w.Comp.ResolveEnchantments();Check.Equal(1f,w.Comp.maxMP,"observed authority loss stays unbound");
        }));
        yield return new("ReforgeResourceDiscipline.SavedProfileRequiresExplicitReconstruction",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Rank(w,5);Check.Equal(true,Bind(w),"first trusted enrollment");w.Comp.ResolveEnchantments();Load(f,w,Save(f,w));
            Check.Equal(false,Bind(w),"first-binding API cannot reinterpret a saved profile as a fresh rank transition");
            Check.Equal(true,Bind(w,true),"explicit reconstruction owns loaded profile");
        }));
        yield return new("ReforgeResourceDiscipline.NativeRecoveryInterval",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            foreach(var name in new[]{"TM_SyrriumSenseHD","TM_PomanaSenseHD"})
                if(DefDatabase<HediffDef>.GetNamedSilentFail(name)==null)DefDatabase<HediffDef>.Add(new HediffDef{defName=name,hediffClass=typeof(Hediff)});
            Set(w.Mana,"threshPercents",new List<float>());
            var previousSettings=TorannMagic.ModOptions.Settings.Instance;
            try {
                _=new TorannMagic.ModOptions.Settings(); // in-memory fixture defaults only; restored below
                Check.Equal(true,Bind(w),"bind");w.Comp.ResolveEnchantments();
                foreach(bool aura in new[]{false,true}) {
                    Set(w.Pawn,"mapIndexOrState",(sbyte)0);Rank(w,0);w.Comp.ResolveEnchantments();if(aura)w.Activate();
                    // World recovery avoids map-only plant/condition fixtures while executing the real player interval.
                    Set(w.Pawn,"mapIndexOrState",(sbyte)-1);w.Mana.CurLevel=.2f;w.Mana.NeedInterval();float gain=w.Mana.CurLevel-.2f;
                    Check.Equal(true,gain>0f,"actual native interval recovers mana");
                    Set(w.Pawn,"mapIndexOrState",(sbyte)0);Rank(w,5);w.Comp.ResolveEnchantments();
                    Set(w.Pawn,"mapIndexOrState",(sbyte)-1);w.Mana.CurLevel=.2f;w.Mana.NeedInterval();
                    Check.Equal(gain,w.Mana.CurLevel-.2f,"Discipline adds no hidden native recovery multiplier, aura="+aura);
                }
            } finally { TorannMagic.ModOptions.Settings.Instance=previousSettings; }
        }));
    }
}
