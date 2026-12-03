using Verse;

namespace Helodrace
{
    // Marks apparel carried on the back as one load (backpack radios, crew-served
    // weapon loads). Helodrace itself keeps the authored layers and body groups;
    // an integration that adds its own back layer (a backpack mod) reads this
    // marker to decide in one place how back loads and its backpacks combine.
    public sealed class BackGearExtension : DefModExtension
    {
    }
}
