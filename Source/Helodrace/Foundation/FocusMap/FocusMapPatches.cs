using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Foundation
{
    // ---- Ticking: only the focus map and what fights on it ----

    [HarmonyPatch(typeof(Map), nameof(Map.MapPreTick))]
    internal static class Patch_FocusMap_MapPreTick
    {
        private static bool Prefix(Map __instance) => !FocusMap.IsFrozen(__instance);
    }

    [HarmonyPatch(typeof(Map), nameof(Map.MapPostTick))]
    internal static class Patch_FocusMap_MapPostTick
    {
        private static bool Prefix(Map __instance) => !FocusMap.IsFrozen(__instance);
    }

    // Anything put on a stopped map meanwhile waits with the rest of it.
    [HarmonyPatch(typeof(TickManager), nameof(TickManager.RegisterAllTickabilityFor))]
    internal static class Patch_FocusMap_Register
    {
        private static bool Prefix(Thing t)
        {
            if (GameComponent_FocusMap.ActiveMap == null || !FocusMap.IsFrozen(t.Map))
            {
                return true;
            }

            GameComponent_FocusMap.Hold(t);
            return false;
        }
    }

    [HarmonyPatch(typeof(TickManager), nameof(TickManager.DeRegisterAllTickabilityFor))]
    internal static class Patch_FocusMap_Deregister
    {
        private static bool Prefix(Thing t) => GameComponent_FocusMap.ActiveMap == null || !GameComponent_FocusMap.Drop(t);
    }

    // The site of the focus map keeps its own duties (removing the map, reporting defeated enemies).
    [HarmonyPatch(typeof(World), nameof(World.WorldTick))]
    internal static class Patch_FocusMap_WorldTick
    {
        private static bool Prefix()
        {
            Map focus = GameComponent_FocusMap.ActiveMap;
            if (focus == null)
            {
                return true;
            }

            if (focus.Parent is { Destroyed: false } parent)
            {
                parent.DoTick();
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(World), nameof(World.WorldPostTick))]
    internal static class Patch_FocusMap_WorldPostTick
    {
        private static bool Prefix() => GameComponent_FocusMap.ActiveMap == null;
    }

    [HarmonyPatch(typeof(Storyteller), nameof(Storyteller.StorytellerTick))]
    internal static class Patch_FocusMap_Storyteller
    {
        private static bool Prefix() => GameComponent_FocusMap.ActiveMap == null;
    }

    [HarmonyPatch(typeof(QuestManager), nameof(QuestManager.QuestManagerTick))]
    internal static class Patch_FocusMap_Quests
    {
        private static bool Prefix()
        {
            if (GameComponent_FocusMap.ActiveMap == null)
            {
                return true;
            }

            Current.Game.GetComponent<GameComponent_FocusMap>().OwnerQuest?.QuestTick();
            return false;
        }
    }

    /// <summary>Whether an offer has expired is read off the clock, not ticked, so a waiting offer reads the time at
    /// which the engagement began until its deadline is moved.</summary>
    [HarmonyPatch(typeof(Quest), nameof(Quest.TicksUntilExpiry), MethodType.Getter)]
    internal static class Patch_FocusMap_QuestExpiry
    {
        private static void Postfix(Quest __instance, ref int __result)
        {
            if (GameComponent_FocusMap.ActiveMap != null && __instance != GameComponent_FocusMap.RunningQuest && __instance.acceptanceExpireTick != -1)
            {
                __result = Math.Max(__instance.acceptanceExpireTick - Math.Max(GameComponent_FocusMap.StoodSince, __instance.appearanceTick), 0);
            }
        }
    }

    [HarmonyPatch(typeof(TransportShipManager), nameof(TransportShipManager.ShipObjectsTick))]
    internal static class Patch_FocusMap_Ships
    {
        private static bool Prefix(TransportShipManager __instance)
        {
            if (GameComponent_FocusMap.ActiveMap == null)
            {
                return true;
            }

            List<TransportShip> ships = __instance.AllTransportShips;
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                Map map = ships[i].shipThing?.MapHeld;
                if (map != null && !FocusMap.IsFrozen(map))
                {
                    ships[i].Tick();
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(GameComponentUtility), nameof(GameComponentUtility.GameComponentTick))]
    internal static class Patch_FocusMap_GameComponents
    {
        private static bool Prefix()
        {
            if (GameComponent_FocusMap.ActiveMap == null)
            {
                return true;
            }

            List<GameComponent> components = Current.Game.components;
            for (int i = 0; i < components.Count; i++)
            {
                if (FocusMap.Waits(components[i]))
                {
                    continue;
                }

                try
                {
                    components[i].GameComponentTick();
                }
                catch (Exception e)
                {
                    Log.Error(e.ToString());
                }
            }

            return false;
        }
    }

    // ---- Speed ----

    // The engine's own way of holding normal speed: covers every speed source and strikes out the faster buttons.
    [HarmonyPatch(typeof(TimeSlower), nameof(TimeSlower.ForcedNormalSpeed), MethodType.Getter)]
    internal static class Patch_FocusMap_ForcedSpeed
    {
        private static void Postfix(ref bool __result) => __result |= GameComponent_FocusMap.ActiveMap != null;
    }

    [HarmonyPatch(typeof(TickManager), nameof(TickManager.CurTimeSpeed), MethodType.Setter)]
    internal static class Patch_FocusMap_SetSpeed
    {
        private static void Prefix(ref TimeSpeed value)
        {
            if (GameComponent_FocusMap.ActiveMap != null
                && (value > TimeSpeed.Normal || value == TimeSpeed.Paused && !GameComponent_FocusMap.PauseAllowed))
            {
                value = TimeSpeed.Normal;
            }
        }
    }

    [HarmonyPatch(typeof(TickManager), nameof(TickManager.TogglePaused))]
    internal static class Patch_FocusMap_TogglePaused
    {
        private static bool Prefix(TickManager __instance)
        {
            if (GameComponent_FocusMap.ActiveMap == null || GameComponent_FocusMap.PauseAllowed
                || __instance.CurTimeSpeed == TimeSpeed.Paused)
            {
                return true;
            }

            Messages.Message("HD_FocusMap_NoPause".Translate(), MessageTypeDefOf.RejectInput, false);
            return false;
        }
    }

    // ---- View ----

    internal static class FocusMapView
    {
        /// <summary>True, with a message, when the view must stay on the focus map.</summary>
        public static bool Refuses(Map map)
        {
            if (!FocusMap.IsFrozen(map) || !Find.Maps.Contains(FocusMap.ActiveMap))
            {
                return false;
            }

            Refuse();
            return true;
        }

        public static void Refuse() => Messages.Message("HD_FocusMap_ViewLocked".Translate(), MessageTypeDefOf.RejectInput, false);
    }

    [HarmonyPatch(typeof(Game), nameof(Game.CurrentMap), MethodType.Setter)]
    internal static class Patch_FocusMap_CurrentMap
    {
        private static bool Prefix(Map value) => !FocusMapView.Refuses(value);
    }

    [HarmonyPatch(typeof(CameraJumper), "TryJumpInternal", new[] { typeof(IntVec3), typeof(Map), typeof(CameraJumper.MovementMode) })]
    internal static class Patch_FocusMap_Jump
    {
        private static bool Prefix(Map map) => !FocusMapView.Refuses(map);
    }

    [HarmonyPatch(typeof(CameraJumper), "TrySelectInternal", new[] { typeof(Thing) })]
    internal static class Patch_FocusMap_Select
    {
        // TryJumpAndSelect has already shown the message.
        private static bool Prefix(Thing thing) => !FocusMap.IsFrozen(thing.Map);
    }

    [HarmonyPatch(typeof(CameraJumper), nameof(CameraJumper.TryShowWorld))]
    internal static class Patch_FocusMap_ShowWorld
    {
        private static bool Prefix(ref bool __result)
        {
            if (!FocusMap.Active)
            {
                return true;
            }

            FocusMapView.Refuse();
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(MainButtonWorker_ToggleWorld), nameof(MainButtonWorker_ToggleWorld.Activate))]
    internal static class Patch_FocusMap_WorldButton
    {
        private static bool Prefix()
        {
            if (!FocusMap.Active)
            {
                return true;
            }

            FocusMapView.Refuse();
            return false;
        }
    }

    // ---- The focus map is closed ----

    [HarmonyPatch(typeof(Game), nameof(Game.DeinitAndRemoveMap))]
    internal static class Patch_FocusMap_MapRemoved
    {
        private static void Prefix(Map map)
        {
            if (map != null && map == FocusMap.ActiveMap)
            {
                FocusMap.End(FocusMapEndReason.MapRemoved);
            }
        }
    }

    public sealed class Alert_FocusMap : Alert
    {
        public Alert_FocusMap() => defaultPriority = AlertPriority.Medium;

        public override string GetLabel() => "HD_FocusMap_Alert".Translate();
        public override TaggedString GetExplanation() => "HD_FocusMap_AlertDesc".Translate();
        public override AlertReport GetReport() => FocusMap.Active;
    }
}
