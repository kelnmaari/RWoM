using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

// This fixture substitutes only a future campaign permission and canonical registry readiness.
// Actual native owner, profile, frame, need and payment methods execute unchanged.
internal static class ReforgePriestOwnerResourceTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static Type T(string name)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+name),name);
    static object? Call(string type,string method,params object?[] args)=>T(type).GetMethod(method,F)!.Invoke(null,args);
    static object Get(object o,string name)=>o.GetType().GetProperty(name,F)!.GetValue(o)!;
    static object Field(object o,string name)=>o.GetType().GetField(name,F)!.GetValue(o)!;
    static void Set(object o,string name,object? value)=>FleshStatTests.Set(o,name,value!);
    static Game? permitted;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool FuturePermission(Game game,ref bool __result){if(game!=permitted)return true;__result=true;return false;}
    static object Registry()
    {
        var selectors=Array.CreateInstance(T("CareerSelector"),1);
        selectors.SetValue(Activator.CreateInstance(T("CareerSelector"),["torann.arimworldofmagic","Priest",0]),0);
        var registrations=Array.CreateInstance(T("CareerRegistration"),1);
        registrations.SetValue(Activator.CreateInstance(T("CareerRegistration"),["TorannMagic.Priest.Gameplay","Priest",selectors,"Classic.Compatibility","Reforge.Priest.Gameplay","1",Enum.Parse(T("CareerReadiness"),"Ready"),Array.Empty<string>()]),0);
        return Activator.CreateInstance(T("CareerRegistry"),[registrations])!;
    }
    sealed class FutureScope:IDisposable
    {
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony,oldRegistry;readonly Game? oldGame;readonly string id="priest.owner.future."+Guid.NewGuid();
        internal FutureScope()
        {
            oldRegistry=T("PriestGameplay").GetField("registry",F)!.GetValue(null)!;oldGame=permitted;
            harmony=Activator.CreateInstance(ht,id)!;
            var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePriestOwnerResourceTests).GetMethod(nameof(FuturePermission),F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[T("PriestGameplay").GetMethod("CampaignPermitted",F)!,hm,null,null,null]);
            permitted=Current.Game;T("PriestGameplay").GetField("registry",F)!.SetValue(null,Registry());
        }
        public void Dispose(){ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);T("PriestGameplay").GetField("registry",F)!.SetValue(null,oldRegistry);permitted=oldGame;}
    }
    static void Run(RuntimeFixture f,Action<ReforgeGameplayFixture.World> body,bool future=true)
    {
        T("PriestGameplay");T("ProductionCareers");
        ReforgeGameplayFixture.RunReleased(f,w=>{
            var oldPriest=TorannMagicDefOf.Priest;
            try{
                var trait=new TraitDef {defName="Priest",modContentPack=w.Pawn.story.traits.allTraits.Single().def.modContentPack,disabledWorkTags=WorkTags.Violent,
                    degreeDatas=[new TraitDegreeData {degree=0,statOffsets=[new StatModifier {stat=StatDefOf.PsychicSensitivity,value=.25f}],statFactors=[new StatModifier {stat=StatDefOf.PsychicSensitivity,value=1.5f}]}]};
                DefDatabase<TraitDef>.Add(trait);TorannMagicDefOf.Priest=trait;
                w.Pawn.story.traits.allTraits.Clear();w.Pawn.story.traits.allTraits.Add(new Trait(trait){pawn=w.Pawn});
                using var scope=future?new FutureScope():null;body(w);
            }finally{TorannMagicDefOf.Priest=oldPriest;}
        });
    }
    static bool Enroll(ReforgeGameplayFixture.World w){Call("ProductionCareers","OfferStartingCareer",w.Pawn);return (bool)Call("ProductionCareers","Initialize",w.Pawn)!;}
    static string Owner(ReforgeGameplayFixture.World w)=>Get(Call("PriestGameplay","Owner",w.Pawn)!,"Owner").ToString()!;
    static object? Revision(ReforgeGameplayFixture.World w){object?[] args=[w.Pawn,null];return (bool)Call("ResourceDiscipline","TryGetRevision",args)!?args[1]:null;}
    static object? Payment(ReforgeGameplayFixture.World w,string id){object?[] args=[w.Pawn,id,null];return (bool)Call("NativeManaPayment","TryPrepareFor",args)!?args[2]:null;}
    static bool Debit(object p)=>(bool)p.GetType().GetMethod("TryDebit",F)!.Invoke(p,null)!;
    static string Save(RuntimeFixture f,ReforgeGameplayFixture.World w)=>(string)typeof(ReforgePawnTests).GetMethod("Save",F)!.Invoke(null,[f,w.Pawn])!;
    static void Load(RuntimeFixture f,ReforgeGameplayFixture.World w,string xml)=>typeof(ReforgePawnTests).GetMethod("Load",F)!.Invoke(null,[f,w.Pawn,xml]);
    static void Earn(ReforgeGameplayFixture.World w,int days=12){for(int i=0;i<days;i++)typeof(ReforgeTreeTests).GetMethod("CreditDay",F)!.Invoke(null,[w.Ledger,i,"Priest"]);}
    static void Rank(ReforgeGameplayFixture.World w,int rank)
    {
        var family=w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger,["Priest"])!;var build=Get(family,"Build");
        var ranks=(System.Collections.IList)Field(build,"ranks");var existing=ranks.Cast<object>().SingleOrDefault(x=>(string)Field(x,"id")=="ResourceDiscipline");
        if(existing!=null){if(rank==0)ranks.Remove(existing);else Set(existing,"units",(long)rank);return;}
        for(int i=0;i<rank;i++)Check.Equal(true,(bool)w.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.Ledger,["Priest","ResourceDiscipline",true])!,"earned rank");
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgePriestOwnerResource.DefaultPolicyNoClaim",f=>Run(f,w=>{
            Check.Equal(false,Enroll(w),"unreleased campaign cannot enroll");Check.Equal("Classic",Owner(w),"unclaimed Priest keeps Classic");
            Check.Equal(false,(bool)Call("ProductionCareers","BlocksClassic",w.Pawn)!,"no silent partial owner");
            Check.Equal<object?>(null,Payment(w,"Priest.AdvancedHeal"),"unclaimed native balance cannot buy owned care");
            var canonical=T("PriestGameplay").GetProperty("Registry",F)!.GetValue(null)!;
            Check.Equal("Unvalidated",Get(canonical.GetType().GetMethod("Resolve")!.Invoke(canonical,["Reforge",Call("ProductionCareers","Selectors",w.Pawn)])!,"Reason").ToString(),"canonical release readiness stays closed");
        },false));
        foreach(string policy in new[]{"foundation","firemage"})yield return new("ReforgePriestOwnerResource.OldPolicy."+policy,f=>Run(f,w=>{
            if(policy=="firemage")Call("CampaignBoundary","BeginNewGame",Current.Game);
            else{var d=new XmlDocument();d.LoadXml("<game><TM_ReforgeProfile><schema>1</schema><mode>Reforge</mode><policy>foundation-classic-v1</policy></TM_ReforgeProfile></game>");Call("CampaignBoundary","CaptureLoaded",Current.Game,d.DocumentElement!,"Reforge");}
            Check.Equal(false,Enroll(w),"existing campaign scope never admits Priest");Check.Equal("Classic",Owner(w),"old campaign retains legacy Priest");
        },false));
        yield return new("ReforgePriestOwnerResource.Future.NativeOwnerAndSingleFrame",f=>Run(f,w=>{
            w.Mana.CurLevel=.5f;Check.Equal(true,Enroll(w),"actual native enrollment under explicit future prerequisite");
            Check.Equal("Reforge",Owner(w),"actual production owner");Check.Equal(.5f,w.Mana.CurLevel,"binding never refills");
            Check.NotNull(Revision(w),"actual native frame publishes revision");Check.NotNull(Get(w.Archive,"PriestManaProfile"),"separate profile");
            Check.Equal<object?>(null,Get(w.Archive,"ManaProfile"),"old profile slot untouched");
            var version=Revision(w);int before=(int)typeof(ReforgeInnerFireSourceTests).GetField("NativePasses",F)!.GetValue(null)!;
            w.Comp.ResolveEnchantments();int after=(int)typeof(ReforgeInnerFireSourceTests).GetField("NativePasses",F)!.GetValue(null)!;
            Check.Equal(1,after-before,"one actual ResolveMana projection");Check.Same(version!,Revision(w),"one preparation permits valid unchanged revision");
        }));
        yield return new("ReforgePriestOwnerResource.Future.PendingNeedAndNativeInit",f=>Run(f,w=>{
            w.Pawn.needs.AllNeeds.Remove(w.Mana);Call("ProductionCareers","OfferStartingCareer",w.Pawn);
            Check.Equal(true,(bool)Call("ProductionCareers","BlocksClassic",w.Pawn)!,"explicit admission blocks legacy grants before need arrives");
            Check.Equal(false,(bool)Call("ProductionCareers","Initialize",w.Pawn)!,"need required");w.Pawn.needs.AllNeeds.Add(w.Mana);
            T("FireMagePendingInitializationPatch").GetMethod("Prefix",F)!.Invoke(null,[w.Comp]);
            Check.Equal("Reforge",Owner(w),"existing common native callback completes pending admission");
        }));
        foreach(string invalid in new[]{"actor0","body","data","degree","second","custompackage"})yield return new("ReforgePriestOwnerResource.Future.IdentityRefusal."+invalid,f=>Run(f,w=>{
            switch(invalid){case "actor0":w.Pawn.thingIDNumber=0;break;case "body":w.Pawn.RaceProps.body=new BodyDef{defName="Foreign"};break;case "data":Set(w.Comp.MagicData,"magicPawn",w.Target);break;case "degree":w.Pawn.story.traits.allTraits[0]=new Trait(TorannMagicDefOf.Priest,1,false){pawn=w.Pawn};break;case "second":w.Pawn.story.traits.allTraits.Add(new Trait(new TraitDef{defName="InnerFire",degreeDatas=[new TraitDegreeData()],modContentPack=TorannMagicDefOf.Priest.modContentPack}));break;default:var p=(ModContentPack)RuntimeHelpers.GetUninitializedObject(typeof(ModContentPack));Set(p,"packageIdInt","foreign.priest");TorannMagicDefOf.Priest.modContentPack=p;break;}
            Check.Equal(false,Enroll(w),"unsupported native actor cannot enroll");Check.Equal("Classic",Owner(w),"no fabricated archive");
        }));
        yield return new("ReforgePriestOwnerResource.Future.AlternateRegistryAndClassLoss",f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");var a=w.Archive;
            var decision=Call("CareerAuthority","Resolve",a,Registry(),"Reforge",Call("ProductionCareers","Selectors",w.Pawn))!;
            Check.Equal("Suspended",Get(decision,"Owner").ToString(),"lookalike registry cannot authorize production");
            Check.Equal<object?>(null,Payment(w,"Priest.AdvancedHeal"),"observed owner loss retires payment authority");
            Check.Equal(true,(bool)Call("ProductionCareers","BlocksClassic",w.Pawn)!,"retired claim blocks Classic");
        }));
        yield return new("ReforgePriestOwnerResource.Future.ClassLoss",f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");var trait=w.Pawn.story.traits.allTraits.Single();w.Pawn.story.traits.allTraits.Clear();Call("ProductionCareers","IdentityChanged",w.Pawn);
            Check.Equal("Suspended",Owner(w),"lost class retires");w.Pawn.story.traits.allTraits.Add(trait);
            Check.Equal("Suspended",Owner(w),"selector return alone does not reconstruct evidence");Check.Equal<object?>(null,Revision(w),"opaque revision forgotten");
        }));
        foreach(string mutation in new[]{"registration","provider","version","mixed"})yield return new("ReforgePriestOwnerResource.Future.ReservedIdentity."+mutation,f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");var b=Field(w.Archive,"binding");
            if(mutation=="registration")Set(b,"registrationId","unknown.registration");else if(mutation=="provider")Set(b,"providerId","unknown.provider");else if(mutation=="version")Set(b,"providerVersion","2");else Set(b,"providerId","Reforge.InnerFire.Gameplay");
            Check.Equal("Suspended",Owner(w),"partial/mixed reserved identity suspends");Check.Equal(true,(bool)Call("ProductionCareers","BlocksClassic",w.Pawn)!,"reserved malformed commitment never revives Classic");
            Check.Equal<object?>(null,Payment(w,"Priest.AdvancedHeal"),"malformed binding cannot spend");
        }));
        yield return new("ReforgePriestOwnerResource.Future.NativeCapacityGainLossReload",f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");Earn(w);w.Mana.CurLevel=.7f;Rank(w,5);w.Comp.ResolveEnchantments();FleshStatTests.Near(1.1f,w.Comp.maxMP,"earned additive capacity");Check.Equal(.7f,w.Mana.CurLevel,"growth no refill");
            Rank(w,0);w.Comp.ResolveEnchantments();FleshStatTests.Near(.7f/1.1f,w.Mana.CurLevel,"one conservative loss");float amount=w.Mana.CurLevel;
            Rank(w,5);w.Comp.ResolveEnchantments();Check.Equal(amount,w.Mana.CurLevel,"regain no refill");string xml=Save(f,w);Load(f,w,xml);w.Comp.maxMP=1f;
            Check.Equal("Suspended",Owner(w),"load clears live authority");Check.Equal(true,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"actual saved profile reconstructs");
            FleshStatTests.Near(1.1f,w.Comp.maxMP,"fixed native base reconstructed");Check.Equal(amount,w.Mana.CurLevel,"load preserves native amount");
        }));
        foreach(var price in new[]{("AdvancedHeal",.28f),("HealingCircle",.60f),("Purify",.80f)})yield return new("ReforgePriestOwnerResource.Future.NativePayment."+price.Item1,f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");w.Mana.CurLevel=1f;var payment=Check.NotNull(Payment(w,"Priest."+price.Item1),"closed real payment");
            Check.Equal(true,Debit(payment),"native debit");FleshStatTests.Near(1f-price.Item2,w.Mana.CurLevel,"authored native fraction");float remaining=w.Mana.CurLevel;
            Check.Equal(false,Debit(payment),"once only");Check.Equal(remaining,w.Mana.CurLevel,"no repeated debit");
        }));
        yield return new("ReforgePriestOwnerResource.Future.PaymentIdentityAndRevision",f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");Earn(w);var payment=Check.NotNull(Payment(w,"Priest.AdvancedHeal"),"prepare");Rank(w,1);
            Check.Equal(false,Debit(payment),"earned change stales token before native resolve");w.Comp.ResolveEnchantments();
            Check.Equal<object?>(null,Payment(w,"InnerFire.Firebolt"),"Priest cannot pay foreign ability");Check.Equal<object?>(null,Payment(w,"Priest.Unknown"),"unknown prices refuse");
            payment=Check.NotNull(Payment(w,"Priest.AdvancedHeal"),"fresh price");Call("ResourceDiscipline","Forget",w.Pawn);
            Check.Equal(false,Debit(payment),"missing runtime revision refuses once-authorized token");Check.Equal<object?>(null,Payment(w,"Priest.AdvancedHeal"),"null revision never authorizes Priest payment");
        }));
        yield return new("ReforgePriestOwnerResource.Future.ReentrantFrame",f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");Earn(w);Rank(w,1);w.Comp.ResolveEnchantments();var payment=Check.NotNull(Payment(w,"Priest.AdvancedHeal"),"prepare");
            var hook=typeof(ReforgeInnerFireSourceTests).GetField("BeforeAssignment",F)!;
            hook.SetValue(null,(Action)(()=>{hook.SetValue(null,null);w.Comp.ResolveEnchantments();}));
            float amount=w.Mana.CurLevel;w.Comp.ResolveEnchantments();Check.Equal<object?>(null,Revision(w),"native frame reentry retires revision");
            Check.Equal(false,Debit(payment),"reentered frame invalidates prepared debit");Check.Equal(amount,w.Mana.CurLevel,"reentry cannot debit or refill");
        }));
        foreach(string payload in new[]{"crown","firebreak"})yield return new("ReforgePriestOwnerResource.Future.ForeignPayload."+payload,f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");var payment=Check.NotNull(Payment(w,"Priest.AdvancedHeal"),"prepare before corruption");
            if(payload=="crown")Set(w.Archive,"crownCommitted",true);
            else w.Archive.GetType().GetMethod("BeginFirebreak",F)!.Invoke(w.Archive,[1L,100]);
            Check.Equal(false,(bool)Get(w.Archive,"IsValid"),"opposite family active slot invalidates archive");Check.Equal(false,Debit(payment),"foreign payload invalidates existing payment");
            Check.Equal<object?>(null,Payment(w,"Priest.AdvancedHeal"),"foreign hold or receipt cannot acquire a price");
        }));
        foreach(string fault in new[]{"unknown","duplicate","null","absent","opposite"})yield return new("ReforgePriestOwnerResource.Future.StrictProfile."+fault,f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");var xml=new XmlDocument();xml.LoadXml(Save(f,w));var a=xml.SelectSingleNode("//TM_ReforgeCareer")!;var profile=a["priestManaProfile"]!;
            switch(fault){case "unknown":profile["profileId"]!.InnerText="foreign";break;case "duplicate":a.AppendChild(profile.CloneNode(true));break;case "null":profile.RemoveAll();var attr=xml.CreateAttribute("IsNull");attr.Value="True";profile.Attributes!.Append(attr);break;case "absent":a.RemoveChild(profile);a.RemoveChild(a["priestManaProfileCommitted"]!);break;default:var old=xml.CreateElement("manaProfile");old.InnerXml=profile.InnerXml.Replace("Priest.mana.ordinary-adult.v1","InnerFire.mana.ordinary-adult.v1");a.AppendChild(old);var marker=xml.CreateElement("manaProfileCommitted");marker.InnerText="True";a.AppendChild(marker);break;}
            Load(f,w,xml.OuterXml);Check.Equal(false,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"malformed or absent descriptor never reconstructs");
            if(fault!="absent"){Check.Equal(false,(bool)Get(w.Archive,"IsValid"),"committed corruption invalid");Load(f,w,Save(f,w));Check.Equal(false,(bool)Get(w.Archive,"IsValid"),"invalidity survives resave");}
        }));
        yield return new("ReforgePriestOwnerResource.Future.LegacyStatsAndHistory",f=>Run(f,w=>{
            using var patches=new FleshStatTests.ProductionPatches();patches.Add(T("FireMageClassicTraitOffsetPatch"));patches.Add(T("FireMageClassicTraitFactorPatch"));
            var trait=w.Pawn.story.traits.allTraits.Single();Check.Equal(.25f,trait.OffsetOfStat(StatDefOf.PsychicSensitivity),"Classic original offset");
            Check.Equal(1.5f,trait.MultiplierOfStat(StatDefOf.PsychicSensitivity),"Classic original factor");
            var ordinary=new Trait(new TraitDef {defName="OrdinaryCareHistory",modContentPack=ThingDefOf.Human.modContentPack,
                degreeDatas=[new TraitDegreeData {degree=0,statOffsets=[new StatModifier{stat=StatDefOf.PsychicSensitivity,value=.11f}],statFactors=[new StatModifier{stat=StatDefOf.PsychicSensitivity,value=1.1f}]}]}){pawn=w.Pawn};
            w.Pawn.story.traits.allTraits.Add(ordinary);Check.Equal(.11f,ordinary.OffsetOfStat(StatDefOf.PsychicSensitivity),"ordinary native trait before ownership");
            var data=w.Comp.MagicData;data.MagicUserXP=125;data.MagicUserLevel=3;data.MagicAbilityPoints=2;
            var skills=new[]{data.MagicPowerSkill_AdvancedHeal,data.MagicPowerSkill_HealingCircle,data.MagicPowerSkill_Purify,data.MagicPowerSkill_BestowMight,data.MagicPowerSkill_Resurrection,data.MagicPowerSkill_Cantrips,data.MagicPowerSkill_global_spirit};
            foreach(var skill in skills.SelectMany(s=>s))skill.level=2;
            var levels=skills.SelectMany(s=>s).Select(s=>(s,s.level)).ToArray();
            var medicine=new SkillRecord(w.Pawn,new SkillDef {defName="Medicine"});Set(medicine,"levelInt",9);medicine.xpSinceLastLevel=123f;
            w.Pawn.skills=new Pawn_SkillTracker(w.Pawn);Set(w.Pawn.skills,"skills",new List<SkillRecord>{medicine});
            Check.Equal(true,Enroll(w),"enroll");Check.Equal(0f,trait.OffsetOfStat(StatDefOf.PsychicSensitivity),"owned exact offset suppressed");Check.Equal(1f,trait.MultiplierOfStat(StatDefOf.PsychicSensitivity),"owned exact factor suppressed");
            Check.Equal(WorkTags.Violent,trait.def.disabledWorkTags,"nonviolence retained");data.MagicUserXP+=100;data.MagicUserLevel++;data.MagicAbilityPoints++;
            Check.Equal(125,data.MagicUserXP,"no old XP grants");Check.Equal(3,data.MagicUserLevel,"old level retained");Check.Equal(2,data.MagicAbilityPoints,"old points retained");foreach(var (s,level) in levels)Check.Equal(level,s.level,"dormant tree history preserved");
            Check.Equal(9,(int)Field(medicine,"levelInt"),"stored earned ordinary Medicine remains");Check.Equal(123f,medicine.xpSinceLastLevel,"ordinary Medicine XP remains");
            Check.Equal(.11f,ordinary.OffsetOfStat(StatDefOf.PsychicSensitivity),"ordinary native trait remains owned");Check.Equal(1.1f,ordinary.MultiplierOfStat(StatDefOf.PsychicSensitivity),"ordinary factor remains owned");
            var fireDef=DefDatabase<TraitDef>.GetNamed("InnerFire");fireDef.degreeDatas[0].statOffsets=[new StatModifier{stat=StatDefOf.PsychicSensitivity,value=.4f}];fireDef.degreeDatas[0].statFactors=[new StatModifier{stat=StatDefOf.PsychicSensitivity,value=1.4f}];
            var fire=new Trait(fireDef){pawn=w.Pawn};w.Pawn.story.traits.allTraits.Add(fire);
            float multiOffset=fire.OffsetOfStat(StatDefOf.PsychicSensitivity),multiFactor=fire.MultiplierOfStat(StatDefOf.PsychicSensitivity);
            w.Pawn.story.traits.allTraits.Remove(fire);
            var binding=Field(w.Archive,"binding");Set(binding,"registrationId","TorannMagic.InnerFire.Gameplay");Set(binding,"providerId","Reforge.InnerFire.Gameplay");
            Check.Equal(true,(bool)Call("ProductionCareers","BlocksClassic",w.Pawn)!,"opposite-only reserved identity remains blocked");
            float oppositeOffset=trait.OffsetOfStat(StatDefOf.PsychicSensitivity),oppositeFactor=trait.MultiplierOfStat(StatDefOf.PsychicSensitivity);
            Check.Equal(.11f,ordinary.OffsetOfStat(StatDefOf.PsychicSensitivity),"ordinary native trait survives suspended claim");Check.Equal(1.1f,ordinary.MultiplierOfStat(StatDefOf.PsychicSensitivity),"ordinary factor survives suspended claim");
            Check.Equal(true,multiOffset==0f && multiFactor==1f && oppositeOffset==0f && oppositeFactor==1f,
                $"blocked career must suppress both exact supported class rows: multi={multiOffset}/{multiFactor}; opposite={oppositeOffset}/{oppositeFactor}");
        }));
        // Added after the original 31 cases; retain existing public ordering.
        foreach(string control in new[]{"Classic","Kure"})yield return new("ReforgePriestOwnerResource.Future.UnclaimedControl."+control,f=>Run(f,w=>{
            var config=T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;var mode=config.GetType().GetField("<ActiveMode>k__BackingField",F)!;var before=mode.GetValue(config);
            try{
                if(control=="Classic")mode.SetValue(config,"Classic");
                else{
                    var pack=(ModContentPack)RuntimeHelpers.GetUninitializedObject(typeof(ModContentPack));Set(pack,"packageIdInt","kure.magic.addon");
                    w.Pawn.story.traits.allTraits.Clear();w.Pawn.story.traits.allTraits.Add(new Trait(new TraitDef{defName="Kure_UnknownClass",modContentPack=pack,degreeDatas=[new TraitDegreeData{degree=0}]} ){pawn=w.Pawn});
                }
                Check.Equal(false,Enroll(w),"unsupported process or addon identity never claims ownership");Check.Equal("Classic",Owner(w),"unclaimed retains Classic");
                Check.Equal(false,(bool)Call("ProductionCareers","BlocksClassic",w.Pawn)!,"legacy remains available");Check.Equal<object?>(null,Payment(w,"Priest.AdvancedHeal"),"no owned price for unclaimed actor");
            }finally{mode.SetValue(config,before);}
        }));
        yield return new("ReforgePriestOwnerResource.Future.SharedFullTreeMastery",f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");Earn(w,319);
            typeof(ReforgeTreeTests).GetMethod("Prerequisites",F)!.Invoke(null,[w.Ledger,"Priest"]);
            typeof(ReforgeTreeTests).GetMethod("Receipts",F)!.Invoke(null,[w.Ledger,"Priest"]);
            Check.Equal(true,(bool)typeof(ReforgeTreeTests).GetMethod("Buy",F)!.Invoke(null,[w.Ledger,"Ultimate",true,"Priest"])!,"earned complete Priest tree prerequisite");
            foreach(var pair in new[]{("ActiveB",3),("Passive2",5),("Passive3",5),("ResourceDiscipline",5)})
                typeof(ReforgeTreeTests).GetMethod("Line",F)!.Invoke(null,[w.Ledger,pair.Item1,pair.Item2,"Priest"]);
            w.Mana.CurLevel=.7f;w.Comp.ResolveEnchantments();FleshStatTests.Near(1.25f,w.Comp.maxMP,"same additive Discipline plus complete-tree mastery at60");Check.Equal(.7f,w.Mana.CurLevel,"mastery never refills");
            var family=w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger,["Priest"])!;Set(family,"lifetime",Call("CareerCurve","CumulativeUnits",40));w.Comp.ResolveEnchantments();
            FleshStatTests.Near(1.1f,w.Comp.maxMP,"level40 retains only Discipline");FleshStatTests.Near(1.1f*(.7f/1.25f),w.Mana.CurLevel,"same conservative amount/fraction rule on mastery loss");
        }));
        foreach(string identity in new[]{"need","data"})yield return new("ReforgePriestOwnerResource.Future.PostPrepareIdentity."+identity,f=>Run(f,w=>{
            Check.Equal(true,Enroll(w),"enroll");var payment=Check.NotNull(Payment(w,"Priest.AdvancedHeal"),"prepare before identity changes");float amount=w.Mana.CurLevel;
            try{
                if(identity=="need")w.Pawn.needs.AllNeeds.Remove(w.Mana);else Set(w.Comp.MagicData,"magicPawn",w.Target);
                Check.Equal(false,Debit(payment),"native identity rechecked at debit");Check.Equal(false,Debit(payment),"failed token consumed");Check.Equal(amount,w.Mana.CurLevel,"no debit through stale native identity");
            }finally{if(identity=="need")w.Pawn.needs.AllNeeds.Add(w.Mana);else Set(w.Comp.MagicData,"magicPawn",w.Pawn);}
        }));
    }
}
