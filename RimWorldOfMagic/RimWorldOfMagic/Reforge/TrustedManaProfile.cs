#if RW17
namespace TorannMagic.Reforge
{
    // Closed runtime view; old concrete serialized InnerFire type and slot stay unchanged.
    internal sealed class TrustedManaProfile
    {
        internal readonly string Family;
        readonly InnerFireManaProfile fire;
        readonly PriestManaProfile priest;
        TrustedManaProfile(InnerFireManaProfile value){fire=value;Family="InnerFire";}
        TrustedManaProfile(PriestManaProfile value){priest=value;Family="Priest";}
        internal float Base=>Family=="InnerFire"?InnerFireManaProfile.Base:PriestManaProfile.Base;
        internal bool Matches(PawnCareerArchive a)=>a!=null && (Family=="InnerFire"
            ? fire!=null && ReferenceEquals(a.ManaProfile,fire) && a.PriestManaProfile==null && fire.Matches(a.Binding)
            : priest!=null && ReferenceEquals(a.PriestManaProfile,priest) && !a.HasFireMagePayload && priest.Matches(a.Binding));
        internal static TrustedManaProfile Read(PawnCareerArchive a)=>a?.Binding?.FamilyId=="InnerFire" && a.ManaProfile!=null
            ? new TrustedManaProfile(a.ManaProfile) : a?.Binding?.FamilyId=="Priest" && a.PriestManaProfile!=null ? new TrustedManaProfile(a.PriestManaProfile) : null;
        internal static void Attach(PawnCareerArchive a)
        {
            if(a.Binding.FamilyId=="InnerFire")a.AttachManaProfile(InnerFireManaProfile.Create(a.Binding));
            else if(a.Binding.FamilyId=="Priest")a.AttachPriestManaProfile(PriestManaProfile.Create(a.Binding));
        }
    }
}
#endif
