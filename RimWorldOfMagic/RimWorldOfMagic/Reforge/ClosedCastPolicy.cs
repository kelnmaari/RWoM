#if RW17
namespace TorannMagic.Reforge
{
    // Authored identities only: neither callers nor saved durations select a price.
    internal static class ClosedCastPolicy
    {
        internal const string Firebreak = "InnerFire.Firebreak", EmberWrit = "InnerFire.EmberWrit", Firebolt = "InnerFire.Firebolt", Fireball = "InnerFire.Fireball";
        internal static bool TryGet(string ability, out float fraction, out int cooldown)
        {
            fraction = 0; cooldown = 0;
            if (ability == Firebreak) { fraction = .20f; cooldown = 1800; return true; }
            if (ability == EmberWrit) { fraction = .25f; cooldown = 2400; return true; }
            if (ability == Firebolt) { fraction = .15f; cooldown = 240; return true; }
            if (ability == Fireball) { fraction = .50f; cooldown = 1200; return true; }
            return false;
        }
    }
}
#endif
