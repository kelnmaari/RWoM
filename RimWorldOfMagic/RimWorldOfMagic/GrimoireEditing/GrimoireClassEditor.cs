using System.Collections.Generic;
using System.Linq;
using RimWorld;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    public static class GrimoireClassEditor
    {
        public static IEnumerable<ClassGrantTool.GrantOption> Options(bool beta)
        {
            if(beta)
                foreach(var role in new[]{Vocation.Mage,Vocation.Warrior,Vocation.WarriorMage})
                {
                    var trait=DefDatabase<TraitDef>.GetNamedSilentFail("TM_Vocation"+role);
                    if(trait!=null)yield return new ClassGrantTool.GrantOption {Id=trait.defName,LegacyTrait=trait,
                        Label=trait.degreeDatas?.FirstOrDefault()?.label??trait.defName,Domain=role.ToString()};
                }
            var seen=new HashSet<string>();
            foreach(var option in ClassGrantTool.Options())if(seen.Add(option.Id))yield return option;
            if(!beta)
                foreach(var name in TM_ClassGroups.MagicEntriesField.Select(e=>e.trait).Concat(TM_ClassGroups.MightEntriesField.Select(e=>e.trait)))
                {
                    // These are transformations with separate body/lifecycle owners.
                    if(name=="Lich" || name=="TM_Possessor" || !seen.Add(name))continue;
                    var trait=DefDatabase<TraitDef>.GetNamedSilentFail(name);
                    if(trait!=null)yield return new ClassGrantTool.GrantOption {Id=name,LegacyTrait=trait,
                        Label=trait.degreeDatas?.FirstOrDefault()?.label??name,Domain="Classic"};
                }
        }

        public static bool ChangeClass(Pawn pawn,string classId,bool beta,out string error)
        {
            error=null;
            if(pawn?.story?.traits==null || pawn.Dead || pawn.Destroyed || Scribe.mode!=LoadSaveMode.Inactive
                || SpiritRebirthState.TryGetPossessingSpirit(pawn,out _))
            {error="TM_EditorUnavailable";return false;}
            if(beta && !ClassProgressionFeature.Enabled){error="TM_EditorBetaDisabled";return false;}
            var option=classId==null?null:Options(beta).FirstOrDefault(o=>o.Id==classId);
            if(classId!=null && option==null){error="TM_EditorUnsupportedClass";return false;}
            var before=EditorClassChange.Capture(pawn);
            if(before==null){error="TM_EditorUnavailable";return false;}
            before.RequestedBeta=beta;
            before.ForceModeChange=(pawn.AllComps?.OfType<CompClassProgression>().FirstOrDefault()?.State!=null)!=beta;
            pawn.story.traits.allTraits.RemoveAll(EditorClassChange.IsClass);
            if(option!=null)
            {
                int deg=CustomClassProgression.FindClassByTrait(option.LegacyTrait)?.traitDegree
                    ?? option.LegacyTrait.degreeDatas?.FirstOrDefault()?.degree ?? 0;
                pawn.story.traits.allTraits.Add(new Trait(option.LegacyTrait, deg));
            }
            return EditorClassChange.Apply(pawn,before,out error);
        }
    }
}
