#if RW17
namespace TorannMagic.Reforge
{
    internal static class PriestCastPolicy
    {
        internal const string AdvancedHeal="Priest.AdvancedHeal", HealingCircle="Priest.HealingCircle", Purify="Priest.Purify";
        internal const string Triage="Priest.Triage",Ward="Priest.Ward",Vigil="Priest.Vigil";
        internal static bool TryGet(string id,out float fraction,out int cooldown)
        {
            fraction=0f;cooldown=0;PriestCoreKind kind;
            if(id==Triage || id==Ward || id==Vigil){PriestOwnedCastPolicy.TryGet(id==Triage?PriestCastKind.Triage:id==Ward?PriestCastKind.Ward:PriestCastKind.Vigil,out var owned);fraction=owned.ManaFraction;cooldown=owned.CooldownTicks;return true;}
            switch(id){case AdvancedHeal:kind=PriestCoreKind.AdvancedHeal;break;case HealingCircle:kind=PriestCoreKind.HealingCircle;break;case Purify:kind=PriestCoreKind.Purify;break;default:return false;}
            // Pricing is rank/potency independent. This local descriptor never escapes as an effect plan or A capture.
            var policy=PriestCorePolicy.Create(kind,0,0,1f);fraction=policy.ManaFraction;cooldown=policy.CooldownTicks;return true;
        }
    }
}
#endif
