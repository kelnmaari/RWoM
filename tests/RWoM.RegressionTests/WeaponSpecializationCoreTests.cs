using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class WeaponSpecializationCoreTests
{
    private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    private static readonly string[] Schools={"TM_PistolSpec","TM_RifleSpec","TM_ShotgunSpec"};
    private static readonly string[] StatNames={"RangedWeapon_DamageMultiplier","RangedWeapon_Cooldown","AccuracyTouch","AccuracyShort","AccuracyMedium","AccuracyLong"};
    private static int category;

    public static IEnumerable<TestCase> Cases()
    {
        yield return Case("AutoPreservesExactNamesXmlAndLiteralWildcard",AutoMatching);
        yield return Case("ExplicitCategoryIsExclusiveAndDisabledVetoesXml",OverrideMatching);
        yield return Case("InvalidAndTemporaryEquipmentCannotOptIn",InvalidEquipment);
        yield return Case("SparseVerbsMatchWithoutBypassingEligibility",SparseVerbs);
        yield return Case("LegacyAutoKeepsContainerBypassButExplicitWins",LegacyCategories);
        yield return Case("MaximumComesFromActualPowerSkill",Maximum);
        yield return Case("InvalidSchoolAndRankBoundsAreNeutralAndClamped",Bounds);
        yield return Case("ClassicCachedVerbRefreshesWithoutCompounding",f=>EquippedTransitions(f,false));
        yield return Case("BetaCachedVerbKeepsSelectedAndLearnedSchoolGates",f=>EquippedTransitions(f,true));
        yield return Case("StartupClassicRegistersLiveProfileWithoutBetaCombat",f=>StartupClassicProfile(f));
        yield return Case("ClassicCooldownCacheTracksEquipmentAndProfileChanges",f=>StartupClassicProfile(f,true));
        yield return Case("CombatExtendedBurstUsesCurrentSpecialization",CombatExtendedBurst);
        // Hand-derived from the existing live profile; neither expected stats nor
        // rounded verb fields are calculated by the API under test.
        foreach(var row in new[]{
            new Formula("Pistol",0,new float[]{1,1,1,1,1,1},30,2,10,20),
            new Formula("Pistol",4,new float[]{1.12f,.9f,1,1.06f,1.02f,1},31.2f,1.8f,11,18),
            new Formula("Pistol",15,new float[]{1.45f,.625f,1,1.225f,1.075f,1},34.5f,1.25f,13,11),
            new Formula("Rifle",0,new float[]{1,1,1,1,1,1},30,2,10,20),
            new Formula("Rifle",4,new float[]{1.08f,.96f,1,1.04f,1.04f,1.04f},32.4f,1.92f,11,18),
            new Formula("Rifle",15,new float[]{1.3f,.85f,1,1.15f,1.15f,1.15f},39,1.7f,14,14),
            new Formula("Shotgun",0,new float[]{1,1,1,1,1,1},30,2,10,20),
            new Formula("Shotgun",4,new float[]{1.08f,.88f,1.04f,1.06f,1.02f,1},31.2f,1.76f,10,18),
            new Formula("Shotgun",15,new float[]{1.3f,.55f,1.15f,1.225f,1.075f,1},34.5f,1.1f,10,14)
        })
        {
            var expected=row;
            yield return Case("Formula."+row.School+".Power"+row.Rank,f=>Formulas(expected));
        }
    }

    private static TestCase Case(string name,Action<RuntimeFixture> body) => new("WeaponSpecializationCore."+name,f=>
    {
        // Every filtered case initializes its own definitions, stat identities,
        // categories and legacy caches; no dependency on a preceding test case.
        using var scope=new Scope(f);
        body(f);
    });

    private static void CombatExtendedBurst(RuntimeFixture f)
    {
        var integrations = Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!);
        var bridge = Check.NotNull(integrations.GetType("TorannMagic.Integrations.CombatExtendedWeaponSpecialization"),
            "Combat Extended weapon stat adapter is missing");
        var adjust = Check.NotNull(bridge.GetMethod("AdjustBurstCount", Flags), "burst stat adapter is missing");
        var interval = Check.NotNull(bridge.GetMethod("AdjustBurstInterval", Flags), "burst interval adapter is missing");
        var entry = Soldier(false);
        entry.Weapon.def.defName = "Gun_TestRifle";
        var rifle = entry.Might.MightData.MightPowersSS.Single(p => p.abilityDef?.defName == Schools[1]);
        entry.Might.MightData.GetSkill_Power((TMAbilityDef)rifle.abilityDef!).level = 15;

        float Adjust(float value) => (float)adjust.Invoke(null, new object[] { entry.Weapon, value })!;
        float Interval(float value) => (float)interval.Invoke(null, new object[] { entry.Weapon, value })!;
        Near(5, Adjust(3.5f), "Combat Extended burst uses the post-attachment value and the learned rank");
        Near(0, Adjust(0), "zero must retain Combat Extended's verb fallback");
        Near(1, Adjust(1), "a single-shot value remains single-shot");
        Near(14, Interval(20), "rifle rank changes the interval between rounds in the burst");
        Near(0, Interval(0), "zero interval must retain Combat Extended's verb fallback");
        Near(1, Interval(1), "a positive interval remains at least one tick");
        rifle.learned = false;
        Near(3.5f, Adjust(3.5f), "unlearning must clear the bonus immediately");
        Near(20, Interval(20), "unlearning clears the interval bonus immediately");
        entry.Weapon.def.defName = "Gun_TestShotgun";
        Near(3.5f, Adjust(3.5f), "shotgun specialization has no burst count bonus, including no rounding");
    }
    private static Type Api() => Check.NotNull(typeof(CompClassProgression).Assembly.GetType("TorannMagic.ClassProgression.SuperSoldierWeapons"),
        "Content must expose the shared SuperSoldierWeapons API");
    private static object? Call(string method,params object?[] args) => Check.NotNull(Api().GetMethod(method,BindingFlags.Public|BindingFlags.Static),"public Content API "+method).Invoke(null,args);
    private static Type Production(string name) => typeof(CompClassProgression).Assembly.GetType("TorannMagic.ClassProgression."+name,true)!;
    private static object? Profile(string method,params object?[] args) => Production("SuperSoldierWeaponProfile").GetMethod(method,Flags)!.Invoke(null,args);
    private static bool Matches(ThingDef? weapon,string? school) => (bool)Call("Matches",weapon,school)!;
    private static StatDef Stat(int index) => (StatDef)typeof(StatDefOf).GetField(StatNames[index])!.GetValue(null)!;
    private static void Near(float expected,float actual,string reason) => Check.Equal(true,Math.Abs(expected-actual)<.0001f,reason+" expected "+expected+", got "+actual);
    private static VerbProperties Baseline() => new(){verbClass=typeof(Verb_Shoot),range=30,warmupTime=2,burstShotCount=10,ticksBetweenBurstShots=20,minRange=3};
    private static ThingDef Weapon(string name,bool ranged=true)
    {
        var def=(ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        def.defName=name;def.category=ThingCategory.Item;def.equipmentType=EquipmentType.Primary;def.thingClass=typeof(ThingWithComps);
        Set(def,"verbs",ranged?new List<VerbProperties>{Baseline()}:new List<VerbProperties>());
        return def;
    }
    private static WeaponCategoryList List(int index) => DefDatabase<WeaponCategoryList>.GetNamed(new[]{"TM_Category_Pistols","TM_Category_Rifles","TM_Category_Shotguns"}[index]);

    private static void AutoMatching(RuntimeFixture f)
    {
        var def=Weapon("Gun_Autopistol");
        Check.Equal("Auto",Call("CategoryOverride",def)!.ToString(),"without Integrations Content has no overrides");
        foreach(var row in new[]{("Gun_Autopistol",0),("Gun_Revolver",0),("Gun_SMG",0),("Gun_AssaultRifle",1),("Gun_LMG",1),("Gun_PumpShotgun",2)})
        {
            def.defName=row.Item1;
            for(int i=0;i<3;i++) Check.Equal(i==row.Item2,Matches(def,Schools[i]),"default name classification "+row.Item1+"/"+Schools[i]);
        }
        foreach(string name in new[]{"Gun_SniperRifle","Gun_smg","Gun_lmg","Gun_Launcher"})
        {
            def.defName=name;
            foreach(string school in Schools) Check.Equal(false,Matches(def,school),"preserve exact legacy name semantics "+name);
        }
        def.defName="ModdedLauncher";
        List(0).weaponDefNames.Add("ModdedLauncher");
        Check.Equal(true,Matches(def,Schools[0]),"exact XML entry opts in nonstandard names");
        def.defName="moddedlauncher";
        Check.Equal(false,Matches(def,Schools[0]),"XML defName matching remains ordinal exact");
        List(1).weaponDefNames.Add("*");
        Check.Equal(true,Matches(def,Schools[1]),"literal XML wildcard still opts in any ordinary ranged weapon");
        List(2).weaponDefNames.Add("Modded*");def.defName="ModdedLauncher";
        Check.Equal(false,Matches(def,Schools[2]),"embedded star is not a glob");
        def.defName="Gun_SniperRifle";
        Check.Equal(true,Matches(def,Schools[1]),"XML wildcard retains precedence over sniper name exclusion");
    }

    private static void OverrideMatching(RuntimeFixture f)
    {
        var def=Weapon("PistolRifleShotgun");
        foreach(int i in Enumerable.Range(0,3)) List(i).weaponDefNames.Add("*");
        using var hooks=new Hooks(true);
        for(int selected=2;selected<=4;selected++)
        {
            category=selected;
            for(int i=0;i<3;i++) Check.Equal(i==selected-2,Matches(def,Schools[i]),"explicit category excludes names and all wildcard lists");
        }
        category=1;
        foreach(string school in Schools) Check.Equal(false,Matches(def,school),"Disabled vetoes matching names and XML");
        category=0;
        foreach(string school in Schools) Check.Equal(true,Matches(def,school),"Auto restores original nonexclusive wildcard matching");
    }

    private static void InvalidEquipment(RuntimeFixture f)
    {
        using var hooks=new Hooks(true);category=2;List(0).weaponDefNames.Add("*");
        var melee=Weapon("PistolMelee",false);
        var proxy=Weapon("TM_PistolSpec_Base0");
        var techno=Weapon("TM_TechnoWeapon_Base0");
        var renamedTechno=Weapon("PistolRenamedCopy");renamedTechno.thingClass=typeof(Thing_TechnoWeaponCopy);
        var componentTechno=Weapon("PistolComponentCopy");componentTechno.comps=new List<CompProperties>{new CompProperties_TechnoWeaponCopy()};
        var invalid=Weapon("PistolNotEquipment");invalid.equipmentType=EquipmentType.None;
        foreach(var def in new ThingDef?[]{null,melee,proxy,techno,renamedTechno,componentTechno,invalid})
            Check.Equal(false,Matches(def,Schools[0]),"override cannot turn invalid/internal equipment into an ordinary weapon");
        Check.Equal(false,Matches(Weapon("Pistol"),null),"missing school is neutral");
        Check.Equal(false,Matches(Weapon("Pistol"),"not-a-school"),"unknown school is neutral");
    }

    private static void SparseVerbs(RuntimeFixture f)
    {
        var def=Weapon("Gun_SparseRifle");
        Set(def,"verbs",new List<VerbProperties>{null!,Baseline()});
        Check.Equal(true,Matches(def,Schools[1]),"sparse catalog weapon retains its valid ranged classification without throwing");
        Check.Equal(false,Matches(def,Schools[0]),"sparse weapon does not gain another school by default");
        using var hooks=new Hooks(true);category=2;
        Check.Equal(true,Matches(def,Schools[0]),"explicit category works with a valid ranged entry after a null");
        Check.Equal(false,Matches(def,Schools[1]),"sparse ranged override stays exclusive");
        def.equipmentType=EquipmentType.None;
        Check.Equal(false,Matches(def,Schools[0]),"override cannot bypass primary equipment requirement");
        def.equipmentType=EquipmentType.Primary;
        Set(def,"verbs",new List<VerbProperties>{null!,new(){verbClass=typeof(Verb_MeleeAttackDamage)}});
        Check.Equal(false,Matches(def,Schools[0]),"null plus melee is not a ranged weapon even with an override");
        Set(def,"verbs",new List<VerbProperties>{null!});
        Check.Equal(false,Matches(def,Schools[0]),"all-null verb list cannot opt in by override");
        Set(def,"verbs",new List<VerbProperties>{null!,Baseline()});category=1;
        Check.Equal(false,Matches(def,Schools[1]),"Disabled still vetoes sparse weapons");
        category=0;
        var entry=Soldier(false);entry.Weapon.def=def;
        foreach(var power in entry.Might.MightData.MightPowersSS) power.learned=power.abilityDef.defName==Schools[1];
        object?[] args={entry.Weapon,null,null};
        Check.Equal(true,(bool)Profile("TryGet",args)!,"equipped sparse weapon uses the same safe ranged classification");
        Check.Equal(Schools[1],args[1],"live sparse profile retains actual learned school");
    }

    private static void LegacyCategories(RuntimeFixture f)
    {
        Api();var entry=Soldier(false);entry.Weapon.def.defName="UnknownLauncher";
        // Legacy copies can have any primary name and use the original stash as
        // their classification shortcut. Auto must not rewrite that behavior.
        entry.Might.equipmentContainer.InnerListForReading.Add(new ThingWithComps{def=Weapon("StashedOriginal")});
        using var hooks=new Hooks(true);
        bool[] Read() => new[]{TM_Calc.IsUsingPistol(entry.Pawn),TM_Calc.IsUsingRifle(entry.Pawn),TM_Calc.IsUsingShotgun(entry.Pawn)};
        Check.Equal("True,True,True",string.Join(",",Read()),"Auto preserves legacy container shortcut");
        category=3;Check.Equal("False,True,False",string.Join(",",Read()),"explicit Rifle wins even with legacy stash");
        category=1;Check.Equal("False,False,False",string.Join(",",Read()),"Disabled wins even with legacy stash");
        entry.Might.specWpnRegNum=7;
        Check.Equal(false,(bool)Profile("ReadyWeapon",entry.Pawn)!,"Disabled cannot be bypassed by an old specialization registry slot");
        category=0;Check.Equal("True,True,True",string.Join(",",Read()),"Auto restores legacy shortcut after override removal");
    }

    private static void Maximum(RuntimeFixture f)
    {
        foreach(string school in Schools)
        {
            var actualSkill=new MightPowerSkill(school+"_pwr","");
            Check.Equal(actualSkill.levelMax,(int)Call("MaxPowerRank",school)!,"preview maximum derives actual Power skill definition");
            Check.Equal(15,(int)Call("MaxPowerRank",school)!,"current specialization maximum is fifteen, not a three-rank ability tier");
        }
        Check.Equal(0,(int)Call("MaxPowerRank","TM_CQC")!,"unrelated skill has no specialization rank range");
        Check.Equal(0,(int)Call("MaxPowerRank",new object?[]{null})!,"null school has no rank range");
    }

    private sealed record Formula(string School,int Rank,float[] Stats,float Range,float Warmup,int Burst,int Interval);
    private static void Formulas(Formula row)
    {
        string school="TM_"+row.School+"Spec";
        var baseline=Baseline();baseline.defaultProjectile=Weapon("SharedProjectile");
        for(int i=0;i<6;i++) Near(row.Stats[i],(float)Call("StatFactor",school,row.Rank,Stat(i))!,"authoritative "+school+"/"+StatNames[i]);
        Near(1,(float)Call("StatFactor",school,row.Rank,new StatDef{defName="Unrelated"})!,"unrelated stats unchanged");
        var enhanced=(VerbProperties)Call("Enhance",baseline,school,row.Rank)!;
        Check.Equal(false,ReferenceEquals(baseline,enhanced),"enhancement always returns a clone");
        Near(row.Range,enhanced.range,"range formula");Near(row.Warmup,enhanced.warmupTime,"warmup formula");
        Check.Equal(row.Burst,enhanced.burstShotCount,"burst rounds to nearest even");Check.Equal(row.Interval,enhanced.ticksBetweenBurstShots,"interval rounds like live profile");
        Check.Same(baseline.defaultProjectile,enhanced.defaultProjectile,"clone is shallow and preserves projectile identity");
        Near(3,enhanced.minRange,"unmodified fields retained");
        Near(30,baseline.range,"baseline range immutable");Near(2,baseline.warmupTime,"baseline warmup immutable");
        Check.Equal(10,baseline.burstShotCount,"baseline burst immutable");Check.Equal(20,baseline.ticksBetweenBurstShots,"baseline interval immutable");
    }

    private static void Bounds(RuntimeFixture f)
    {
        foreach(string school in Schools)
        {
            Near(1,(float)Call("StatFactor",school,-1,Stat(0))!,"negative rank clamps to zero");
            Near(school==Schools[0]?1.45f:1.3f,(float)Call("StatFactor",school,int.MaxValue,Stat(0))!,"excess rank clamps to actual maximum");
            var low=(VerbProperties)Call("Enhance",Baseline(),school,-1)!;
            var high=(VerbProperties)Call("Enhance",Baseline(),school,int.MaxValue)!;
            Near(30,low.range,"negative verb rank neutral");Near(school==Schools[1]?39:34.5f,high.range,"verb rank clamps to skill maximum");
        }
        foreach(string? school in new string?[]{null,"TM_CQC","TM_typoSpec"})
        {
            for(int i=0;i<6;i++) Near(1,(float)Call("StatFactor",school,4,Stat(i))!,"invalid school cannot silently use Shotgun constants");
            var result=(VerbProperties)Call("Enhance",Baseline(),school,4)!;
            Near(30,result.range,"invalid school range neutral");Near(2,result.warmupTime,"invalid school warmup neutral");
            Check.Equal(10,result.burstShotCount,"invalid school burst neutral");Check.Equal(20,result.ticksBetweenBurstShots,"invalid school interval neutral");
        }
        Near(1,(float)Call("StatFactor",Schools[0],4,null)!,"null stat neutral");
        Check.Same(null!,Call("Enhance",null,Schools[0],4),"missing verb is handled without mutation or exception");
    }

    private sealed record Equipped(Pawn Pawn,CompAbilityUserMight Might,ThingWithComps Weapon,CompEquippable Equippable,object? Training);
    private static Equipped Soldier(bool beta)
    {
        ClassProgressionFeature.Enabled=beta;
        var (pawn,_,might)=PawnWithComps(false,true);
        pawn.story.traits.allTraits.Add(new Trait(TorannMagicDefOf.TM_SuperSoldier));
        pawn.equipment=new Pawn_EquipmentTracker(pawn);
        var weapon=new ThingWithComps{def=Weapon("Gun_Autopistol")};
        var equippable=new CompEquippable{parent=weapon};equippable.Initialize(new CompProperties{compClass=typeof(CompEquippable)});
        Set(weapon,"comps",new List<ThingComp>{equippable});
        var container=new ThingOwner<ThingWithComps>(pawn.equipment);
        Set(pawn.equipment,"equipment",container);container.InnerListForReading.Add(weapon);Set(weapon,"holdingOwner",container);
        foreach(var power in might.MightData.MightPowersSS)
        {
            power.learned=Schools.Contains(power.abilityDef?.defName);
            if(power.learned) might.MightData.GetSkill_Power((TMAbilityDef)power.abilityDef!).level=4;
        }
        object? training=null;
        if(beta)
        {
            var progression=new CompClassProgression{parent=pawn};pawn.AllComps.Add(progression);
            var state=new ClassProgressionState(Vocation.Warrior);state.TryAddFoundation("rwom.supersoldier",DisciplineDomain.Might);Set(progression,"state",state);
            training=Production("SuperSoldierMartialPath").GetMethod("Training",Flags)!.Invoke(null,new object?[]{state.Find("rwom.supersoldier")})!;
            Set(training,"School",Schools[0]);
        }
        return new(pawn,might,weapon,equippable,training);
    }

    private static void EquippedTransitions(RuntimeFixture f,bool beta)
    {
        Api();var entry=Soldier(beta);var baseline=entry.Weapon.def.Verbs[0];
        using var hooks=new Hooks(true,true);
        var verb=entry.Equippable.PrimaryVerb;
        Near(31.2f,verb.verbProps.range,"already equipped original receives pistol range");
        Near(1.12f,(float)Profile("Factor",entry.Weapon,Stat(0))!,"profile shares damage formula");
        var once=verb.verbProps;Check.Same(verb,entry.Equippable.PrimaryVerb,"cached native verb preserved");
        Check.Same(once,verb.verbProps,"repeated read neither compounds nor reallocates");
        category=3;
        Check.Same(verb,entry.Equippable.PrimaryVerb,"category edit needs no re-equip");
        if(beta)
        {
            Check.Same(baseline,verb.verbProps,"category cannot bypass beta selected school");
            Set(entry.Training!,"School",Schools[1]);
            _=entry.Equippable.AllVerbs;
        }
        Near(32.4f,verb.verbProps.range,"category and school edits recompute from baseline");
        Near(1.92f,verb.verbProps.warmupTime,"live profile uses rifle warmup");
        Near(1.08f,(float)Profile("Factor",entry.Weapon,Stat(0))!,"live stat profile follows override");
        category=1;_=entry.Equippable.PrimaryVerb;
        Check.Same(baseline,verb.verbProps,"Disabled restores original cached properties");
        Near(1,(float)Profile("Factor",entry.Weapon,Stat(0))!,"Disabled removes live stats");
        category=3;_=entry.Equippable.PrimaryVerb;Near(32.4f,verb.verbProps.range,"restored category reapplies once");
        var rifle=entry.Might.MightData.MightPowersSS.Single(p=>p.abilityDef.defName==Schools[1]);rifle.learned=false;
        _=entry.Equippable.PrimaryVerb;Check.Same(baseline,verb.verbProps,"unlearned school cannot gain an override bonus");
        rifle.learned=true;_=entry.Equippable.PrimaryVerb;
        entry.Might.MightData.GetSkill_Power((TMAbilityDef)rifle.abilityDef).level=15;
        _=entry.Equippable.AllVerbs;Near(39,verb.verbProps.range,"rank change uses authoritative maximum formula");
        var list=((ThingOwner<ThingWithComps>)entry.Pawn.equipment.GetDirectlyHeldThings()).InnerListForReading;list.Remove(entry.Weapon);Set(entry.Weapon,"holdingOwner",null);
        Profile("Refresh",entry.Weapon,verb);Check.Same(baseline,verb.verbProps,"unequip removes active profile");
        Near(30,baseline.range,"shared definition never receives enhancements");
        Check.Same(entry.Weapon,entry.Equippable.parent,"original component owner stays unchanged");
    }

    private static void StartupClassicProfile(RuntimeFixture f,bool cooldownCache=false)
    {
        var entry=Soldier(false);
        var baseline=entry.Weapon.def.Verbs[0];
        entry.Weapon.def.defName="Gun_BoltActionRifle";
        entry.Weapon.def.statBases=StatNames.Select((_,i)=>new StatModifier{stat=Stat(i),value=2}).ToList();
        foreach(var power in entry.Might.MightData.MightPowersSS)
            power.learned=power.abilityDef.defName==Schools[1];
        var rifle=entry.Might.MightData.MightPowersSS.Single(p=>p.abilityDef.defName==Schools[1]);
        entry.Might.MightData.GetSkill_Power((TMAbilityDef)rifle.abilityDef).level=15;
        var assembly=Assembly.Load("0Harmony");var harmonyType=assembly.GetType("HarmonyLib.Harmony")!;
        var access=assembly.GetType("HarmonyLib.AccessTools")!;
        string id="rwom.tests.weapons.startup."+Guid.NewGuid();
        var harmony=Activator.CreateInstance(harmonyType,id)!;
        var discovery=access.GetMethod("GetTypesFromAssembly",new[]{typeof(Assembly)})!;
        var filter=Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(WeaponSpecializationCoreTests).GetMethod(nameof(StartupTypes),Flags)!)!;
        try
        {
            // Narrow discovery only: the actual production startup method still
            // owns all enabled/disabled decisions and creates the class patches.
            harmonyType.GetMethod("Patch")!.Invoke(harmony,new object?[]{discovery,filter,null,null,null});
            typeof(TorannMagicMod).GetMethod("ApplyAttributePatches",Flags)!.Invoke(null,new[]{harmony});
            var installed=new HashSet<Type>();
            foreach(var target in (IEnumerable<MethodBase>)harmonyType.GetMethod("GetAllPatchedMethods")!.Invoke(null,null)!)
            {
                var info=harmonyType.GetMethod("GetPatchInfo")!.Invoke(null,new object?[]{target})!;
                foreach(string kind in new[]{"Prefixes","Postfixes","Transpilers","Finalizers"})
                    foreach(var patch in (System.Collections.IEnumerable)info.GetType().GetField(kind)!.GetValue(info)!)
                        if((string)patch.GetType().GetField("owner")!.GetValue(patch)! == id)
                            installed.Add(((MethodInfo)patch.GetType().GetProperty("PatchMethod")!.GetValue(patch)!).DeclaringType!);
            }
            foreach(string name in new[]{"SuperSoldierWeaponVerbPatch","SuperSoldierWeaponAllVerbsPatch","SuperSoldierWeaponCastPatch","SuperSoldierWeaponStatPatch"})
                Check.Equal(true,installed.Contains(Production(name)),"classic startup must install live original-weapon profile "+name);
            Check.Equal(false,installed.Contains(Production("SuperSoldierWeaponsTrial")),"classic startup must not enable beta combat/trial hooks");
            Check.Equal(false,ClassProgressionFeature.Enabled,"startup exemptions do not enable beta progression");
            if(cooldownCache) {CooldownCache(entry,rifle);return;}
            var verb=entry.Equippable.PrimaryVerb;
            Near(39,verb.verbProps.range,"real classic startup enables learned Rifle Power15 range");
            Near(1.7f,verb.verbProps.warmupTime,"real classic startup enables rifle warmup");
            Near(2.6f,Stat(0).Worker.GetValueUnfinalized(StatRequest.For(entry.Weapon),false),"real classic startup enables rifle damage stat");
            var once=verb.verbProps;_=entry.Equippable.AllVerbs;
            Check.Same(once,verb.verbProps,"startup-registered getters do not compound cached verbs");
            rifle.learned=false;_=entry.Equippable.PrimaryVerb;
            Check.Same(baseline,verb.verbProps,"classic startup does not bypass learned ownership");
            Near(2,Stat(0).Worker.GetValueUnfinalized(StatRequest.For(entry.Weapon),false),"unlearned classic school loses damage bonus");
        }
        finally {harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony,new object?[]{id});}
    }

    private static void CooldownCache(Equipped entry,MightPower rifle)
    {
        var mutable=typeof(StatDef).GetField("mutableStats",Flags)!;var previousMutable=mutable.GetValue(null);
        var previousGame=Current.Game;
        try
        {
            mutable.SetValue(null,new HashSet<StatDef>());
            Current.Game=(Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));Set(Current.Game,"tickManager",new TickManager());Current.Game.Scenario=new Scenario();
            foreach(int i in Enumerable.Range(0,6))
            {
                Stat(i).immutable=Stat(i).IsImmutable();Stat(i).Worker.SetCacheability(Stat(i).immutable);
            }
            var unrelated=new StatDef{defName="UnrelatedImmutable",workerClass=typeof(StatWorker)};
            Check.Equal(true,unrelated.IsImmutable(),"unrelated native stats retain immutable caching");
            var cooldown=Stat(1);entry.Weapon.def.statBases.Single(s=>s.stat==cooldown).value=1.5f;
            var container=(ThingOwner<ThingWithComps>)entry.Pawn.equipment.GetDirectlyHeldThings();
            container.InnerListForReading.Remove(entry.Weapon);Set(entry.Weapon,"holdingOwner",null);
            Near(1.5f,entry.Weapon.GetStatValue(cooldown),"ground cooldown read seeds actual public worker cache");
            container.InnerListForReading.Add(entry.Weapon);Set(entry.Weapon,"holdingOwner",container);
            Near(1.275f,entry.Weapon.GetStatValue(cooldown),"same-tick equip must not retain ground cooldown permanently");
            Near(1.275f,entry.Weapon.GetStatValue(cooldown),"repeated public reads do not compound");
            using var hooks=new Hooks(true);category=1;
            Near(1.5f,entry.Weapon.GetStatValue(cooldown),"Disabled clears live cooldown without cached owner bonus");
            category=3;Near(1.275f,entry.Weapon.GetStatValue(cooldown),"category restoration updates public cooldown");
            rifle.learned=false;Near(1.5f,entry.Weapon.GetStatValue(cooldown),"learned gate cannot be bypassed by a stale stat cache");
            rifle.learned=true;entry.Might.MightData.GetSkill_Power((TMAbilityDef)rifle.abilityDef).level=4;
            Near(1.44f,entry.Weapon.GetStatValue(cooldown),"rank edit recomputes cached public stat from original value");
        }
        finally {mutable.SetValue(null,previousMutable);Current.Game=previousGame;}
    }

    private static bool StartupTypes(Assembly assembly,ref Type[] __result)
    {
        if(assembly!=typeof(TorannMagicMod).Assembly) return true;
        __result=assembly.GetTypes().Where(t=>(t.Namespace=="TorannMagic.ClassProgression" &&
            (t.Name.StartsWith("SuperSoldierWeapon",StringComparison.Ordinal) || t.Name=="SuperSoldierMedicalTrial")) ||
            t.FullName=="TorannMagic.SuperSoldierWeaponStatMutabilityPatch" ||
            t.FullName=="TorannMagic.SpiritSkillProjectionPatch" ||
            t.FullName=="TorannMagic.SpiritSkillDisabledPatch").ToArray();
        return false;
    }

    private sealed class Scope : IDisposable
    {
        private readonly WeaponCategoryList[] categories=DefDatabase<WeaponCategoryList>.AllDefsListForReading.ToArray();
        private readonly object?[] stats=StatNames.Select(n=>typeof(StatDefOf).GetField(n)!.GetValue(null)).ToArray();
        private readonly object?[] caches=new[]{"_PistolList","_RifleList","_ShotgunList"}.Select(n=>typeof(TM_Data).GetField(n,Flags)!.GetValue(null)).ToArray();
        private readonly bool enabled=ClassProgressionFeature.Enabled;
        public Scope(RuntimeFixture f)
        {
            LoadBaseDefinitions(f);category=0;
            DefDatabase<WeaponCategoryList>.Clear();
            foreach(string name in new[]{"TM_Category_Pistols","TM_Category_Rifles","TM_Category_Shotguns"})
                DefDatabase<WeaponCategoryList>.Add(new WeaponCategoryList{defName=name,weaponDefNames=new List<string>()});
            for(int i=0;i<StatNames.Length;i++) typeof(StatDefOf).GetField(StatNames[i])!.SetValue(null,new StatDef{defName=StatNames[i],defaultBaseValue=1,workerClass=typeof(StatWorker)});
            foreach(string name in new[]{"_PistolList","_RifleList","_ShotgunList"}) typeof(TM_Data).GetField(name,Flags)!.SetValue(null,new List<ThingDef>());
        }
        public void Dispose()
        {
            category=0;ClassProgressionFeature.Enabled=enabled;
            DefDatabase<WeaponCategoryList>.Clear();foreach(var def in categories) DefDatabase<WeaponCategoryList>.Add(def);
            for(int i=0;i<StatNames.Length;i++) typeof(StatDefOf).GetField(StatNames[i])!.SetValue(null,stats[i]);
            var names=new[]{"_PistolList","_RifleList","_ShotgunList"};for(int i=0;i<names.Length;i++) typeof(TM_Data).GetField(names[i],Flags)!.SetValue(null,caches[i]);
        }
    }

    // Harmony accepts emitted enum-specific patches through a factory; this
    // retains compilation against the old Content DLL used for missing-API RED.
    private static MethodInfo CategoryPostfixFactory(MethodBase original)
    {
        var result=((MethodInfo)original).ReturnType;
        var postfix=new DynamicMethod("WeaponCategoryOverride",typeof(void),new[]{result.MakeByRefType()},typeof(WeaponSpecializationCoreTests),true);
        postfix.DefineParameter(1,ParameterAttributes.None,"__result");
        var il=postfix.GetILGenerator();il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Ldsfld,typeof(WeaponSpecializationCoreTests).GetField(nameof(category),Flags)!);il.Emit(OpCodes.Stind_I4);il.Emit(OpCodes.Ret);
        return postfix;
    }

    private sealed class Hooks : IDisposable
    {
        private readonly Type type=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        private readonly object harmony;
        private readonly string id="rwom.tests.weapons.core."+Guid.NewGuid();
        public Hooks(bool replaceCategory,bool live=false)
        {
            harmony=Activator.CreateInstance(type,id)!;
            if(replaceCategory)
            {
                var target=Check.NotNull(Api().GetMethod("CategoryOverride"),"optional category seam");
                var hm=Activator.CreateInstance(type.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(WeaponSpecializationCoreTests).GetMethod(nameof(CategoryPostfixFactory),Flags)!)!;
                type.GetMethod("Patch")!.Invoke(harmony,new object?[]{target,null,hm,null,null});
            }
            if(live) foreach(string name in new[]{"SuperSoldierWeaponVerbPatch","SuperSoldierWeaponAllVerbsPatch"})
            {
                var processor=type.GetMethod("CreateClassProcessor")!.Invoke(harmony,new object?[]{Production(name)})!;
                processor.GetType().GetMethod("Patch")!.Invoke(processor,null);
            }
        }
        public void Dispose() {type.GetMethod("UnpatchAll")!.Invoke(harmony,new object?[]{id});category=0;}
    }
}
