#if RW17
using TorannMagic.Enchantment;
using Verse;

namespace TorannMagic.Reforge
{
    internal static class FireMageEquipment
    {
        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        internal static bool TryCapture(Pawn p, out float factor)
        {
            factor = 1f;
            if (!FireMageGameplay.IsProductionBinding(PawnCareerRepository.TryGet(p))) return true;
            if (!FireMageGameplay.EffectOwnerCurrent(p, PawnCareerRepository.TryGet(p))) return false;
            float bonus = 0f;
            var apparel = p?.apparel?.WornApparel;
            if (apparel != null)
                foreach (var worn in apparel)
                {
                    var item = worn.GetComp<CompEnchantedItem>();
                    if (item?.HasEnchantment != true) continue;
                    float scale = item.MadeFromEnchantedStuff ? item.EnchantedStuff.enchantmentBonusMultiplier : 1f;
                    if (!Finite(scale) || !Finite(item.arcaneDmg)) return false;
                    bonus += item.arcaneDmg * scale;
                }
            var primary = p?.equipment?.Primary;
            var weapon = primary?.GetComp<CompEnchantedItem>();
            if (weapon?.HasEnchantment == true)
            {
                if (weapon.MadeFromEnchantedStuff)
                {
                    // Native primary enchanted-stuff branch retains only Arcalleum's explicit power bonus.
                    if (primary.Stuff?.defName == "TM_Arcalleum") bonus += .1f;
                }
                else
                {
                    if (!Finite(weapon.arcaneDmg)) return false;
                    bonus += weapon.arcaneDmg;
                }
            }
            factor = 1f + bonus;
            return ValidSnapshot(factor);
        }
        internal static bool ValidSnapshot(float factor) => Finite(factor) && factor >= 0f && Finite(64f * factor);
        internal static int NativeDamage(float amount) => amount >= int.MaxValue ? int.MaxValue : (int)System.Math.Round(amount, System.MidpointRounding.ToEven);
        internal static float ReadSnapshot(System.Xml.XmlNode node)
        {
            if (!float.TryParse(FireboltHitDescriptor.Text(node, "equipmentFactor"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value) || !ValidSnapshot(value)) throw new System.FormatException();
            return value;
        }
    }
}
#endif
