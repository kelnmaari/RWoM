using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class WeaponSpecializationDisplayTests
{
    private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("WeaponSpecializationDisplay.ClassicEquippedRifleUsesLiveRangeAndWarmup",ClassicEquippedRifle);
    }

    // Reverting the display projection must fail on real native StatDrawEntry values,
    // even when the separately tested live combat profile is correctly registered.
    private static void ClassicEquippedRifle(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        bool enabled=ClassProgressionFeature.Enabled;
        var priorGame=Current.Game;
        var priorLanguage=LanguageDatabase.activeLanguage;var priorDefault=LanguageDatabase.defaultLanguage;
        RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(StatCategoryDefOf));
        string[] statNames={"RangedWeapon_RangeMultiplier","RangedWeapon_WarmupMultiplier"};
        var stats=statNames.Select(n=>typeof(StatDefOf).GetField(n)!.GetValue(null)).ToArray();
        try
        {
            ClassProgressionFeature.Enabled=false;
            var language=(LoadedLanguage)RuntimeHelpers.GetUninitializedObject(typeof(LoadedLanguage));
            language.folderName="English";Set(language,"dataIsLoaded",true);Set(language,"workerInt",new LanguageWorker_English());
            language.keyedReplacements=new[]{"Stat_Thing_Weapon_RangedWarmupTime_Desc","StatsReport_BaseValue","LetterSecond","StatsReport_FinalValue","RangedWarmupTime","Stat_Thing_Weapon_BurstShotCount_Desc","Stat_Thing_Weapon_BurstShotFireRate_Desc","StoppingPowerExplanation","Stat_Thing_Weapon_Range_Desc","Range"}
                .ToDictionary(key=>key,key=>new LoadedLanguage.KeyedReplacement{key=key,value=key});
            LanguageDatabase.activeLanguage=LanguageDatabase.defaultLanguage=language;
            var game=(Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            Set(game,"tickManager",new TickManager());game.Scenario=new Scenario();Current.Game=game;
            foreach(string name in statNames) typeof(StatDefOf).GetField(name)!.SetValue(null,new StatDef{defName=name,label=name,defaultBaseValue=1,workerClass=typeof(StatWorker)});
            var (pawn,_,might)=PawnWithComps(false,true);
            pawn.story.traits.allTraits.Add(new Trait(TorannMagicDefOf.TM_SuperSoldier));
            pawn.equipment=new Pawn_EquipmentTracker(pawn);
            var baseline=new VerbProperties{verbClass=typeof(Verb_Shoot),isPrimary=true,range=37,warmupTime=1.7f,burstShotCount=3,ticksBetweenBurstShots=10};
            var def=(ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            def.defName="Gun_BoltActionRifle";def.label="rifle";def.category=ThingCategory.Item;def.equipmentType=EquipmentType.Primary;def.thingClass=typeof(ThingWithComps);
            def.statBases=new List<StatModifier>();Set(def,"verbs",new List<VerbProperties>{baseline});
            var weapon=new ThingWithComps{def=def};
            var equippable=new CompEquippable{parent=weapon};equippable.Initialize(new CompProperties{compClass=typeof(CompEquippable)});
            Set(weapon,"comps",new List<ThingComp>{equippable});
            var container=new ThingOwner<ThingWithComps>(pawn.equipment);Set(pawn.equipment,"equipment",container);
            container.InnerListForReading.Add(weapon);Set(weapon,"holdingOwner",container);
            foreach(var power in might.MightData.MightPowersSS) power.learned=power.abilityDef.defName=="TM_RifleSpec";
            var rifle=might.MightData.MightPowersSS.Single(p=>p.abilityDef.defName=="TM_RifleSpec");
            var skill=might.MightData.GetSkill_Power((TMAbilityDef)rifle.abilityDef);skill.level=15;
            using var hooks=new Hooks();
            var verb=equippable.PrimaryVerb;
            Near(48.1f,verb.verbProps.range,"fixture live rifle range is enhanced");
            Near(1.445f,verb.verbProps.warmupTime,"fixture live rifle warmup is enhanced");
            Check.Equal(4,verb.verbProps.burstShotCount,"fixture live rifle burst shot count is enhanced (3 -> 4)");
            StatDrawEntry Entry(int priority) => def.SpecialDisplayStats(StatRequest.For(weapon)).First(e=>e.DisplayPriorityWithinCategory==priority);
            var range=Entry(5390);var warmup=Entry(3555);
            var burstEntry=def.SpecialDisplayStats(StatRequest.For(weapon)).FirstOrDefault(e=>e.ValueString=="4");
            Check.NotNull(burstEntry,"native equipped rifle burst shot count uses enhanced verb (4)");
            Check.Equal(3,baseline.burstShotCount,"shared definition burst shot count unchanged");
            Check.Equal("48",range.ValueString,"native equipped rifle range uses enhanced verb before native F0 formatting");
            Check.Equal<string>(1.45f.ToString("0.##")+" "+"LetterSecond".Translate(),warmup.ValueString,"native equipped rifle warmup uses enhanced verb before native formatting");
            Check.Equal<string>("Range".Translate().CapitalizeFirst(),range.LabelCap,"native translated range label retained");
            Check.Equal(true,range.GetExplanationText(StatRequest.For(weapon)).Contains("StatsReport_FinalValue".Translate()+": 48"),"native range explanation uses enhanced value");
            Check.Equal("48",Entry(5390).ValueString,"repeated enumeration never compounds range");
            Near(37,baseline.range,"shared definition range unchanged");Near(1.7f,baseline.warmupTime,"shared definition warmup unchanged");
            skill.level=0;
            Check.Equal("37",Entry(5390).ValueString,"rank zero retains native baseline");
            skill.level=15;rifle.learned=false;
            Check.Equal("37",Entry(5390).ValueString,"unlearned owner gets no projection");
            rifle.learned=true;container.InnerListForReading.Remove(weapon);Set(weapon,"holdingOwner",null);
            Check.Equal("37",Entry(5390).ValueString,"dropped original gets no projection");
            container.InnerListForReading.Add(weapon);Set(weapon,"holdingOwner",container);
            weapon.def.defName="Gun_Autopistol";
            Check.Equal("37",Entry(5390).ValueString,"mismatched weapon school gets no projection");
            weapon.def.defName="Gun_BoltActionRifle";
            var secondary=new VerbProperties{verbClass=typeof(Verb_Shoot),isPrimary=false,range=12,warmupTime=3};
            def.Verbs.Insert(0,secondary);
            var live=equippable.AllVerbs;live.Insert(0,new Verb_Shoot{verbProps=secondary});
            Check.Equal("48",Entry(5390).ValueString,"multi-verb primary is matched by definition identity, not first verb");
            (live[0],live[1])=(live[1],live[0]);
            Check.Equal("37",Entry(5390).ValueString,"unmatched live primary never projects a different definition verb");
        }
        finally
        {
            ClassProgressionFeature.Enabled=enabled;Current.Game=priorGame;
            LanguageDatabase.activeLanguage=priorLanguage;LanguageDatabase.defaultLanguage=priorDefault;
            for(int i=0;i<statNames.Length;i++) typeof(StatDefOf).GetField(statNames[i])!.SetValue(null,stats[i]);
        }
    }

    private static void Near(float expected,float actual,string message) => Check.Equal(true,Math.Abs(expected-actual)<.0001f,message+" expected "+expected+", got "+actual);
    private sealed class Hooks : IDisposable
    {
        private readonly Type type=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        private readonly object harmony;
        private readonly string id="rwom.tests.weapons.display."+Guid.NewGuid();
        public Hooks()
        {
            harmony=Activator.CreateInstance(type,id)!;
            foreach(string name in new[]{"TorannMagic.ClassProgression.SuperSoldierWeaponVerbPatch","TorannMagic.SuperSoldierWeaponDisplayPatch"})
            {
                // Absence on the old candidate deliberately leaves native display
                // behavior intact, producing a behavioral RED rather than missing API.
                var patch=typeof(CompClassProgression).Assembly.GetType(name);
                if(patch==null) continue;
                var processor=type.GetMethod("CreateClassProcessor")!.Invoke(harmony,new object?[]{patch})!;
                processor.GetType().GetMethod("Patch")!.Invoke(processor,null);
            }
        }
        public void Dispose() => type.GetMethod("UnpatchAll")!.Invoke(harmony,new object?[]{id});
    }
}
