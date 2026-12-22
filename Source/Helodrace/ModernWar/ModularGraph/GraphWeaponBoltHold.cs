using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Bolt hold-open of an equipped graph rifle. When the last round in the magazine is fired the follower lifts the
    /// bolt catch, and the carrier, run back by the gas, comes forward only until the bolt face meets the catch
    /// (<see cref="GraphWeaponAnimator.HoldOpenTravel"/>). It stays there, chamber empty and hammer cocked, until the
    /// bolt is released: by a reload clip's <c>BoltRelease</c> event, or once the magazine holds rounds again.
    /// Only rifles whose magazine count is known (personal reloading or an ammunition integration) lock open.
    /// </summary>
    public sealed class GraphWeaponBoltHold
    {
        private bool heldOpen;
        private bool checkAfterShot;

        /// <summary>The carrier is held back on the bolt catch.</summary>
        public bool HeldOpen => heldOpen;

        /// <summary>A round was fired; whether it was the last is decided once the magazine count has followed the shot.</summary>
        public void Shot() => checkAfterShot = true;

        /// <summary>The bolt catch was pressed or the carrier was charged: the carrier runs home.</summary>
        public void Release()
        {
            heldOpen = false;
            checkAfterShot = false;
        }

        /// <summary>
        /// Brings the state up to the magazine count. The shot and the count can be reported in either order within the
        /// tick, so the shot is judged here (when the rifle is drawn or saved), not when it is reported.
        /// </summary>
        public void Update(CompGraphModularWeapon comp)
        {
            int? rounds = comp.LoadedRounds;
            if (checkAfterShot)
            {
                checkAfterShot = false;
                if (rounds == 0 && (comp.Performance?.HasGas ?? false))
                {
                    bool newlyHeld = !heldOpen;
                    heldOpen = true;
                    if (newlyHeld && comp.Frame?.ejectsClipOnEmpty == true)
                        comp.NotifyClipEject();
                }
            }
            // A full magazine came in without a clip to press the catch (no clip fits, or the rifle was off screen).
            if (heldOpen && rounds > 0 && GraphWeaponAnimPlayer.Playing(comp)?.kind != GraphAnimKind.Reload) heldOpen = false;
        }

        public void Expose(CompGraphModularWeapon comp)
        {
            if (Scribe.mode == LoadSaveMode.Saving) Update(comp);
            Scribe_Values.Look(ref heldOpen, "graphBoltHeldOpen");
        }
    }
}
