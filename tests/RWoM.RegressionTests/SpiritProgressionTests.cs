using System.Reflection;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using Verse.AI;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class SpiritProgressionTests
{
    static object Call(string name, params object[] args)
    {
        var type = typeof(SpiritRebirthState).Assembly.GetType("TorannMagic.ClassProgression.SpiritProgression");
        Check.Equal(true, type != null, "spirit progression service exists");
        return type!.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, args)!;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("SpiritHostActivities.DoctorBackstoryAndPhysicalRestriction", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(WorkTypeDefOf));
            Set(Current.Game, "questManager", new QuestManager());
            var defs = DefDatabase<WorkTypeDef>.AllDefsListForReading.ToArray();
            var previous = WorkTypeDefOf.Doctor;
            try
            {
                var doctor = new WorkTypeDef { defName = "HostedTestDoctor", workTags = WorkTags.Caring };
                DefDatabase<WorkTypeDef>.Add(doctor);
                WorkTypeDefOf.Doctor = doctor;
                var biography = new BackstoryDef { workDisables = WorkTags.Caring };
                f.Host.story.Adulthood = biography;
                using var patches = new FleshStatTests.ProductionPatches();
                patches.Add(typeof(SpiritRebirthState).Assembly.GetType("TorannMagic.SpiritHostMedicalWorkPatch")!);
                Check.Equal(true, f.Host.WorkTypeIsDisabled(doctor), "native self-tend checkbox rejects host biography");
                var link = f.Hold(f.Host, f.Original);
                Check.Equal(false, f.Host.WorkTypeIsDisabled(doctor), "held soul can doctor through host");
                f.Original.story.Adulthood = biography;
                Check.Equal(true, f.Host.WorkTypeIsDisabled(doctor), "soul's own restriction still applies");
                f.Original.story.Adulthood = null;
                var injury = new Hediff { pawn = f.Host, def = new HediffDef { stages = [new HediffStage { disabledWorkTags = WorkTags.Caring }] } };
                f.Host.health.hediffSet.hediffs.Add(injury);
                Check.Equal(true, f.Host.WorkTypeIsDisabled(doctor), "body's medical restriction still applies");
                f.Host.health.hediffSet.hediffs.Remove(injury);
                link.GetDirectlyHeldThings().Remove(f.Original);
                Check.Equal(true, f.Host.WorkTypeIsDisabled(doctor), "exit restores cached native restriction");
            }
            finally
            {
                WorkTypeDefOf.Doctor = previous;
                DefDatabase<WorkTypeDef>.Clear();
                foreach (var def in defs) DefDatabase<WorkTypeDef>.Add(def);
            }
        });
        yield return new("SpiritHostActivities.HostRecreationAndSoulMeditation", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            Set(Current.Game, "tickManager", new TickManager());
            var state = f.Begin();
            var reserve = new Need_Spirit(f.Original) { def = TorannMagicDefOf.TM_SpiritND, CurLevel = 40 };
            f.Original.needs.AllNeeds.Add(reserve);
            f.Hold(f.Host, f.Original);
            Check.Equal(true, SpiritRebirthStateTests.Invoke(state, "TryEnterHost", f.Original, f.Host), "hosted");
            f.Host.needs.AllNeeds.Add(new Need_Spirit(f.Host) { def = TorannMagicDefOf.TM_SpiritND });
            f.Magic.MagicData.magicPowerSkill_Custom = [new MagicPowerSkill { label = "TM_SpiritPossession_ver", level = 2 }];
            Set(f.Host.GetCompAbilityUserMagic(), "magicData", null);
            var old = DefDatabase<JoyKindDef>.AllDefsListForReading.ToArray();
            try
            {
                DefDatabase<JoyKindDef>.Clear();
                var kind = new JoyKindDef { defName = "Meditative" };
                var social = new JoyKindDef { defName = "Social" };
                DefDatabase<JoyKindDef>.Add(kind);
                DefDatabase<JoyKindDef>.Add(social);
                var joy = new Need_Joy(f.Host) { def = new NeedDef { defName = "Joy" }, CurLevel = .2f };
                f.Host.needs.AllNeeds.Add(joy);
                using var patches = new FleshStatTests.ProductionPatches();
                patches.Add(typeof(TorannMagicMod.JoyGainsSpirit_Patch));
                joy.GainJoy(.1f, social);
                Check.Equal(true, Math.Abs(joy.CurLevel - .3f) < .0001f, "social recreation fulfills body need");
                Check.Equal(40f, reserve.CurLevel, "ordinary recreation gives no meditation credit");
                joy.GainJoy(.1f, kind);
                Check.Equal(true, Math.Abs(joy.CurLevel - .4f) < .0001f, "meditation fulfills body recreation");
                Check.Equal(true, Math.Abs(reserve.CurLevel - 41.3f) < .0001f, "one meditation credit at soul rank");
                Check.Equal(true, typeof(CompAbilityUserMagic).GetField("magicData", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Host.GetCompAbilityUserMagic()) == null,
                    "no class data created for host");
            }
            finally
            {
                DefDatabase<JoyKindDef>.Clear();
                foreach (var def in old) DefDatabase<JoyKindDef>.Add(def);
            }
        });
        yield return new("SpiritHostActivities.ClassicGolemancerAndGrimoire", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            var link = f.Hold(f.Other, f.Original);
            var owner = typeof(SpiritRebirthState).Assembly.GetType("TorannMagic.SpiritHostActivities")!
                .GetMethod("GrimoireOwner", BindingFlags.Static | BindingFlags.NonPublic)!;
            var rune = f.Magic.MagicData.MagicPowersGolemancer.Single(p => p.TMabilityDefs.Contains(TorannMagicDefOf.TM_RuneCarving));
            rune.learned = true;
            var resolve = typeof(GolemancerLifecycle).GetMethod("RuneOwner", BindingFlags.Static | BindingFlags.NonPublic)!;
            Check.Same(f.Original, owner.Invoke(null, [f.Other]), "classless body can open soul grimoire");
            Check.Same(f.Magic, resolve.Invoke(null, [f.Other]), "soul owns rune skills, mana and XP");
            using var patches = new FleshStatTests.ProductionPatches();
            patches.Add(typeof(SpiritRebirthState).Assembly.GetType("TorannMagic.SpiritHostGrimoireTabPatch")!);
            f.Other.def.inspectorTabsResolved = [];
            Check.Equal(1, f.Other.GetInspectTabs().Count(t => t is ITab_HostedSpirit), "body exposes separate soul tab");
            Check.Equal(0, f.Other.def.inspectorTabsResolved.Count, "race definition untouched");
            link.GetDirectlyHeldThings().Remove(f.Original);
            Check.Equal(false, f.Other.GetInspectTabs().Any(t => t is ITab_HostedSpirit), "no class access after exit");
            Check.Equal(true, resolve.Invoke(null, [f.Other]) == null, "no rune or remaining soul access");
        });
        yield return new("SpiritProgression.NativeInspectTabRegistration", r =>
        {
            using var f=new SpiritRebirthStateTests.Fixture(r);
            f.Begin();Set(f.Magic,"isMagicUser",false);Set(f.Might,"isMightUser",false);
            f.Original.def.inspectorTabsResolved=new List<InspectTabBase>();
            using var patches=new FleshStatTests.ProductionPatches();
            patches.Add(typeof(SpiritRebirthState).Assembly.GetType("TorannMagic.ClassProgression.SpiritGrimoireTabPatch")!);
            Check.Equal(1,f.Original.GetInspectTabs().Count(t=>t is ITab_Pawn_Magic),"native inherited method returns spirit tab");
            Check.Equal(0,f.Original.def.inspectorTabsResolved.Count,"shared race tabs not mutated");
            f.Original.def.inspectorTabsResolved.Add(new ITab_Pawn_Magic());
            Check.Equal(1,f.Original.GetInspectTabs().Count(t=>t is ITab_Pawn_Magic),"existing tab not duplicated");
        });
        yield return new("SpiritProgression.HostedRecovery", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            Set(Current.Game,"tickManager",new TickManager());
            var state=f.Begin();
            var need=new Need_Spirit(f.Original){def=TorannMagicDefOf.TM_SpiritND,CurLevel=40};
            f.Original.needs.AllNeeds.Add(need);
            f.Hold(f.Host,f.Original);
            Check.Equal(true,SpiritRebirthStateTests.Invoke(state,"TryEnterHost",f.Original,f.Host),"real host custody");
            var energy=typeof(SpiritRebirthState).Assembly.GetType("TorannMagic.ClassProgression.SpiritRebirthEnergy")!;
            var recover=energy.GetMethod("RecoverHosted",BindingFlags.Static|BindingFlags.NonPublic);
            Check.Equal(true,recover!=null,"host recovery exists");
            recover!.Invoke(null,[f.Original]);
            Check.Equal(true,need.CurLevel>40 && need.CurLevel<41,"slow energy gain inside body");
            var display=new Need_Spirit(f.Host){def=TorannMagicDefOf.TM_SpiritND};
            f.Host.needs.AllNeeds.Add(display);
            Check.Equal(need.CurLevel,display.CurLevel,"host displays original energy");
            float saved=need.CurLevel;
            recover.Invoke(null,[f.Original]);
            Check.Equal(saved,need.CurLevel,"same interval cannot be credited twice");
            display.SetInitialLevel();display.NeedInterval();
            Check.Equal(saved,need.CurLevel,"host initialization and interval neither reset nor double-charge owner");
            need.CurLevel=need.MaxLevel;recover.Invoke(null,[f.Original]);
            Check.Equal(need.MaxLevel,need.CurLevel,"recovery caps at owner maximum");
        });
        yield return new("SpiritProgression.ClasslessAndDecay", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            var data = f.Magic.MagicData;
            Set(f.Magic, "isMagicUser", false);
            Check.Equal(false, Call("HasGrimoire", f.Original), "ordinary classless pawn unchanged");
            f.Begin();
            Check.Equal(true, Call("HasGrimoire", f.Original), "spirit grimoire independent of class membership");
            Check.Equal(false, f.Magic.IsMagicUser, "does not fabricate a mage class");
            var skill = new MagicPowerSkill { label = "TM_SpiritPossession_eff", level = 0 };
            data.magicPowerSkill_Custom = [skill];
            for(int rank=0;rank<=3;rank++)
            {
                skill.level=rank;
                Check.Equal(true, Math.Abs((float)Call("PassiveLossFactor",f.Original)-(1f-.15f*rank))<.00001f,"passive drain ranks");
            }
            skill.level=100;
            Check.Equal(true, Math.Abs((float)Call("PassiveLossFactor",f.Original)-.55f)<.00001f,"malformed rank cannot invert drain");
            Check.Equal(true, Math.Abs((float)Call("CostPerTick",1)*60000-48)<.001f,"rank one daily cost");
            Check.Equal(true, Math.Abs((float)Call("CostPerTick",3)*60000-24)<.001f,"rank three daily cost");
        });
        yield return new("SpiritProgression.Purchases", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            f.Begin();
            // This fixture has no native capacity definitions; refresh is tested in-game.
            Set(f.Original.health, "capacities", null);
            var data = f.Magic.MagicData;
            data.MagicAbilityPoints = 12;
            foreach (int branch in Enumerable.Range(0, 4))
            {
                for (int rank = 1; rank <= 3; rank++)
                {
                    Check.Equal(true, Call("Buy", f.Original, branch), "purchase valid rank");
                    Check.Equal(rank, Call("Rank", f.Original, branch), "rank stored on original");
                }
                Check.Equal(false, Call("Buy", f.Original, branch), "cap cannot spend points");
            }
            Check.Equal(0, data.MagicAbilityPoints, "exactly one point per rank");
            Check.Equal(false, Call("Buy", f.Other, 0), "ordinary pawn cannot purchase spirit work");
            Check.Equal(false, Call("Buy", f.Original, -1), "invalid index denied");
            Check.Equal(false, Call("Buy", f.Original, 15), "invalid index denied");
        });
        yield return new("SpiritProgression.EnergyCapacityUsesSeparateRank", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            f.Begin();
            var need = new Need_Spirit(f.Original) { def = TorannMagicDefOf.TM_SpiritND };
            f.Original.needs.AllNeeds.Add(need);
            var data = f.Magic.MagicData;
            float baseline = need.MaxLevel;
            var property = typeof(MagicData).GetProperty("SpiritEnergyCapacity", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var upgrade = (MagicPowerSkill)property.GetValue(data)!;
            Check.Equal(20, upgrade.levelMax, "twenty ranks");
            Check.Equal(0, upgrade.level, "old magic data starts at rank zero");
            need.CurLevel = baseline * .5f;
            data.MagicPowerSkill_global_spirit[0].level += 2;
            Check.Equal(baseline, need.MaxLevel, "mana upgrades do not affect spirit capacity");
            foreach (var pair in new[] { (1, 10f), (20, 200f), (21, 200f), (-1, 0f) })
            {
                upgrade.level = pair.Item1;
                Check.Equal(baseline + pair.Item2, need.MaxLevel, "capacity follows the bounded rank immediately");
                Check.Equal(baseline * .5f, need.CurLevel, "raising capacity does not create energy");
            }
        });
        yield return new("SpiritProgression.WorkGroupsAndEffectiveSkills", r =>
        {
            using var f = new SpiritRebirthStateTests.Fixture(r);
            f.Begin();
            Set(f.Original.health, "capacities", null);
            var data = f.Magic.MagicData; data.MagicAbilityPoints = 4;
            foreach (var pair in new[] { ("HaulToCell",0), ("Clean",0), ("CutPlant",1), ("Sow",1), ("Harvest",1), ("Mine",2), ("FinishFrame",3), ("Repair",3) })
                Check.Equal(pair.Item2, Call("Branch", new Job { def = new JobDef { defName = pair.Item1 } }), "explicit work family");
            Check.Equal(-1, Call("Branch", new Job { def = new JobDef { defName = "AttackMelee" } }), "combat never unlocked");
            var work = new WorkTypeDef { defName = "Tailoring" };
            var crafting = new Job { def = new JobDef { defName = "DoBill" }, workGiverDef = new WorkGiverDef { workType = work } };
            Check.Equal(8, Call("Branch", crafting), "crafting belongs to its work group");
            Check.Equal(0, Call("EffectiveLevel", 12, false, 0), "untrained skill is reduced by 20, floored at zero");
            Check.Equal(0, Call("EffectiveLevel", 12, false, 1), "first rank removes six points of penalty");
            Check.Equal(5, Call("EffectiveLevel", 12, false, 2), "second rank removes thirteen points of penalty");
            Check.Equal(12, Call("EffectiveLevel", 12, false, 3), "trained work uses the full skill");
            Check.Equal(12, Call("EffectiveLevel", 12, true, 0), "previously allowed work has no initial penalty");
            Check.Equal(true, Call("Buy", f.Original, 8), "new group can be purchased independently");
            Check.Equal(1, Call("Rank", f.Original, 8), "new group persists on the original");
            Check.Equal(0, Call("Rank", f.Original, 4), "purchasing crafting does not improve medicine");
        });
    }
}
