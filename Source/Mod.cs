using Verse;

namespace OMWMugShots
{
    public class OMWMugShotsMod : Mod
    {
        public OMWMugShotsMod(ModContentPack content) : base(content)
        {
            Log.Message($"[{content.Name}] loaded.");
        }
    }
}
