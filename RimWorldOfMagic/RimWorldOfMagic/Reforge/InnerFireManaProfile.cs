#if RW17
using Verse;
namespace TorannMagic.Reforge
{
    // A frozen owned base, never the equipped/current native coefficient. No balance is saved here.
    internal sealed class InnerFireManaProfile : IExposable
    {
        internal const string Id = "InnerFire.mana.ordinary-adult.v1";
        internal const float Base = 1f;
        int schema = 1, baseMilli = 1000;
        string profileId = Id, lineage, registration, provider, providerVersion;
        bool invalid;
        public InnerFireManaProfile() { }
        internal static InnerFireManaProfile Create(CareerProviderBinding b) => new InnerFireManaProfile
        { lineage = b.LineageId, registration = b.RegistrationId, provider = b.ProviderId, providerVersion = b.ProviderVersion };
        internal bool Matches(CareerProviderBinding b) => !invalid && schema == 1 && baseMilli == 1000 && profileId == Id
            && b != null && b.IsValid && b.FamilyId == "InnerFire" && lineage == b.LineageId
            && registration == b.RegistrationId && provider == b.ProviderId && providerVersion == b.ProviderVersion;
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");
            ReforgeScalar.Look(ref schema,"schema",0,ref invalid);
            ReforgeScalar.Look(ref baseMilli,"baseMilli",0,ref invalid);
            ReforgeScalar.Text(ref profileId,"profileId",false,ref invalid);
            ReforgeScalar.Text(ref lineage,"lineage",false,ref invalid);
            ReforgeScalar.Text(ref registration,"registration",false,ref invalid);
            ReforgeScalar.Text(ref provider,"provider",false,ref invalid);
            ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
                invalid |= schema != 1 || baseMilli != 1000 || profileId != Id;
        }
    }
}
#endif
