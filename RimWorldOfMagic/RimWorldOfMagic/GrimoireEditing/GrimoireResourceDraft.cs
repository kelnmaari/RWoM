using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    public sealed class GrimoireResourceDraft
    {
        public float Mana, Stamina;
        public bool ResetCooldowns;
        public readonly float ManaMaximum, StaminaMaximum;
        public bool HasMana => mana != null;
        public bool HasStamina => stamina != null;
        private readonly Pawn pawn;
        private readonly Need_Mana mana;
        private readonly Need_Stamina stamina;
        private readonly ClassProgressionState state;
        private readonly MagicData magicData;
        private readonly MightData mightData;
        private float initialMana, initialStamina;

        private GrimoireResourceDraft(Pawn pawn)
        {
            this.pawn=pawn;
            mana=pawn?.needs?.TryGetNeed<Need_Mana>();stamina=pawn?.needs?.TryGetNeed<Need_Stamina>();
            state=pawn?.GetComp<CompClassProgression>()?.State;
            magicData=pawn?.GetCompAbilityUserMagic()?.ExistingMagicData;
            mightData=pawn?.GetCompAbilityUserMight()?.ExistingMightData;
            Mana=initialMana=mana?.CurLevel??0;Stamina=initialStamina=stamina?.CurLevel??0;
            ManaMaximum=System.Math.Max(0,mana?.MaxLevel??0);StaminaMaximum=System.Math.Max(0,stamina?.MaxLevel??0);
        }
        public static GrimoireResourceDraft Capture(Pawn pawn)=>new GrimoireResourceDraft(pawn);
        private static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);

        public bool Apply(out string error)
        {
            error=null;
            var progression=pawn?.GetComp<CompClassProgression>();
            if(pawn==null||pawn.Dead||pawn.Destroyed||Scribe.mode!=LoadSaveMode.Inactive
                ||progression?.SpiritRitual!=null||SpiritRebirthState.TryGetPossessingSpirit(pawn,out _))
            {error="TM_EditorUnavailable";return false;}
            bool editMana=Mana!=initialMana,editStamina=Stamina!=initialStamina;
            if(!ReferenceEquals(state,progression?.State)||!ReferenceEquals(mana,pawn.needs?.TryGetNeed<Need_Mana>())
                ||!ReferenceEquals(magicData,pawn.GetCompAbilityUserMagic()?.ExistingMagicData)
                ||!ReferenceEquals(mightData,pawn.GetCompAbilityUserMight()?.ExistingMightData)
                ||!ReferenceEquals(stamina,pawn.needs?.TryGetNeed<Need_Stamina>())
                ||editMana&&(mana?.CurLevel!=initialMana||mana?.MaxLevel!=ManaMaximum)
                ||editStamina&&(stamina?.CurLevel!=initialStamina||stamina?.MaxLevel!=StaminaMaximum))
            {error="TM_EditorStale";return false;}
            if(editMana&&!HasMana||editStamina&&!HasStamina)
            {error="TM_EditorMissingBranch";return false;}
            if(!Finite(Mana)||!Finite(Stamina)||editMana&&(Mana<0||Mana>ManaMaximum)
                ||editStamina&&(Stamina<0||Stamina>StaminaMaximum))
            {error="TM_EditorRange";return false;}
            // Preserve an existing overcharged mana value unless explicitly edited.
            if(editMana)mana.CurLevel=Mana;
            if(editStamina)stamina.CurLevel=Stamina;
            if(ResetCooldowns)
            {
                pawn.GetCompAbilityUserMagic()?.ClearCooldownsForEditor();
                pawn.GetCompAbilityUserMight()?.ClearCooldownsForEditor();
                ResetCooldowns=false;
            }
            Mana=initialMana=mana?.CurLevel??0;Stamina=initialStamina=stamina?.CurLevel??0;
            return true;
        }
    }
}
