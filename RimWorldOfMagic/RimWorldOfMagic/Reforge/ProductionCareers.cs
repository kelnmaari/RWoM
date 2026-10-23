#if RW17
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    // Closed routing at shared native boundaries. A reserved partial identity is still a claim.
    internal static class ProductionCareers
    {
        internal static bool IsProductionBinding(PawnCareerArchive a)
            => FireMageGameplay.IsProductionBinding(a) || PriestGameplay.IsProductionBinding(a);
        internal static bool CurrentEvidence(PawnCareerArchive a, CareerRegistry registry, string mode, out string reason)
        {
            var b=a?.Binding;
            if (!IsProductionBinding(a)) { reason=null; return true; }
            if (b?.FamilyId=="InnerFire" && FireMageGameplay.IsProductionIdentity(b.RegistrationId,b.ProviderId,b.ProviderVersion))
                return FireMageGameplay.CurrentEvidence(a,registry,mode,out reason);
            if (b?.FamilyId=="Priest" && PriestGameplay.IsProductionIdentity(b.RegistrationId,b.ProviderId,b.ProviderVersion))
                return PriestGameplay.CurrentEvidence(a,registry,mode,out reason);
            reason="The reserved production identity is mixed, partial or unsupported."; return false;
        }
        internal static CareerSelector[] Selectors(Pawn p)
        {
            if (p?.story?.traits?.allTraits==null) return new CareerSelector[0];
            var result=new List<CareerSelector>();
            foreach(var t in p.story.traits.allTraits)
            {
                if(t?.def==null)continue;
                bool custom=TM_ClassUtility.CustomClasses?.Any(c=>c.classTrait==t.def)==true;
                if(custom || FireMageLoadedContract.NativeClassNames.Contains(t.def.defName))
                    result.Add(new CareerSelector(t.def.modContentPack?.PackageId??"unknown.package",t.def.defName,t.Degree));
            }
            return result.ToArray();
        }
        internal static bool BlocksClassic(Pawn p)=>FireMageGameplay.BlocksClassic(p) || PriestGameplay.BlocksClassic(p);
        internal static void ObserveArchive(Pawn p,PawnCareerArchive a)
        { FireMageGameplay.ObserveArchive(p,a); PriestGameplay.ObserveArchive(p,a); }
        internal static void OfferStartingCareer(Pawn p)
        { FireMageGameplay.OfferStartingCareer(p); PriestGameplay.OfferStartingCareer(p); }
        internal static void OfferNewPlayerCareer(Pawn p)
        { FireMageGameplay.OfferNewPlayerCareer(p); PriestGameplay.OfferNewPlayerCareer(p); }
        internal static bool Initialize(Pawn p)
            => PriestGameplay.IsProductionBinding(PawnCareerRepository.TryGet(p)) ? PriestGameplay.Initialize(p)
                : FireMageGameplay.Initialize(p) || PriestGameplay.Initialize(p);
        internal static void InitializePending(Pawn p)
        { FireMageGameplay.InitializePending(p); PriestGameplay.InitializePending(p); }
        internal static void IdentityChanged(Pawn p)
        { FireMageGameplay.IdentityChanged(p); PriestGameplay.IdentityChanged(p); }
        internal static bool SuppressClassStats(Trait t)
        {
            if(t?.def?.modContentPack?.PackageId?.ToLowerInvariant()!=FireMageGameplay.PackageId || t.Degree!=0)return false;
            return (t.def.defName=="InnerFire" || t.def.defName=="Priest") && BlocksClassic(t.pawn);
        }
    }
}
#endif
