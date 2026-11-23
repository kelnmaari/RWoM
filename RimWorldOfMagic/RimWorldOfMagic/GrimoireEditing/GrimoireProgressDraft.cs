using System;
using System.Linq;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    // Numeric progress is staged separately from class replacement. A class
    // transaction invalidates this draft rather than transferring its old fields.
    public sealed class GrimoireProgressDraft
    {
        public int MagicLevel, MagicXP, MagicPoints, MightLevel, MightXP, MightPoints;
        public readonly Pawn Pawn;
        public readonly bool HasMagic, HasMight;
        public readonly int MagicMaxLevel, MightMaxLevel;
        private readonly MagicData magic;
        private readonly MightData might;
        private readonly ClassProgressionState state;
        private readonly string identity;
        private int[] initial;

        private GrimoireProgressDraft(Pawn pawn)
        {
            Pawn = pawn;
            var summary = GrimoireEditorSummary.Read(pawn);
            HasMagic = summary.HasMagic; HasMight = summary.HasMight;
            var mc = pawn?.AllComps?.OfType<CompAbilityUserMagic>().FirstOrDefault();
            var wc = pawn?.AllComps?.OfType<CompAbilityUserMight>().FirstOrDefault();
            magic = mc?.ExistingMagicData; might = wc?.ExistingMightData;
            MagicMaxLevel = mc?.customClass?.maxMageLevel ?? 200;
            MightMaxLevel = wc?.customClass?.maxFighterLevel ?? 200;
            state = pawn?.AllComps?.OfType<CompClassProgression>().FirstOrDefault()?.State;
            identity = Identity(pawn);
            initial = ReadValues();
            MagicLevel=initial[0];MagicXP=initial[1];MagicPoints=initial[2];
            MightLevel=initial[3];MightXP=initial[4];MightPoints=initial[5];
        }

        public static GrimoireProgressDraft Capture(Pawn pawn) => new GrimoireProgressDraft(pawn);
        private static string Identity(Pawn pawn) => string.Join("|", pawn?.story?.traits?.allTraits
            .Where(EditorClassChange.IsClass).Select(t => t.def.defName+":"+t.Degree).OrderBy(x=>x) ?? Enumerable.Empty<string>());
        private int[] ReadValues() => new[] { magic?.MagicUserLevel??0,magic?.MagicUserXP??0,magic?.MagicAbilityPoints??0,
            might?.MightUserLevel??0,might?.MightUserXP??0,might?.MightAbilityPoints??0 };

        public bool Apply(out string error)
        {
            error=null;
            var progression=Pawn?.AllComps?.OfType<CompClassProgression>().FirstOrDefault();
            if(Pawn==null || Pawn.Dead || Pawn.Destroyed || Scribe.mode!=LoadSaveMode.Inactive
                || progression?.SpiritRitual!=null || SpiritRebirthState.TryGetPossessingSpirit(Pawn,out _))
            {error="TM_EditorUnavailable";return false;}
            if(!ReferenceEquals(state,progression?.State) || Identity(Pawn)!=identity
                || !ReferenceEquals(magic,Pawn.GetCompAbilityUserMagic()?.ExistingMagicData)
                || !ReferenceEquals(might,Pawn.GetCompAbilityUserMight()?.ExistingMightData)
                || !initial.SequenceEqual(ReadValues()))
            {error="TM_EditorStale";return false;}
            if(MagicLevel<0 || MagicLevel>MagicMaxLevel || MightLevel<0 || MightLevel>MightMaxLevel
                || MagicXP<0 || MightXP<0 || MagicPoints<0 || MightPoints<0)
            {error="TM_EditorRange";return false;}
            if((!HasMagic || magic==null) && (MagicLevel!=initial[0] || MagicXP!=initial[1] || MagicPoints!=initial[2])
                || (!HasMight || might==null) && (MightLevel!=initial[3] || MightXP!=initial[4] || MightPoints!=initial[5]))
            {error="TM_EditorMissingBranch";return false;}
            // Level edits keep total XP inside the selected level's interval.
            // Point-only edits preserve existing XP byte-for-byte.
            if(HasMagic && magic!=null && (MagicLevel!=initial[0] || MagicXP!=initial[1]))
            {
                var mc=Pawn.GetCompAbilityUserMagic();
                int floor=MagicLevel==0?0:mc.GetXPForLevel(MagicLevel-1);
                int ceiling=mc.GetXPForLevel(MagicLevel);
                MagicXP=Math.Max(floor,Math.Min(MagicXP,Math.Max(floor,ceiling-1)));
            }
            if(HasMight && might!=null && (MightLevel!=initial[3] || MightXP!=initial[4]))
            {
                var wc=Pawn.GetCompAbilityUserMight();
                int floor=MightLevel==0?0:wc.GetXPForLevel(MightLevel-1);
                int ceiling=wc.GetXPForLevel(MightLevel);
                MightXP=Math.Max(floor,Math.Min(MightXP,Math.Max(floor,ceiling-1)));
            }
            if(HasMagic && magic!=null){magic.MagicUserLevel=MagicLevel;magic.MagicUserXP=MagicXP;magic.MagicAbilityPoints=MagicPoints;}
            if(HasMight && might!=null){might.MightUserLevel=MightLevel;might.MightUserXP=MightXP;might.MightAbilityPoints=MightPoints;}
            initial=ReadValues();
            return true;
        }
    }
}
