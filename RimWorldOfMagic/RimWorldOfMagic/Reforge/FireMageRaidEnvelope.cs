#if RW17
using System;
using System.Linq;
using RimWorld;
using Verse;
using TorannMagic.Enchantment;
namespace TorannMagic.Reforge
{
    internal static class FireMageRaidEnvelope
    {
        internal static bool Core(Def d)=>d?.modContentPack?.PackageId=="ludeon.rimworld";
        internal static PawnKindDef Kind=>DefDatabase<PawnKindDef>.GetNamedSilentFail("Tribal_Warrior");
        static bool Tags(System.Collections.Generic.List<string> tags,params string[] expected)=>tags!=null&&tags.SequenceEqual(expected);
        static bool Curve(SimpleCurve curve,float value)=>curve!=null&&curve.Points.Count()==1&&curve.Points.First().x==0f&&curve.Points.First().y==value;
        internal static bool Loaded
        {
            get
            {
                var d=DefDatabase<IncidentDef>.GetNamedSilentFail(FireMageRaid.IncidentName);var strategy=FireMageRaid.Strategy;
                if(!FireMageRaid.IsIncident(d)||d.baseChance!=.4f||d.minThreatPoints!=60f||d.maxThreatPoints!=10000f||!d.pointsScaleable||d.category!=IncidentCategoryDefOf.ThreatBig
                    ||d.targetTags?.Count!=1||d.targetTags[0]!=IncidentTargetTagDefOf.Map_PlayerHome
                    ||strategy?.workerClass!=typeof(RaidStrategyWorker_FireMageRaid)||strategy.modContentPack?.PackageId?.ToLowerInvariant()!=FireMageGameplay.PackageId
                    ||strategy.arriveModes?.Count!=1||strategy.arriveModes[0]!=PawnsArrivalModeDefOf.EdgeWalkIn||!Curve(strategy.selectionWeightPerPointsCurve,0f)||!Curve(strategy.pointsFactorCurve,1f)
                    ||!Core(PawnsArrivalModeDefOf.EdgeWalkIn)||PawnsArrivalModeDefOf.EdgeWalkIn.workerClass!=typeof(PawnsArrivalModeWorker_EdgeWalkIn)
                    ||!Core(RaidStrategyDefOf.ImmediateAttack)||RaidStrategyDefOf.ImmediateAttack.workerClass!=typeof(RaidStrategyWorker_ImmediateAttack))return false;
                var k=Kind;return Core(k)&&k.race==ThingDefOf.Human&&Core(k.race)&&k.combatPower==50f&&k.itemQuality==QualityCategory.Poor
                    &&Tags(k.weaponTags,"NeolithicMeleeDecent")&&Tags(k.apparelTags,"Neolithic")&&k.weaponMoney.min==150f&&k.weaponMoney.max==150f
                    &&k.apparelMoney.min==200f&&k.apparelMoney.max==300f&&k.apparelRequired?.Count==1&&k.apparelRequired[0]?.defName=="Apparel_WarVeil"
                    &&k.techHediffsChance==0f&&k.startingHediffs.NullOrEmpty()&&k.abilities.NullOrEmpty()&&k.modExtensions.NullOrEmpty();
            }
        }
        static readonly string[] Apparel={"Apparel_WarVeil","Apparel_TribalA","Apparel_Parka"};
        static readonly string[] ItemComps={"CompForbiddable","CompEquippable","CompStyleable","CompQuality","CompArt","CompColorable"};
        static bool Item(Thing thing,bool weapon)
        {
            if(thing==null||!Core(thing.def)||!thing.def.modExtensions.NullOrEmpty()||thing.Stuff!=null&&!Core(thing.Stuff))return false;
            if(weapon?thing.def.defName!="MeleeWeapon_Ikwa":!Apparel.Contains(thing.def.defName))return false;
            if(thing is ThingWithComps tw&&tw.AllComps.Any(c=>c is CompEnchantedItem e?e.GetType()!=typeof(CompEnchantedItem)||e.HasEnchantment||e.MadeFromEnchantedStuff:c.GetType().Assembly!=typeof(Pawn).Assembly||!ItemComps.Contains(c.GetType().Name)))return false;
            if(thing.TryGetComp<CompQuality>()?.Quality!=QualityCategory.Poor)return false;
            if(weapon)
            {
                var tools=thing.def.tools;if(tools==null||tools.Count!=3||tools[0].power!=9f||tools[1].power!=15f||tools[2].power!=15f
                    ||tools.Any(t=>t.cooldownTime!=2f||!t.extraMeleeDamages.NullOrEmpty())||!thing.def.Verbs.NullOrEmpty())return false;
            }
            return true;
        }
        static bool BodyComp(ThingComp c)
        {
            if(c==null)return false;
            if(c.GetType().Assembly==typeof(Verse.Pawn).Assembly)return new[]{"CompAttachBase","CompHoldingPlatformTarget","CompStudiable"}.Contains(c.GetType().Name);
            if(c.GetType()==typeof(CompEnchant))return ((CompEnchant)c).enchantingContainer?.Count==0;
            if(c.GetType()==typeof(CompPolymorph)){var p=(CompPolymorph)c;return p.Original==null&&p.Spawner==null&&!p.Temporary;}
            if(c.GetType()==typeof(CompAbilityUserMagic)||c.GetType()==typeof(CompAbilityUserMight))
            {var ability=(CompAbilityUserTMBase)c;return ability.customClass==null&&(ability.AdvancedClasses==null||ability.AdvancedClasses.Count==0)&&!ability.canDeathRetaliate&&(ability.AbilityData?.Powers==null||ability.AbilityData.Powers.Count==0);}
            return false;
        }
        internal static bool Pawn(Pawn p,Faction faction,bool carrier)
        {
            if(p==null||p.Spawned||p.Destroyed||Find.WorldPawns.Contains(p)||p.kindDef!=Kind||p.Faction!=faction||!FireMageLoadedContract.NativeBody(p)||p.Dead||p.Downed||p.GetPosture()!=PawnPosture.Standing
                ||p.IsPrisoner||p.IsSlave||p.health.hediffSet.hediffs.Count!=0||p.AllComps.Any(c=>!BodyComp(c))||p.story?.traits?.allTraits==null||p.equipment?.AllEquipmentListForReading?.Count!=1
                ||!Item(p.equipment.Primary,true)||p.apparel?.WornApparel==null||!p.apparel.WornApparel.Any(a=>a.def.defName=="Apparel_WarVeil")
                ||p.apparel.WornApparel.Any(a=>!Item(a,false))||p.abilities?.abilities.Count>0)return false;
            if(p.genes!=null&&(p.genes.Xenotype!=XenotypeDefOf.Baseliner||p.genes.Xenogenes.Count!=0||p.genes.GenesListForReading.Any(g=>!Core(g.def)
                ||g.def.endogeneCategory!=EndogeneCategory.Melanin&&g.def.endogeneCategory!=EndogeneCategory.HairColor||g.GetType().Assembly!=typeof(Verse.Pawn).Assembly
                ||!g.def.abilities.NullOrEmpty()||!g.def.statOffsets.NullOrEmpty()||!g.def.statFactors.NullOrEmpty())))return false;
            if(p.inventory?.innerContainer.Any(t=>!Core(t.def)||t.def.defName!="Pemmican"||t is ThingWithComps item&&item.AllComps.Any(c=>c.GetType().Assembly!=typeof(Verse.Pawn).Assembly))==true)return false;
            if(p.story.traits.allTraits.Any(t=>t.def.defName!="InnerFire"&&(!Core(t.def)||!t.def.modExtensions.NullOrEmpty())))return false;
            var selectors=FireMageGameplay.Selectors(p);
            if(carrier)return selectors.Length==1&&selectors[0].TraitDefName=="InnerFire"&&selectors[0].PackageId==FireMageGameplay.PackageId&&selectors[0].Degree==0;
            return selectors.Length==0;
        }
    }
}
#endif
