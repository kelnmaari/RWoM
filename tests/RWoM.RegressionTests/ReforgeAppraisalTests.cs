using System.Reflection;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeAppraisalTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string name)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+name),name);
    static object? Call(string type,string method,params object?[] args)=>T(type).GetMethod(method,F)!.Invoke(null,args);
    static object? Get(object value,string name)=>value.GetType().GetProperty(name,F)!.GetValue(value);
    static object Archive(Pawn pawn)=>Call("PawnCareerRepository","TryGet",pawn)!;
    static void Near(float expected,float actual,string message)=>Check.Equal(true,Math.Abs(expected-actual)<.0001f,$"{message}: {expected} vs {actual}");
    static float Premium(Pawn pawn)
    {
        var view=Check.NotNull(Call("FireMageAppraisal","Inspect",pawn),"actual permanent capability view");
        return (float)view.GetType().GetField("Premium",F)!.GetValue(view)!;
    }
    sealed class NativePriceScope:IDisposable
    {
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        readonly string id="reforge.appraisal."+Guid.NewGuid();
        readonly StatDef beauty;
        readonly LoadedLanguage oldLanguage=LanguageDatabase.activeLanguage,oldDefault=LanguageDatabase.defaultLanguage;
        internal readonly StatWorker_MarketValue Worker=new();
        internal NativePriceScope(Pawn pawn,string repository)
        {
            _=T("FireMageAppraisal");
            harmony=Activator.CreateInstance(ht,id)!;
            beauty=StatDefOf.PawnBeauty;
            try
            {
                var language=(LoadedLanguage)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(LoadedLanguage));
                language.folderName="English";
                FleshStatTests.Set(language,"dataIsLoaded",true);FleshStatTests.Set(language,"workerInt",new LanguageWorker_English());
                language.keyedReplacements=System.Xml.Linq.XDocument.Load(Path.Combine(repository,"Languages/English/Keyed/TM_Reforge.xml")).Root!.Elements()
                    .ToDictionary(x=>x.Name.LocalName,x=>new LoadedLanguage.KeyedReplacement{key=x.Name.LocalName,value=x.Value});
                foreach(var key in new[]{"StatsReport_BaseValue","StatsReport_CharacterQuality"})
                    language.keyedReplacements[key]=new LoadedLanguage.KeyedReplacement{key=key,value=key};
                LanguageDatabase.activeLanguage=LanguageDatabase.defaultLanguage=language;
                foreach(var pair in new[]{("GetValueUnfinalized","FireMageMarketValuePatch"),("GetExplanationUnfinalized","FireMageMarketValueExplanationPatch")})
                {
                    var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,T(pair.Item2).GetMethod("Postfix",F)!)!;
                    ht.GetMethod("Patch")!.Invoke(harmony,[typeof(StatWorker_MarketValue).GetMethod(pair.Item1)!,null,hm,null,null]);
                }
                StatDefOf.PawnBeauty=new StatDef{defName="PawnBeauty",defaultBaseValue=0f,workerClass=typeof(StatWorker),minValue=-100f,maxValue=100f};
                pawn.RaceProps.lifeStageAges=[new LifeStageAge{minAge=0f,def=new LifeStageDef{defName="AppraisalAdult",marketValueFactor=1f}}];
                FleshStatTests.Set(pawn.ageTracker,"cachedLifeStageIndex",0);
                var body=pawn.RaceProps.body;
                body.corePart=new BodyPartRecord{def=new BodyPartDef{defName="AppraisalCore",hitPoints=100},coverage=1f,coverageAbs=1f};
                body.AllParts.Add(body.corePart);
                Worker.InitSetStat(StatDefOf.MarketValue);
            }
            catch { Dispose();throw; }
        }
        public void Dispose(){StatDefOf.PawnBeauty=beauty;LanguageDatabase.activeLanguage=oldLanguage;LanguageDatabase.defaultLanguage=oldDefault;ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);}
    }
    sealed class FinalZeroPart:StatPart
    {
        public override void TransformValue(StatRequest req,ref float val)=>val=0f;
        public override string ExplanationPart(StatRequest req)=>"Fixture final body zero";
    }
    static bool Matches(object origin,object archive)=>(bool)origin.GetType().GetMethod("Matches",F)!.Invoke(origin,[archive])!;
    static object RoundTrip(RuntimeFixture fixture,object value,Action<XmlDocument>? mutate=null)
    {
        string path=Path.Combine(fixture.WorkingDirectory,"origin.xml");
        try { Scribe.saver.InitSaving(path,"origin");((IExposable)value).ExposeData();Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        if(mutate!=null){var xml=new XmlDocument();xml.Load(path);mutate(xml);xml.Save(path);}
        var loaded=Activator.CreateInstance(T("FireMageOrigin"))!;
        try { Scribe.loader.InitLoading(path);((IExposable)loaded).ExposeData();Scribe.loader.FinalizeLoading(); }
        finally { Scribe.ForceStop(); }
        return loaded;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeAppraisal.Origin.TransferPersistence",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            var archive=Archive(w.Pawn);
            var origin=Call("FireMageOrigin","CreateNpc",archive,"transfer-test-request")!;
            Check.Equal(false,(bool)Get(origin,"PlayerTransferAuthorized")!,"NPC starts untransferred");
            Check.Equal(true,(bool)origin.GetType().GetMethod("CommitPlayerTransfer",F)!.Invoke(origin,[archive])!,"one-way provenance commit");
            Check.Equal(false,(bool)origin.GetType().GetMethod("CommitPlayerTransfer",F)!.Invoke(origin,[archive])!,"no repeat transition");
            var saved=RoundTrip(f,origin);
            Check.Equal(true,(bool)Get(saved,"PlayerTransferAuthorized")!,"transfer permission survives Scribe");
            Check.Equal("transfer-test-request",(string)Get(saved,"RequestId")!,"original prepaid request retained");
            var legacy=RoundTrip(f,origin,xml=>{xml.SelectSingleNode("//schema")!.InnerText="1";var n=xml.SelectSingleNode("//playerTransfer")!;n.ParentNode!.RemoveChild(n);});
            Check.Equal(true,Matches(legacy,archive),"schema1 origin remains valid");
            Check.Equal(false,(bool)Get(legacy,"PlayerTransferAuthorized")!,"legacy NPC never receives transfer for free");
        }));
        yield return new("ReforgeAppraisal.Origin.CommittedArchiveLoss",f=>ReforgeGameplayFixture.Run(f,w=>{
            Check.Equal(true,w.Enroll(),"actual player origin attachment");
            var xml=new XmlDocument();xml.LoadXml((string)typeof(ReforgePawnTests).GetMethod("Save",F)!.Invoke(null,[f,w.Pawn])!);
            var origin=Check.NotNull(xml.SelectSingleNode("//careerOrigin"),"saved committed origin");origin.ParentNode!.RemoveChild(origin);
            typeof(ReforgePawnTests).GetMethod("Load",F)!.Invoke(null,[f,w.Pawn,xml.OuterXml]);
            Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"missing committed origin cannot become a fresh player career");
            Check.Equal(false,(bool)Call("FireMageGameplay","Initialize",w.Pawn)!,"production initialization cannot repair origin loss");
        }));
        yield return new("ReforgeAppraisal.Native.PermanentAndTemporary",f=>ReforgeGameplayFixture.Run(f,w=>{
            using var price=new NativePriceScope(w.Pawn,f.Repository);
            var req=StatRequest.For(w.Pawn);float baseline=price.Worker.GetValueUnfinalized(req);
            Check.Equal(true,w.Enroll(),"actual future-policy enrollment");
            Near(150f,price.Worker.GetValueUnfinalized(req)-baseline,"native pawn valuation includes L1 transferable baseline once");
            Check.Equal(true,price.Worker.GetExplanationUnfinalized(req,ToStringNumberSense.Absolute).Contains("+150"),"native explanation includes the same permanent premium");
            Near(150f,Premium(w.Pawn),"matching immutable capability view");
            w.Mana.CurLevel=0f;FleshStatTests.Set(w.Pawn.health,"healthState",PawnHealthState.Down);
            Near(150f,Premium(w.Pawn),"empty mana/downing do not change permanent premium");
            FleshStatTests.Set(w.Pawn.health,"healthState",PawnHealthState.Mobile);w.Mana.CurLevel=.5f;
            w.EarnDays(1);Check.Equal(true,(bool)Call("FireMageGameplay","Purchase",w.Pawn,"ResourceDiscipline")!,"actual paid rank");
            Near(180f,price.Worker.GetValueUnfinalized(req)-baseline,"permanent purchased rank adds30");
        }));
        yield return new("ReforgeAppraisal.Native.FinalModifiersAndEnemyOrigin",f=>ReforgeGameplayFixture.Run(f,w=>{
            using var price=new NativePriceScope(w.Pawn,f.Repository);Check.Equal(true,w.Enroll(),"actual enrollment");
            var req=StatRequest.For(w.Pawn);Check.Equal(true,price.Worker.GetValueUnfinalized(req)>150f,"positive prefinal native value");
            var stat=StatDefOf.MarketValue;var oldParts=stat.parts;
            try { stat.parts=[new FinalZeroPart{parentStat=stat}];Near(0f,price.Worker.GetValue(req),"native final zero stays after class premium"); }
            finally { stat.parts=oldParts; }
            // Explicit test-authored origin replacement models the pending NPC variant; gameplay has no such replacement API.
            var npc=Call("FireMageOrigin","CreateNpc",w.Archive,"appraisal-test-request")!;
            FleshStatTests.Set(w.Archive,"careerOrigin",npc);
            Check.Equal<object?>(null,Call("FireMageAppraisal","Inspect",w.Pawn),"player faction alone cannot appraise enemy-only grants");
        }));
        yield return new("ReforgeAppraisal.Origin.PlayerAndEnemyStayDistinct",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            var archive=Archive(w.Pawn);
            var player=Call("FireMageOrigin","CreatePlayer",archive)!;
            var npc=Call("FireMageOrigin","CreateNpc",archive,"scoped-request:1")!;
            Check.Equal(true,Matches(player,archive),"exact player origin");
            Check.Equal(true,Matches(npc,archive),"exact prepaid NPC origin");
            Check.Equal(true,(bool)Get(player,"PlayerTransferAuthorized")!,"actual player career retains permanent capabilities");
            Check.Equal(false,(bool)Get(npc,"PlayerTransferAuthorized")!,"being a player-faction fixture cannot price enemy authorization");
            w.Pawn.Faction.def.isPlayer=false;
            Check.Equal(true,(bool)Get(player,"PlayerTransferAuthorized")!,"temporary faction change cannot erase earned origin");
            Check.Equal(false,(bool)Get(npc,"PlayerTransferAuthorized")!,"enemy origin remains pending");
        }));
        yield return new("ReforgeAppraisal.Origin.PersistIdentityAndRefuseCorruption",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            var archive=Archive(w.Pawn);var npc=Call("FireMageOrigin","CreateNpc",archive,"scoped-request:2")!;
            var loaded=RoundTrip(f,npc);Check.Equal(true,Matches(loaded,archive),"saved request and exact lineage");
            Check.Equal(false,(bool)Get(loaded,"PlayerTransferAuthorized")!,"load grants no player transfer");
            var bad=RoundTrip(f,npc,xml=>xml.SelectSingleNode("/origin/kind")!.InnerText="player-earned-v1");
            Check.Equal(false,Matches(bad,archive),"changing only origin kind cannot bless an NPC request");
            var badIdentity=RoundTrip(f,npc,xml=>xml.SelectSingleNode("/origin/pawnId")!.InnerText="other-pawn");
            Check.Equal(false,Matches(badIdentity,archive),"same career cannot be attached to another pawn");
        }));
    }
}
