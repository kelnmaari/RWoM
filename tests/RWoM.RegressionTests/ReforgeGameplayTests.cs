using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeGameplayTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), name);
    static object? Call(string type, string name, params object?[] args) => Check.NotNull(T(type).GetMethod(name, F), type + "." + name).Invoke(null, args);
    static XmlNode Foundation(string mode)
    {
        var d = new XmlDocument();
        d.LoadXml("<game><TM_ReforgeProfile><schema>1</schema><mode>" + mode + "</mode><policy>foundation-classic-v1</policy></TM_ReforgeProfile></game>");
        return d.DocumentElement!;
    }
    static object Field(object instance, string name) => instance.GetType().GetField(name, F)!.GetValue(instance)!;
    sealed class StudyScope:IDisposable
    {
        readonly Type type=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;readonly string id="firemage.study."+Guid.NewGuid();
        internal StudyScope(){harmony=Activator.CreateInstance(type,id)!;var processor=type.GetMethod("CreateClassProcessor")!.Invoke(harmony,[T("FireMageLegacyStudyPatch")])!;processor.GetType().GetMethod("Patch")!.Invoke(processor,null);}
        public void Dispose()=>type.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);
    }
    static bool SkipMapInitializationBody()=>false;
    sealed class MapFinalizeScope:IDisposable
    {
        readonly Type type=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;readonly string id="firemage.map.lifecycle."+Guid.NewGuid();
        internal MapFinalizeScope()
        {
            harmony=Activator.CreateInstance(type,id)!;
            var hook=Activator.CreateInstance(type.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeGameplayTests).GetMethod(nameof(SkipMapInitializationBody),F)!)!;
            hook.GetType().GetField("priority")!.SetValue(hook,-1000);
            type.GetMethod("Patch")!.Invoke(harmony,[typeof(Map).GetMethod(nameof(Map.FinalizeInit))!,hook,null,null,null]);
            if(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.FireMageMapInitializedPatch") is {} production)
            {
                var processor=type.GetMethod("CreateClassProcessor")!.Invoke(harmony,[production])!;
                processor.GetType().GetMethod("Patch")!.Invoke(processor,null);
            }
            Console.WriteLine("HEADLESS SETUP: native Map.FinalizeInit geometry/render body omitted; actual lifecycle dispatch and production campaign/map authorization remain real.");
        }
        public void Dispose()=>type.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);
    }
    static Map AdditionalMap(int id)
    {
        var map=(Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));map.uniqueID=id;map.info=new MapInfo {Size=new(40,1,40)};
        map.cellIndices=new CellIndices(map);map.thingGrid=new ThingGrid(map);map.edificeGrid=new EdificeGrid(map);
        map.fogGrid=new FogGrid(map);map.roofGrid=new RoofGrid(map);map.coverGrid=new CoverGrid(map);map.gasGrid=new GasGrid(map);
        map.mapPawns=new MapPawns(map);map.weatherManager=(WeatherManager)RuntimeHelpers.GetUninitializedObject(typeof(WeatherManager));map.weatherManager.map=map;
        map.weatherManager.curWeather=map.weatherManager.lastWeather=new WeatherDef {defName="SecondMapClear",maxRangeCap=-1f,accuracyMultiplier=1f};
        FleshStatTests.Set(map,"components",new List<MapComponent>{(MapComponent)Activator.CreateInstance(T("FireMageCombatMap"),[map])!});
        ((IList<Map>)Current.Game.Maps).Add(map);return map;
    }
    static void ClaimProduction(ReforgeInnerFireSourceTests.World w)
    {
        var binding = Field(w.Archive, "binding");
        FleshStatTests.Set(binding, "registrationId", "TorannMagic.InnerFire.Gameplay");
        FleshStatTests.Set(binding, "providerId", "Reforge.InnerFire.Gameplay");
        FleshStatTests.Set(binding, "providerVersion", "1");
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeGameplay.CrossSuite.NativeScenarioAfterVisibility",f=>
        {
            var root=typeof(Current).GetField("rootInt",F)!;var beforeRoot=root.GetValue(null);
            var beforeGame=Current.Game;var beforeSettings=TorannMagic.ModOptions.Settings.Instance;
            try
            {
                // Reproduce the actual earlier suite's UI fixture, without repairing its
                // intentionally absent window stack or bypassing native stat finalization.
                GrimoireTests.Cases().Single(t=>t.Name=="Grimoire.Visibility.Fighter").Body(f);
                Check.NotNull(Find.UIRoot,"earlier visibility test leaves the native UI root present");
                ReforgeResourceDisciplineTests.Cases().Single(t=>t.Name=="ReforgeResourceDiscipline.Mastery.Completion").Body(f);
                ReforgeCrownTests.Cases().Single(t=>t.Name=="ReforgeCrown.NativeHoldAndCancel").Body(f);
                ReforgeResearchContributionTests.Cases().Single(t=>t.Name=="ReforgeResearchContribution.NativeAcceptedWorkAndNoManagerOnlyXp").Body(f);
                ReforgeReleaseGateTests.Cases().Single(t=>t.Name=="ReforgeReleaseGate.ActualNewCampaignAdmission").Body(f);
                ReforgeRaidGenerationTests.Cases().Single(t=>t.Name=="ReforgeRaidGeneration.NativePrepaidRoster").Body(f);
                ReforgeInnerFireSourceTests.Run(f,w=>
                {
                    var scenario=Current.Game.Scenario;
                    Check.Equal(true,scenario.AllParts.All(p=>p!=null&&p.Valid()),"required native scenario parts are present and valid");
                    scenario.Notify_PawnGenerated(w.Pawn,PawnGenerationContext.NonPlayer,false);
                    Check.Equal(1f,scenario.GetStatFactor(StatDefOf.PsychicSensitivity),"fixture scenario preserves neutral native stat factors");
                });
            }
            finally{root.SetValue(null,beforeRoot);Current.Game=beforeGame;TorannMagic.ModOptions.Settings.Instance=beforeSettings;}
        });
        yield return new("ReforgeGameplay.FutureReleasePolicy.FailedNpcAdmissionStaysRevoked",f=>ReforgeGameplayFixture.Run(f,w=>
        {
            Check.Equal(true,w.Enroll(),"actual production enrollment");
            var archive=w.Archive;var playerOrigin=ReforgeGameplayFixture.Get(archive,"CareerOrigin");
            var revoke=T("FireMageGameplay").GetMethod("RevokeNpcAdmission",F);
            Check.Equal(false,(bool?)revoke?.Invoke(null,[w.Pawn,"failed-request"])??false,"player-earned careers cannot be revoked by an unrelated NPC request");
            Check.Equal(true,(bool)ReforgeGameplayFixture.Get(playerOrigin,"PlayerTransferAuthorized"),"player-earned authorization is preserved");
            // This authors the same exact NPC provenance shape as the native handler; it
            // isolates persistent retirement and does not certify native generation.
            var origin=Call("FireMageOrigin","CreateNpc",archive,"failed-request")!;
            FleshStatTests.Set(archive,"careerOrigin",origin);
            archive.GetType().GetMethod("AttachNpcState",F)!.Invoke(archive,[Call("FireMageNpcState","Create",w.Pawn,archive,"failed-request")]);
            Check.Equal("Reforge",w.Owner,"the exact authored NPC career is live before failure");
            Check.Equal(true,(bool)origin.GetType().GetMethod("CommitPlayerTransfer",F)!.Invoke(origin,[archive])!,"preexisting transfer authorization is a meaningful revocation control");
            Check.Equal(false,(bool?)revoke?.Invoke(null,[w.Pawn,"other-request"])??false,"another request cannot revoke this career");
            Check.Equal(true,(bool)ReforgeGameplayFixture.Get(origin,"PlayerTransferAuthorized"),"wrong-request refusal preserves authorization");
            revoke?.Invoke(null,[w.Pawn,"failed-request"]);
            Check.Equal("Suspended",w.Owner,"an exact failed request immediately retires the retained career");
            Check.Equal(false,(bool)ReforgeGameplayFixture.Get(origin,"PlayerTransferAuthorized"),"failed admission revokes even earlier transfer authorization");
            Check.Equal(false,(bool)Call("FireMageNpc","Transfer",w.Pawn)!,"a retained pawn cannot regain the failed class through safe transfer");
            Check.Equal(true,(bool)Call("FireMageGameplay","BlocksClassic",w.Pawn)!,"retirement does not restore Classic authority");
            string xml=(string)typeof(ReforgePawnTests).GetMethod("Save",F)!.Invoke(null,[f,w.Pawn])!;
            typeof(ReforgePawnTests).GetMethod("Load",F)!.Invoke(null,[f,w.Pawn,xml]);
            Check.Equal(false,(bool)ReforgeGameplayFixture.Get(w.Archive,"IsValid"),"persistent exact-origin revocation survives native archive save/load");
            Check.Equal(false,(bool)Call("FireMageGameplay","Rebind",w.Pawn)!,"reload cannot reconstruct a revoked NPC career");
            Check.Equal(false,(bool)Call("FireMageNpc","Transfer",w.Pawn)!,"reload cannot restore player transfer");
            Check.Equal(true,(bool)Call("FireMageGameplay","BlocksClassic",w.Pawn)!,"saved revoked binding continues Classic suppression");
        }));

        yield return new("ReforgeGameplay.FutureReleasePolicy.SecondMapNativeRaidPaidHit",f=>ReforgeGameplayFixture.Run(f,w=>
        {
            Check.Equal(true,w.Enroll(),"enroll on the original map");var archive=w.Archive;
            var map=AdditionalMap(72);Check.Equal(1,map.Index,"native AddMap ordering preserves the original map at index0");
            using var lifecycle=new MapFinalizeScope();map.FinalizeInit();
            w.Pawn.Map.thingGrid.Deregister(w.Pawn);FleshStatTests.Set(w.Pawn,"mapIndexOrState",(sbyte)map.Index);map.thingGrid.Register(w.Pawn);
            Check.Equal(true,ReferenceEquals(archive,w.Archive),"travelling keeps the already-bound career; no reload or reenrollment");
            using(var native=new ReforgeCombatContributionTests.NativeRaid(w.Native))
            {
                var target=native.Fire(44*60000+1000);Check.Same(map,target.Map,"actual native raid roster arrives on the second map");
                var family=w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger,["InnerFire"])!;
                long before=(long)ReforgeGameplayFixture.Get(family,"LifetimeUnits");
                Check.Equal(true,(bool)Call("FireMageCommands","Execute",w.Pawn,"Core1",new LocalTargetInfo(target))!,"real paid native preparation on the new map");
                var bolt=w.FinishBolt();Check.Same(map,bolt.Map,"owned projectile uses its actual second-map spawn context");
                typeof(ReforgeFireboltTests).GetField("Actual",F)!.SetValue(null,7f);
                bolt.GetType().GetMethod("Impact",F,null,[typeof(Thing),typeof(bool)],null)!.Invoke(bolt,[target,false]);
                Check.Equal(before+3500L,(long)ReforgeGameplayFixture.Get(family,"LifetimeUnits"),"new-map native incident plus real paid hit credits the supported route without restart/rebind");
                FleshStatTests.Near(.85f,w.Mana.CurLevel,"one ordinary owned debit on the new map");
            }
            Call("CampaignBoundary","CaptureLoaded",Current.Game,Foundation("Reforge"),"Reforge");
            var unsupported=AdditionalMap(73);unsupported.FinalizeInit();
            var state=(MapComponent)((IList<MapComponent>)typeof(Map).GetField("components",F)!.GetValue(unsupported)!).Single();
            Check.Equal(false,(bool)ReforgeGameplayFixture.Get(state,"Ready"),"foundation policy never enables new-map combat provenance");
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.NativeStudyDispatchPreservesBook",f=>ReforgeGameplayFixture.Run(f,w=>
        {
            Check.Equal(true,w.Enroll(),"enroll");using var hooks=new StudyScope();
            var gifted=TorannMagicDefOf.TM_Gifted;var frost=TorannMagicDefOf.HeartOfFrost;
            var custom=TM_ClassUtility.CustomClasses;
            try
            {
                TM_ClassUtility.CustomClasses=new();
                TorannMagicDefOf.TM_Gifted=new RimWorld.TraitDef {defName="TM_Gifted",degreeDatas=[new RimWorld.TraitDegreeData {degree=0}]};
                TorannMagicDefOf.HeartOfFrost=new RimWorld.TraitDef {defName="HeartOfFrost",degreeDatas=[new RimWorld.TraitDegreeData {degree=0}]};
                w.Pawn.story.traits.allTraits.Add(new RimWorld.Trait(TorannMagicDefOf.TM_Gifted){pawn=w.Pawn});
                var map=w.Pawn.Map;
                map.reservationManager=new Verse.AI.ReservationManager(map);
                map.physicalInteractionReservationManager=new PhysicalInteractionReservationManager();
                map.designationManager=(DesignationManager)RuntimeHelpers.GetUninitializedObject(typeof(DesignationManager));
                FleshStatTests.Set(map.designationManager,"thingDesignations",new Dictionary<Thing,List<Designation>>());
                var def=(ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));def.defName="Torn_BookOfHeartOfFrost";def.category=ThingCategory.Item;def.stackLimit=1;def.destroyable=true;
                var book=new ThingWithComps {def=def,stackCount=1,thingIDNumber=782019};
                var study=new CompUseEffect_LearnMagic {parent=book};FleshStatTests.Set(book,"comps",new List<ThingComp>{study});
                study.DoEffect(w.Pawn);
                Check.Equal(false,book.Destroyed,"owned career refuses native book consumption before mutation");
                Check.Equal(false,w.Pawn.story.traits.HasTrait(TorannMagicDefOf.HeartOfFrost),"owned career refuses foreign class grant");
                Check.Equal(true,w.Pawn.story.traits.HasTrait(TorannMagicDefOf.TM_Gifted),"owned book refusal preserves existing traits");
                // Actual legacy absence load is the existing unclaimed control, not a success patch.
                var doc=new XmlDocument();doc.LoadXml("<pawn/>");var old=Scribe.loader.curXmlParent;
                try{Scribe.loader.curXmlParent=doc.DocumentElement;Scribe.mode=LoadSaveMode.LoadingVars;Call("PawnCareerRepository","Expose",w.Pawn);}finally{Scribe.mode=LoadSaveMode.Inactive;Scribe.loader.curXmlParent=old;}
                study.DoEffect(w.Pawn);
                Check.Equal(true,book.Destroyed,"unclaimed native book dispatch retains its actual consumption");
                Check.Equal(true,w.Pawn.story.traits.HasTrait(TorannMagicDefOf.HeartOfFrost),"unclaimed native book retains its actual class grant");
            }
            finally{TorannMagicDefOf.TM_Gifted=gifted;TorannMagicDefOf.HeartOfFrost=frost;TM_ClassUtility.CustomClasses=custom;}
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.MalformedSavedContributionSuspendsEffects",f=>ReforgeGameplayFixture.Run(f,w=>
        {
            Check.Equal(true,w.Enroll(),"enroll");
            FleshStatTests.Set(ReforgeGameplayFixture.Get(w.Archive,"ResearchContribution"),"sequence",-1L);
            Check.Equal(false,(bool)ReforgeGameplayFixture.Get(w.Archive,"IsValid"),"unrelated committed contribution slot is malformed");
            Check.Equal(false,(bool)Call("FireMageGameplay","EffectOwnerCurrent",w.Pawn,w.Archive)!,"direct effect authority requires the whole saved archive contract");
            object?[] capture=[w.Pawn,0f];
            Check.Equal(false,(bool)Call("FireMageEquipment","TryCapture",capture)!,"production equipment capture cannot bypass invalid committed data");
            Check.Equal(true,(bool)Call("FireMageGameplay","BlocksClassic",w.Pawn)!,"invalid committed data preserves one-owner Classic suppression");
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.ActualArchiveRebindAndCampaignMarker",f=>ReforgeGameplayFixture.Run(f,w=>
        {
            Check.Equal(true,w.Enroll(),"enroll");w.EarnDays(1);w.Mana.CurLevel=.5f;
            Check.Equal(true,(bool)Call("FireMageGameplay","Purchase",w.Pawn,"ResourceDiscipline")!,"one earned permanent upgrade");
            var before=w.Archive;string lineage=(string)ReforgeGameplayFixture.Get(before,"LineageId");
            string xml=(string)typeof(ReforgePawnTests).GetMethod("Save",F)!.Invoke(null,[f,w.Pawn])!;
            typeof(ReforgePawnTests).GetMethod("Load",F)!.Invoke(null,[f,w.Pawn,xml]);
            Check.Equal(false,ReferenceEquals(before,w.Archive),"load creates a saved archive instance rather than retaining runtime evidence");
            Check.Equal("Suspended",w.Owner,"saved production IDs do not reconstruct live authority");
            Check.Equal(true,(bool)Call("FireMageGameplay","Rebind",w.Pawn)!,"trusted rebind uses exact saved optional states");
            Check.Equal("Reforge",w.Owner,"saved production career restored after native reconstruction");
            Check.Equal(lineage,(string)ReforgeGameplayFixture.Get(w.Archive,"LineageId"),"stable earned lineage");
            FleshStatTests.Near(1.02f,w.Comp.maxMP,"native discipline is reconstructed once");
            Check.Equal(.5f,w.Mana.CurLevel,"resource reconstruction grants no mana");
            string path=Path.Combine(f.WorkingDirectory,"pilot-campaign.xml");
            try{Scribe.saver.InitSaving(path,"game");Call("CampaignBoundary","WriteCurrentMarker",Current.Game,"Reforge");Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
            var doc=new XmlDocument();doc.Load(path);
            Check.Equal("2",doc.SelectSingleNode("/game/TM_ReforgeProfile/schema")!.InnerText,"explicit new pilot policy schema");
            Check.Equal<object?>(null,Call("CampaignBoundary","Validate",doc.DocumentElement!,"Reforge"),"actual saved pilot descriptor passes future release policy");
            doc.SelectSingleNode("/game/TM_ReforgeProfile/providerVersion")!.InnerText="unknown";
            Check.Equal("TM_ReforgeUnsupported",(string)Call("CampaignBoundary","Validate",doc.DocumentElement!,"Reforge")!,"foreign saved provider contract refused before reconstruction");
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.ActualBodyMismatchSuspends",f=>ReforgeGameplayFixture.Run(f,w=>
        {
            Check.Equal(true,w.Enroll(),"enroll");
            w.Pawn.RaceProps.body=new BodyDef {defName="ForeignBody"};
            Check.Equal("Suspended",w.Owner,"a different actual body cannot use the frozen ordinary Human profile");
            Check.Equal(true,(bool)Call("FireMageGameplay","BlocksClassic",w.Pawn)!,"body mismatch does not gain Classic authority");
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.NativeBoltEquipmentAndCurrentOwner", f => ReforgeGameplayFixture.Run(f, w =>
        {
            Check.Equal(true, w.Enroll(), "enroll");
            var equipment = w.EquipBonus(.5f);
            Check.Equal(true, (bool)Call("FireMageTargeting", "NativeAllows", w.Pawn, new LocalTargetInfo(w.Target), 40f, false, true)!, "actual native targeting eligibility");
            Check.Equal(false, (bool)Call("FireMageCommands", "Execute", w.Pawn, "Core1", new LocalTargetInfo(w.Pawn))!, "actual manual self-target refused");
            Check.Equal(true, (bool)Call("FireMageCommands", "Execute", w.Pawn, "Core1", new LocalTargetInfo(w.Target))!, "actual manual rank-zero preparation");
            var first = w.FinishBolt();
            Check.Equal(15, first.DamageAmount, "legitimate equipped damage scales the paid rank-zero snapshot");
            Check.Equal(1f - .15f, w.Mana.CurLevel, "one owned native debit");
            equipment.arcaneDmg = .9f;
            Check.Equal(15, first.DamageAmount, "completed equipment snapshot stays immutable after launch");
            w.Native.W.Tick(Find.TickManager.TicksGame+240);
            w.Mana.CurLevel=1f;
            Check.Equal(true,(bool)Call("FireMageCommands","Execute",w.Pawn,"Core1",new LocalTargetInfo(w.Target))!,"newer ordinary cast starts after cooldown");
            var second=w.FinishBolt();
            Check.Equal(19,second.DamageAmount,"newer cast captures current equipment");
            Check.Equal(15,first.DamageAmount,"a newer completed receipt does not revoke an earlier in-flight packet");
            w.Pawn.story.traits.allTraits.Clear();
            Check.Equal(0, first.DamageAmount, "post-launch actual class loss immediately removes effect authority");
            Check.Equal(0,second.DamageAmount,"actual trait loss removes newer packet authority too");
            Check.Equal(true, (bool)Call("FireMageGameplay", "BlocksClassic", w.Pawn)!, "in-flight authority loss does not revive Classic");
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.ActualNativeDataOwnerMismatchSuspends",f=>ReforgeGameplayFixture.Run(f,w=>
        {
            Check.Equal(true,w.Enroll(),"enroll");
            var data=w.Comp.MagicData;
            int xp=data.MagicUserXP,level=data.MagicUserLevel,points=data.MagicAbilityPoints;
            FleshStatTests.Set(data,"magicPawn",null!);
            Check.Equal("Suspended",w.Owner,"native component data must identify this exact production pawn");
            w.Comp.MagicUserXP=xp+100;w.Comp.MagicUserLevel=level+1;
            Check.Equal(xp,data.MagicUserXP,"comp wrapper cannot award legacy XP through a malformed native data owner");
            Check.Equal(level,data.MagicUserLevel,"comp wrapper preserves archived Classic level");
            Check.Equal(points,data.MagicAbilityPoints,"comp wrapper preserves archived Classic points");
            Check.Equal(true,(bool)Call("FireMageGameplay","BlocksClassic",w.Pawn)!,"invalid native data never restores Classic authority");
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.ActualEnrollmentAndImmutablePurchase", f => ReforgeGameplayFixture.Run(f, w =>
        {
            Check.Equal(true, w.Enroll(), "actual new-game starting-pawn enrollment");
            Check.Equal("Reforge", w.Owner, "one live production provider");
            var family = w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger, ["InnerFire"])!;
            Check.Equal(1, (int)ReforgeGameplayFixture.Get(family, "Level"), "new enrollment starts at family level 1");
            Check.Equal(0L, (long)ReforgeGameplayFixture.Get(family, "LifetimeUnits"), "enrollment invents no earned XP");
            Check.Equal(true, (bool)ReforgeGameplayFixture.Get(ReforgeGameplayFixture.Get(w.Archive, "CareerOrigin"), "PlayerTransferAuthorized"), "explicit player origin");
            object?[] use = [w.Pawn, "Core1", null];
            Check.Equal(true, (bool)Call("FireMageCommands", "CanUse", use)!, "rank-zero innate Firebolt is operational");
            use = [w.Pawn, "Core2", null]; Check.Equal(false, (bool)Call("FireMageCommands", "CanUse", use)!, "Core2 is unavailable before level5");
            w.EarnDays(1); w.Mana.CurLevel = .5f;
            var oldView = Call("FireMageGameplayView", "Read", w.Pawn)!;
            long oldPoints = (long)ReforgeGameplayFixture.Get(oldView, "Points");
            Check.Equal(true, (bool)Call("FireMageGameplay", "Purchase", w.Pawn, "ResourceDiscipline")!, "purchase routes through earned ledger gates");
            FleshStatTests.Near(1.02f, w.Comp.maxMP, "purchase changes actual native capacity");
            Check.Equal(.5f, w.Mana.CurLevel, "purchase grants no free mana");
            Check.Equal(oldPoints, (long)ReforgeGameplayFixture.Get(oldView, "Points"), "old immutable view does not mutate after purchase");
            var current = Call("FireMageGameplayView", "Read", w.Pawn)!;
            Check.Equal(oldPoints - 1L, (long)ReforgeGameplayFixture.Get(current, "Points"), "new immutable view observes ledger purchase");
        }));
        yield return new("ReforgeGameplay.FutureReleasePolicy.ActualClassLossSuspendsWithoutClassicRevival", f => ReforgeGameplayFixture.Run(f, w =>
        {
            Check.Equal(true, w.Enroll(), "enroll");
            var trait = w.Pawn.story.traits.allTraits.Single();
            FleshStatTests.Set(w.Pawn.health, "healthState", PawnHealthState.Down);
            Check.Equal("Reforge", w.Owner, "downing does not remove permanent career ownership");
            FleshStatTests.Set(w.Pawn.health, "healthState", PawnHealthState.Mobile);
            w.Pawn.story.traits.allTraits.Clear();
            Check.Equal("Suspended", w.Owner, "actual trait loss is observed immediately by authority query");
            Check.Equal(true, (bool)Call("FireMageGameplay", "BlocksClassic", w.Pawn)!, "invalid enrolled ownership cannot revive Classic");
            w.Pawn.story.traits.allTraits.Add(trait);
            Check.Equal("Suspended", w.Owner, "restoring a selector does not silently reconstruct lost runtime authority");
        }));
        yield return new("ReforgeGameplay.ActualLegacyMutationAndGrantRepairAreSuppressed", f => ReforgeInnerFireSourceTests.Run(f, w =>
        {
            var data = w.Comp.MagicData;
            FleshStatTests.Set(data, "magicPawn", w.Pawn);
            data.MagicUserXP = 125; data.MagicUserLevel = 3; data.MagicAbilityPoints = 2;
            var preserved = (MagicPower)RuntimeHelpers.GetUninitializedObject(typeof(MagicPower)); preserved.learned = true; preserved.level = 2;
            data.magicPowerIF = [preserved];
            var oldPowers = data.MagicPowersIF.Select(x => (x, x.learned, x.level)).ToArray();
            ClaimProduction(w);
            data.MagicUserXP += 50; data.MagicUserLevel++; data.MagicAbilityPoints++;
            Check.Equal(125, data.MagicUserXP, "native Classic XP stays archived while the production claim is suspended");
            Check.Equal(3, data.MagicUserLevel, "native Classic level stays archived");
            Check.Equal(2, data.MagicAbilityPoints, "native Classic points stay archived");
            w.Comp.InitializeSpell(); w.Comp.ResolveMagicPowers(); w.Comp.ResolveFactionChange(); w.Comp.LevelUp(true);
            foreach (var old in oldPowers)
            { Check.Equal(old.learned, old.x.learned, "grant repair preserves serialized learned data"); Check.Equal(old.level, old.x.level, "grant repair preserves serialized ranks"); }
        }));
        yield return new("ReforgeGameplay.FoundationPolicySurvivesActualSaveBoundary", f =>
        {
            var game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            Call("CampaignBoundary", "CaptureLoaded", game, Foundation("Classic"), "Classic");
            string path = Path.Combine(f.WorkingDirectory, "foundation-resave.xml");
            Scribe.saver.InitSaving(path, "game");
            Call("CampaignBoundary", "WriteCurrentMarker", game, "Classic");
            Scribe.saver.FinalizeSaving();
            var doc = new XmlDocument(); doc.Load(path);
            Check.Equal("1", doc.SelectSingleNode("/game/TM_ReforgeProfile/schema")!.InnerText, "loaded foundation schema remains exact");
            Check.Equal("foundation-classic-v1", doc.SelectSingleNode("/game/TM_ReforgeProfile/policy")!.InnerText, "loaded foundation policy is never rewritten as gameplay");
            Check.Equal("foundation-classic-v1", (string)Call("CampaignBoundary", "PolicyFor", game)!, "actual game retains foundation policy");
        });
        yield return new("ReforgeGameplay.UnsupportedProcessRetainsFoundationPolicy", f =>
        {
            var config=T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;
            var mode=config.GetType().GetField("<ActiveMode>k__BackingField",F)!;var before=mode.GetValue(config);
            try
            {
                mode.SetValue(config,"Classic");
                var game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
                Call("CampaignBoundary", "BeginNewGame", game);
                Check.Equal("foundation-classic-v1", (string)Call("CampaignBoundary", "PolicyFor", game)!, "an unsupported actual process retains the foundation policy after release");
                object?[] available = [null];
                Check.Equal(false, (bool)Call("FireMageGameplay", "Available", available)!, "the actual Classic process refuses Reforge gameplay after release");
                Check.Equal(true, available[0] is string message && message.Length > 0, "unavailability has a visible reason");
            }
            finally{mode.SetValue(config,before);}
        });
        yield return new("ReforgeGameplay.KnownBindingWithoutLiveEntryIsSuspended", f =>
        {
            var registryType = T("CareerRegistry"); var registrationType = T("CareerRegistration"); var selectorType = T("CareerSelector");
            var readiness = Enum.Parse(T("CareerReadiness"), "Ready");
            var selector = Activator.CreateInstance(selectorType, ["Torann.ARimworldOfMagic", "InnerFire", 0])!;
            var selectors = Array.CreateInstance(selectorType, 1); selectors.SetValue(selector, 0);
            var registration = Activator.CreateInstance(registrationType, ["TorannMagic.InnerFire.Gameplay", "InnerFire", selectors,
                "Classic.Compatibility", "Reforge.InnerFire.Gameplay", "1", readiness, Array.Empty<string>()])!;
            var registrations = Array.CreateInstance(registrationType, 1); registrations.SetValue(registration, 0);
            var registry = Activator.CreateInstance(registryType, [registrations])!;
            var resolution = registryType.GetMethod("Resolve")!.Invoke(registry, ["Reforge", selectors])!;
            var pawnDef = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef)); pawnDef.defName = "GameplayBindingPawn";
            var pawn = new Pawn { thingIDNumber = 710042, def = pawnDef };
            var ledger = Activator.CreateInstance(T("ProgressionLedger"), ["gameplay.unbound.lineage"] )!;
            ledger.GetType().GetMethod("ActivateFamily")!.Invoke(ledger, ["InnerFire"]);
            var archive = Call("PawnCareerRepository", "Attach", pawn, ledger)!;
            archive.GetType().GetMethod("AttachBinding", F)!.Invoke(archive, [resolution]);
            var decision = Call("CareerAuthority", "Resolve", archive, registry, "Reforge", selectors)!;
            Check.Equal("Suspended", decision.GetType().GetProperty("Owner")!.GetValue(decision)!.ToString(), "saved ready/provider strings cannot manufacture production runtime authority");
        });
    }
}
