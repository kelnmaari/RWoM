using Verse;

namespace TorannMagic
{
    internal sealed class WikiEntry
    {
        public readonly string Title;
        public readonly string Body;
        public readonly ThingDef Icon;

        public WikiEntry(string title, string body, ThingDef icon = null)
        {
            Title = title;
            Body = body;
            Icon = icon;
        }
    }
}
