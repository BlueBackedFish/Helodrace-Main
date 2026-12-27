using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Foundation
{
    public enum FocusMapEndReason
    {
        /// <summary>Ended by its owner through <see cref="FocusMap.End"/>.</summary>
        Completed,
        /// <summary>No living player pawn is left on the focus map.</summary>
        PlayerPawnsGone,
        /// <summary>The focus map is gone, or was missing after loading.</summary>
        MapRemoved,
        /// <summary>Released by the debug action.</summary>
        Emergency
    }

    public sealed class FocusMapOptions
    {
        public bool allowPause = true;
        /// <summary>The quest that runs the engagement: the only quest that keeps ticking. Its parts that implement
        /// <see cref="IFocusMapListener"/> hear about the end, also after a save and load.</summary>
        public Quest ownerQuest;
        /// <summary>Return the view to the map shown before the engagement when it ends.</summary>
        public bool restoreView = true;
        /// <summary>How many times slower than at home hunger, tiredness and the other needs except mood change. At 12,
        /// ten minutes of fighting cost what a little over an hour costs at home.</summary>
        public int needsSlowdown = 12;
    }

    /// <summary>Implemented by quest parts of the owner quest.</summary>
    public interface IFocusMapListener
    {
        void Notify_FocusMapEnded(Map map, FocusMapEndReason reason);
    }

    /// <summary>
    /// A map the game concentrates on: speed is held at normal, every other map, the world, the storyteller and all
    /// other quests stand still, and the view stays on the focus map. How time is handled and what it cannot cover:
    /// Docs/FocusMap.md.
    /// </summary>
    public static class FocusMap
    {
        public static event Action<Map> Started;
        public static event Action<Map, FocusMapEndReason> Ended;

        /// <summary>Game components that only serve the colony, the economy or the world and wait with them.</summary>
        private static readonly HashSet<Type> pausedComponents = new HashSet<Type>
        {
            typeof(GameComponent_HighContact), typeof(GameComponent_VesenicaCompanies),
            typeof(Economy.GameComponent_CommercialUnionProtection), typeof(Economy.GameComponent_CompanyRelations),
            typeof(Economy.GameComponent_Loans), typeof(Economy.GameComponent_StarterSupplyCaravan),
            typeof(GameComponent_HDLongRangeFire), typeof(Questlines.GameComponent_Questlines), typeof(ResearchUI.ResearchQueue)
        };

        private static GameComponent_FocusMap Component => Current.Game?.GetComponent<GameComponent_FocusMap>();

        public static bool Active => GameComponent_FocusMap.ActiveMap != null;
        public static Map ActiveMap => GameComponent_FocusMap.ActiveMap;

        /// <summary>True while an engagement runs elsewhere: the map does not tick and cannot be viewed.</summary>
        public static bool IsFrozen(Map map)
        {
            Map focus = GameComponent_FocusMap.ActiveMap;
            return focus != null && map != null && map != focus && !(map.Parent is PocketMapParent pocket && pocket.sourceMap == focus);
        }

        /// <summary>Starts an engagement on a generated map. Refused while another one runs.</summary>
        public static bool TryBegin(Map map, FocusMapOptions options = null)
        {
            if (map == null || Active || Current.ProgramState != ProgramState.Playing || !Find.Maps.Contains(map))
            {
                return false;
            }

            Component.Begin(map, options ?? new FocusMapOptions());
            Raise(() => Started?.Invoke(map));
            return true;
        }

        /// <summary>Ends the engagement and lets everything else run again. Safe to call when none runs.</summary>
        public static bool End(FocusMapEndReason reason = FocusMapEndReason.Completed)
        {
            GameComponent_FocusMap component = Component;
            Map map = ActiveMap;
            if (component == null || map == null)
            {
                return false;
            }

            List<IFocusMapListener> listeners = component.OwnerQuest?.PartsListForReading.OfType<IFocusMapListener>().ToList();
            component.Release();
            if (listeners != null)
            {
                foreach (IFocusMapListener listener in listeners)
                {
                    Raise(() => listener.Notify_FocusMapEnded(map, reason));
                }
            }

            Raise(() => Ended?.Invoke(map, reason));
            return true;
        }

        static FocusMap()
        {
            // Not in every checkout yet, so it is found by name.
            Type frontier = GenTypes.GetTypeInAnyAssembly("Helodrace.Questlines.GameComponent_FrontierProgram");
            if (frontier != null)
            {
                pausedComponents.Add(frontier);
            }
        }

        /// <summary>Makes a game component wait during engagements.</summary>
        public static void PauseComponentDuringFocus(Type type) => pausedComponents.Add(type);

        internal static bool Waits(GameComponent component) => pausedComponents.Contains(component.GetType());

        // A failing listener must not leave the rest of the game stopped.
        private static void Raise(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log.Error("[Helodrace] Focus map listener failed: " + e);
            }
        }
    }
}
