#if RW17
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    // Task3 native owner/resource prerequisites only; this is not whole-class release readiness.
    internal static class PriestLoadedContract
    {
        internal static bool Valid()
        {
            var t=DefDatabase<TraitDef>.GetNamedSilentFail("Priest");
            var n=DefDatabase<NeedDef>.GetNamedSilentFail("TM_Mana");
            return t?.modContentPack?.PackageId?.ToLowerInvariant()==FireMageGameplay.PackageId
                && t==TorannMagicDefOf.Priest && t.degreeDatas?.Count==1 && t.degreeDatas[0].degree==0
                && (t.disabledWorkTags & WorkTags.Violent)!=0
                && n?.modContentPack?.PackageId?.ToLowerInvariant()==FireMageGameplay.PackageId && n.needClass==typeof(Need_Mana);
        }
        internal static bool NativeBody(Pawn p)=>p!=null && p.thingIDNumber>0 && !p.Destroyed && !p.Dead && FireMageLoadedContract.NativeBody(p);
        internal static bool NativePawn(Pawn p)=>NativeBody(p) && FireMageLoadedContract.NativePawn(p);
    }
}
#endif
