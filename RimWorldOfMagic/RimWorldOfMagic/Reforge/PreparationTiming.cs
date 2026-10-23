#if RW17
using System;
using System.Xml;
namespace TorannMagic.Reforge
{
    internal static class PreparationTiming
    {
        internal static bool Valid(int now, int start, int duration, int toil, int remaining)
        {
            if (now < start || now > start + duration) return false;
            int elapsed = now - start;
            if (toil == 0) { int spent = duration - remaining; return remaining >= -1 && remaining <= duration && spent >= elapsed && spent <= elapsed + 1; }
            return toil == 1 && elapsed >= duration - 1 && remaining >= -1 && remaining <= 0;
        }
        internal static float Progress(int now, int start, int duration, int toil, int remaining)
        {
            float elapsed = (now - start) / (float)duration;
            return Math.Max(0f, Math.Min(1f, toil == 0 ? Math.Min(elapsed, 1f - remaining / (float)duration) : elapsed));
        }
        internal static bool NativeDelayShape(XmlNode parent)
        {
            try {
                FireboltHitDescriptor.Integer(parent, "curToilIndex");
                if (parent.SelectNodes("ticksLeftThisToil").Count != 0) FireboltHitDescriptor.Integer(parent, "ticksLeftThisToil");
                return true;
            } catch (FormatException) { return false; }
        }
    }
}
#endif
