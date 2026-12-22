using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Runs the pure calculations behind generated weapon effects (report samples, flash, smoke and picture pixels) off the
    /// main thread. A calculation reads only values that no longer change; the game's textures, clips and things are touched
    /// on the main thread, which collects the finished result later instead of waiting for it.
    /// </summary>
    public static class GraphBackground
    {
        private static readonly int MaxWorkers = Math.Clamp(Environment.ProcessorCount / 4, 1, 3);
        private static readonly Queue<Work> urgent = new Queue<Work>(), waiting = new Queue<Work>();
        private static int workers;

        public abstract class Work
        {
            private int claimed;

            /// <summary>Calculates on this thread unless another one already took the work.</summary>
            internal bool TryRun()
            {
                if (Interlocked.Exchange(ref claimed, 1) != 0) return false;
                Calculate();
                return true;
            }

            protected abstract void Calculate();
        }

        public sealed class Work<T> : Work
        {
            private readonly Func<T> calculate;
            private readonly TaskCompletionSource<T> completion = new TaskCompletionSource<T>();

            internal Work(Func<T> calculate) => this.calculate = calculate;

            /// <summary>Finished with a result.</summary>
            public bool Done => completion.Task.IsCompletedSuccessfully;
            public bool Failed => completion.Task.IsFaulted;

            /// <summary>The result; calculated here if no worker has started it, otherwise waited for.</summary>
            public T Result()
            {
                TryRun();
                return completion.Task.GetAwaiter().GetResult();
            }

            protected override void Calculate()
            {
                try { completion.SetResult(calculate()); }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                    Log.Error("[Helodrace] Generating a weapon effect failed: " + ex);
                }
            }
        }

        public static Work<T> Start<T>(Func<T> calculate, bool first = false)
        {
            var work = new Work<T>(calculate);
            Enqueue(work, first);
            return work;
        }

        /// <summary>Moves work that is needed now ahead of work prepared in advance.</summary>
        public static void Hurry(Work work) => Enqueue(work, true);

        private static void Enqueue(Work work, bool first)
        {
            lock (urgent)
            {
                (first ? urgent : waiting).Enqueue(work);
                if (workers >= MaxWorkers) return;
                workers++;
            }
            Task.Run(Drain);
        }

        private static void Drain()
        {
            while (true)
            {
                Work work;
                lock (urgent)
                {
                    if (!urgent.TryDequeue(out work) && !waiting.TryDequeue(out work))
                    {
                        workers--;
                        return;
                    }
                }
                work.TryRun();
            }
        }
    }

    /// <summary>Collects finished background work every frame, also while the game is paused.</summary>
    public sealed class GameComponent_GraphBackground : GameComponent
    {
        public GameComponent_GraphBackground(Game game) { }

        public override void GameComponentUpdate()
        {
            GraphGunshotAudio.PlayFinished();
            GraphWeaponImage.CollectFinished();
            GraphDeferredTexture.CollectFinished();
        }
    }

    /// <summary>A gun that starts aiming has its report, flash and smoke prepared before the shot.</summary>
    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    public static class Patch_Verb_PrepareGraphShot
    {
        [HarmonyPostfix]
        public static void Postfix(Verb __instance, bool __result)
        {
            if (!__result || __instance.IsMeleeAttack || __instance is Verb_ShootModularUnderbarrel) return;
            ThingWithComps equipment = __instance.EquipmentSource;
            if (equipment == null) return;
            CompGraphModularWeapon comp = equipment.GetComp<CompGraphModularWeapon>();
            if (comp?.Frame != null)
            {
                GraphGunshotAudio.Prepare(comp.GunshotSettings, comp.GunshotKey);
                GraphMuzzleFx.For(GraphMuzzleSettings.From(comp)).Prepare();
                return;
            }
            ProceduralGunfireExtension gunfire = equipment.def.GetModExtension<ProceduralGunfireExtension>();
            if (gunfire == null) return;
            GraphGunshotAudio.Prepare(gunfire.Gunshot, gunfire.GunshotKey);
            gunfire.MuzzleSet.Prepare();
        }
    }
}
