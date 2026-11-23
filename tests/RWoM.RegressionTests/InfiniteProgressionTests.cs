using System.Reflection;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class InfiniteProgressionTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ShadowProgression.ArcaneAndMartialScribingResolveOwnedTrack", f => {
            var (pawn, _, _) = PawnWithComps(false, false);
            var carrier = new CompClassProgression { parent = pawn };
            pawn.AllComps.Add(carrier);
            var method = typeof(ClassIdentity).GetMethod("HasShadowWritingDiscipline", BindingFlags.NonPublic | BindingFlags.Static);
            Check.Equal(true, method != null, "class tome writing resolves the persistent discipline");
            bool CanWrite(DisciplineDomain domain) => (bool)method!.Invoke(null, [pawn, domain])!;

            var career = new ClassProgressionState(Vocation.Mage);
            Set(carrier, "state", career);
            Check.Equal(false, CanWrite(DisciplineDomain.Magic), "an untrained mage cannot scribe Shadow");
            Check.Equal(true, career.TryAddFoundation("rwom.shadow", DisciplineDomain.Magic), "enroll arcane Shadow");
            Check.Equal(true, CanWrite(DisciplineDomain.Magic), "arcane Shadow can scribe the class tome");
            Check.Equal(false, CanWrite(DisciplineDomain.Might), "arcane Shadow alone cannot use the martial blank");

            career = new ClassProgressionState(Vocation.Warrior);
            Set(carrier, "state", career);
            Check.Equal(true, career.TryAddFoundation("rwom.shadowwalker", DisciplineDomain.Might), "enroll Shadow Walker");
            Check.Equal(true, CanWrite(DisciplineDomain.Might), "Shadow Walker can scribe the class tome");
            Check.Equal(false, CanWrite(DisciplineDomain.Magic), "martial Shadow Walker alone cannot use the arcane blank");
        });
        yield return new("InfiniteProgression.SharedBudgetCurveSpending", f => {
            var data = NewHybrid();
            Check.Equal(2500L, data.NextCost, "first price");
            Check.Equal(false, data.Observe(32, 100, 100, DisciplineDomain.Magic, 2400, false, false, "cast"), "paid without effect");
            Check.Equal(true, data.Observe(32, 100, 111, DisciplineDomain.Magic, 0, false, true, "cast"), "later useful impact");
            data.Observe(32, 100, 111, DisciplineDomain.Might, 2550, false, true, "cast");
            Check.Equal(1L, data.Level, "max budget for the hybrid");
            Check.Equal(50L, data.Experience, "other side only pays difference");
            Check.Equal(false, data.TrySpend(InfiniteAttribute.Focus), "no pure mage purchase");
            Check.Equal(true, data.TrySpend(InfiniteAttribute.MagicArt), "hybrid attribute purchased");
            Check.Equal(false, data.TrySpend(InfiniteAttribute.MagicArt), "point cannot be used twice");
            Check.Equal(2655L, data.NextCost, "price follows levels, not spending");
            Check.Equal(1L, data.Points(InfiniteAttribute.MagicArt), "rank");
            Check.Equal(67500L, Cost(100), "curve at 100");
            Check.Equal(0L, Cost(long.MaxValue), "overflow is never negative");
            Check.Equal(true, Math.Abs(InfiniteProgression.Bonus(InfiniteAttribute.MagicArt,50) - .1383773) < .00001, "logarithmic power");
            Check.Equal(0.04, InfiniteProgression.Bonus(InfiniteAttribute.Frugality,10), "saturating utility");
        });
        yield return new("InfiniteProgression.ScribeTwoSavesTrainingRhythm", f => {
            var data = NewHybrid();
            data.Credit(1, 10, 10, DisciplineDomain.Magic, 2500, false);
            data.TrySpend(InfiniteAttribute.Rhythm);
            data.Credit(2, 11, 11, DisciplineDomain.Magic, .75, false);
            data = RoundTrip(f, data, "infinite-first");
            data.Credit(2, 11, 12, DisciplineDomain.Magic, .75, false);
            data.Credit(3, 12, 12, DisciplineDomain.Magic, .25, false);
            Check.Equal(1L, data.Experience, "fraction survives load and duplicate");
            Check.Equal(true, data.ConsumeRhythm(DisciplineDomain.Might, 311) > 0, "remaining charge window after load");
            Check.Equal(0d, data.ConsumeRhythm(DisciplineDomain.Might, 311), "one charge");
            data.Credit(4, 20, 20, DisciplineDomain.Might, 900, true);
            data = RoundTrip(f, data, "infinite-second");
            data.Credit(5, 21, 21, DisciplineDomain.Might, 900, true);
            Check.Equal(532L, data.Experience, "one fifth of 2655 for the day, plus initial XP");
            data.Credit(6, 60000, 60000, DisciplineDomain.Might, 900, true);
            data.Credit(4, 20, 60021, DisciplineDomain.Might, 900, true);
            Check.Equal(1063L, data.Experience, "refresh training cap, never resurrect expired events");
        });
        yield return new("InfiniteProgression.RespecDayCancellationAndSingleRefund", f => {
            var data = NewHybrid();
            data.Credit(1, 0, 10, DisciplineDomain.Magic, 6000, false);
            data.TrySpend(InfiniteAttribute.MagicArt);
            bool Start(int tick) => (bool)typeof(InfiniteProgressionState).GetMethod("StartRespec",Hidden)!.Invoke(data,[tick,Vocation.WarriorMage])!;
            bool Finish(int tick, bool safe) => (bool)typeof(InfiniteProgressionState).GetMethod("FinishRespec",Hidden)!.Invoke(data,[tick,safe])!;
            Check.Equal(true, Start(30), "first request");
            Check.Equal(false, Start(31), "second request keeps original date");
            typeof(InfiniteProgressionState).GetMethod("CancelRespec",Hidden)!.Invoke(data,null);
            Check.Equal(1L, data.Points(InfiniteAttribute.MagicArt), "cancelling retains rank");
            Start(500);
            data = RoundTrip(f, data, "respec-pending");
            Check.Equal(false, Finish(60499, true), "full day");
            Check.Equal(false, Finish(60500, false), "hostility at completion");
            Check.Equal(true, Finish(60501, true), "once peace returns");
            Check.Equal(false, Finish(60502, true), "single refund");
            Check.Equal(2L, data.AvailablePoints, "earned points returned");
            Check.Equal(0L, data.Points(InfiniteAttribute.MagicArt), "rank cleared");
            Check.Equal(845L, data.Experience, "ordinary balance preserved");
        });
        yield return new("InfiniteProgression.NativeEditorRemovalSaveAndNewArchetype", f => {
            LoadBaseDefinitions(f);
            foreach (var ability in DefDatabase<TMAbilityDef>.AllDefsListForReading) {
                ability.abilityClass = typeof(AbilityUser.PawnAbility);
                ability.shouldInitialize = true;
            }
            var (pawn, mage, might) = PawnWithComps(false,false);
            TraitDef Role(Vocation role) {
                string name="TM_Vocation"+role;
                var found=DefDatabase<TraitDef>.GetNamedSilentFail(name);
                if(found!=null)return found;
                found=new TraitDef {defName=name,degreeDatas=[new TraitDegreeData()]};DefDatabase<TraitDef>.Add(found);return found;
            }
            void Edit(Action edit) {
                var before=EditorClassChange.Capture(pawn);
                edit();
                Check.Equal(true,EditorClassChange.Apply(pawn,before,out var error),"native editor change: "+error);
            }
            void FinishWanderer(Vocation role) {
                var state=ClassIdentity.Component(pawn).State;
                typeof(ClassProgressionState).GetMethod("ChooseWanderer",Hidden)!.Invoke(state,[role]);
                var path=state.Find("rwom.wanderer");
                path.RecordCompletedTrial("rwom.wanderer.expedition");
                Set(path,"stage",InitiationStage.Master);
                if(role==Vocation.Mage)mage.MagicData.MagicUserLevel=200;
                else might.MightData.MightUserLevel=200;
            }
            var mageTrait=new Trait(Role(Vocation.Mage));
            Edit(()=>pawn.story.traits.allTraits.Add(mageTrait)); FinishWanderer(Vocation.Mage);
            var account=InfiniteProgression.For(pawn);
            account.Credit(91,10,10,DisciplineDomain.Magic,2530,false);
            InfiniteProgression.TrySpend(pawn,InfiniteAttribute.MagicPower);
            Check.Equal(true,InfiniteProgression.Bonus(pawn,InfiniteAttribute.MagicPower)>0,"active owner receives strength");
            var biotech=typeof(ModsConfig).GetField("biotechActive",BindingFlags.Static|BindingFlags.NonPublic)!;
            bool wasActive=ModsConfig.BiotechActive;
            try {
                biotech.SetValue(null,true);
                mageTrait.suppressedByTrait=true;
                Check.Equal(true,InfiniteProgression.For(pawn)==null,"suppressed owner cannot earn");
                Check.Equal(0d,InfiniteProgression.Bonus(pawn,InfiniteAttribute.MagicPower),"suppressed owner has no bonus");
            } finally {
                mageTrait.suppressedByTrait=false;
                biotech.SetValue(null,wasActive);
            }
            Check.Equal(account,InfiniteProgression.For(pawn),"same owner resumes after trait suppression");
            var carrier=ClassIdentity.Component(pawn);
            Edit(()=>pawn.story.traits.allTraits.Remove(mageTrait));
            Check.Equal(true,carrier.State==null && InfiniteProgression.For(pawn)==null,"cleared career fully inactive");
            string save=Path.Combine(f.WorkingDirectory,"suspended-owner.xml");
            try { Scribe.saver.InitSaving(save,"regression");carrier.PostExposeData();Scribe.saver.FinalizeSaving(); }
            finally { Scribe.ForceStop(); }
            Check.Equal(true,File.ReadAllText(save).Contains("TM_infiniteProgression"),"archived account survives save in classic");
            Set(carrier,"Infinite",null);
            try { Scribe.loader.InitLoading(save);carrier.PostExposeData();Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            var fighter=new Trait(Role(Vocation.Warrior));
            Edit(()=>pawn.story.traits.allTraits.Add(fighter)); FinishWanderer(Vocation.Warrior);
            Check.Equal(true,InfiniteProgression.For(pawn)==null,"incompatible build cannot earn or spend");
            account=InfiniteProgression.Inspect(pawn);
            Check.Equal(1L,account.Points(InfiniteAttribute.MagicPower),"previous build still on original pawn");
            Check.Equal(30L,account.Experience,"previous XP still on original pawn");
            typeof(InfiniteProgressionState).GetMethod("StartRespec",Hidden)!.Invoke(account,[100,Vocation.Warrior]);
            typeof(InfiniteProgressionState).GetMethod("FinishRespec",Hidden)!.Invoke(account,[60100,true]);
            Check.Equal(true,InfiniteProgression.TrySpend(pawn,InfiniteAttribute.CombatPower),"reallocated to eligible warrior");
            Check.Equal(0L,account.AvailablePoints,"single budget after role switch");
            Check.Equal(0L,account.Points(InfiniteAttribute.MagicPower),"old build cleared exactly once");
        });
        yield return new("InfiniteProgression.AccessClassicShadowWandererHybrid", f => {
            var (pawn, mage, might) = PawnWithComps(true,true);
            Check.Equal(true, InfiniteProgression.For(pawn) == null, "classic stays closed");
            var comp = new CompClassProgression {parent=pawn};
            pawn.AllComps.Add(comp);
            comp.BeginNewProgression(Vocation.WarriorMage);
            typeof(ClassProgressionState).GetMethod("ChooseWanderer", Hidden)!.Invoke(comp.State, [Vocation.WarriorMage]);
            var path = comp.State.Find("rwom.wanderer");
            path.RecordCompletedTrial("rwom.wanderer.expedition");
            Set(path,"stage",InitiationStage.Master);
            mage.MagicData.MagicUserLevel=200;
            might.MightData.MightUserLevel=199;
            Check.Equal(true, InfiniteProgression.For(pawn) == null, "both side caps required");
            might.MightData.MightUserLevel=200;
            var data=InfiniteProgression.For(pawn);
            Check.Equal(0L, data.Experience, "no retroactive experience");
            Check.Equal(0L, data.AvailablePoints, "no retroactive points");
            var shadow = new DisciplineProgress();
            Set(shadow,"classId","rwom.shadow"); Set(shadow,"stage",InitiationStage.Adept);
            Check.Equal(false,Finished(shadow),"unproved shadow");
            shadow.RecordCompletedTrial("rwom.shadow.crossing");
            Check.Equal(true,Finished(shadow),"shadow final crossing");
        });
    }

    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static InfiniteProgressionState NewHybrid()
    {
        var state = new InfiniteProgressionState();
        Set(state, "vocation", Vocation.WarriorMage);
        return state;
    }

    private static bool Observe(this InfiniteProgressionState data, long id, int start, int now, DisciplineDomain domain,
        double xp, bool training, bool useful, string? family)
        => (bool)typeof(InfiniteProgressionState).GetMethod("Observe", Hidden)!.Invoke(data, [id,start,now,domain,xp,training,useful,family])!;

    private static bool Credit(this InfiniteProgressionState data, long id, int start, int now, DisciplineDomain domain,
        double xp, bool training) => data.Observe(id,start,now,domain,xp,training,true,null);

    private static long Cost(long level) => (long)typeof(InfiniteProgressionState).GetMethod("Cost",
        BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [level])!;

    private static bool Finished(DisciplineProgress path) => (bool)typeof(InfiniteProgression).GetMethod("Finished",
        BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [path])!;

    private static double ConsumeRhythm(this InfiniteProgressionState data, DisciplineDomain side, int now)
        => (double)typeof(InfiniteProgressionState).GetMethod("ConsumeRhythm", Hidden)!.Invoke(data, [side,now])!;

    private static InfiniteProgressionState RoundTrip(RuntimeFixture f, InfiniteProgressionState data, string name)
    {
        string path = Path.Combine(f.WorkingDirectory, name + ".xml");
        try { Scribe.saver.InitSaving(path,"regression"); Scribe_Deep.Look(ref data, "data"); Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        InfiniteProgressionState loaded = null!;
        try { Scribe.loader.InitLoading(path); Scribe_Deep.Look(ref loaded, "data"); Scribe.loader.FinalizeLoading(); }
        finally { Scribe.ForceStop(); }
        RuntimeLog.AssertClean();
        return loaded;
    }
}
