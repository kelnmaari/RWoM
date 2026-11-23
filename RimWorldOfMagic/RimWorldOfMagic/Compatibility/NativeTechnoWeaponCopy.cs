using Verse;

namespace TorannMagic.Compatibility
{
    public interface INativeTechnoWeaponCopy
    {
        bool Supports(ThingDef definition);
        bool IsCopy(Thing weapon);
        ThingWithComps Create(Thing source, int power);
    }

    public static class NativeTechnoWeaponCopy
    {
        internal static INativeTechnoWeaponCopy Provider { get; private set; }

        public static void Register(INativeTechnoWeaponCopy provider) => Provider = provider;

        public static bool IsCopy(Thing weapon) => weapon != null &&
            (weapon.TryGetComp<CompTechnoWeaponCopy>() != null || Provider?.IsCopy(weapon) == true);
    }
}
