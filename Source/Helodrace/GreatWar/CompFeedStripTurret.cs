using RimWorld;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using NativeColor = Waylith.Math.Color;
using Quaternion = System.Numerics.Quaternion;
using Verse;

namespace Helodrace
{
    public class CompProperties_FeedStripTurret : CompProperties, ITurretGhostLayers
    {
        public string lowerTexPath;
        public string upperTexPath;
        /// <summary>Strip pictures are this path plus the two-digit number of rounds already fired from the strip.</summary>
        public string stripTexPath;
        public float drawSize = 1f;
        public UnityEngine.Vector2 stripDrawSize = new UnityEngine.Vector2(1f, 0.25f);
        /// <summary>Centre of a full strip from the traverse axis, right and forward of the bore.</summary>
        public UnityEngine.Vector2 stripOffset;
        public float stripPitch = 0.02f;
        public int stripRounds = 24;
        public int stepTicks = 4;
        public int ejectTicks = 16;
        public int insertTicks = 26;
        /// <summary>How far a spent strip leaves to the right and a new one arrives from the left.</summary>
        public float changeDistance = 0.4f;

        public CompProperties_FeedStripTurret()
        {
            compClass = typeof(CompFeedStripTurret);
        }

        public string StripTexture(int fired) => stripTexPath + fired.ToString("00");

        public void DrawGhostLayers(ThingDef def, Vector3 center, Rot4 rot, NativeColor ghostCol)
        {
            float angle = rot.AsAngle;
            TurretGhostUtility.DrawLayer(ref center, lowerTexPath, angle, drawSize, ghostCol);
            TurretGhostUtility.DrawLayer(ref center, upperTexPath, angle, drawSize, ghostCol);
        }
    }

    /// <summary>
    /// Draws a strip-fed gun as three layers: tray, feed strip and receiver. Each shot moves the strip one round
    /// to the right; the spent strip leaves on that side and the crew pushes the next one in from the left.
    /// </summary>
    public class CompFeedStripTurret : ThingComp
    {
        private const int Idle = -99999;

        private int rounds;
        private int lastShotTick = Idle;
        private int changeTick = Idle;
        private bool spentStripLeaves;
        private Material lowerMaterial;
        private Material upperMaterial;
        private Material[] stripMaterials;

        private CompProperties_FeedStripTurret Props => (CompProperties_FeedStripTurret)props;

        /// <summary>Rounds left on the strip in the gun.</summary>
        public int RoundsOnStrip => rounds;

        /// <summary>Strip movement from its full position, in tiles to the right.</summary>
        public float StripTravel
        {
            get
            {
                float travel = (Props.stripRounds - rounds) * Props.stripPitch;
                int age = Find.TickManager.TicksGame - lastShotTick;
                if (age >= 0 && age < Props.stepTicks)
                    travel -= Props.stripPitch * (1f - age / (float)Props.stepTicks);
                return travel;
            }
        }

        public bool ChangingStrip => ChangeAge < Props.ejectTicks + Props.insertTicks;

        private int ChangeAge
        {
            get
            {
                int age = Find.TickManager.TicksGame - changeTick;
                return age < 0 ? int.MaxValue : age;
            }
        }

        // Without a fuel comp (an integration that keeps ammunition in the gun) strips are only counted by shots.
        private int Available
        {
            get
            {
                CompRefuelable ammunition = parent.GetComp<CompRefuelable>();
                return ammunition == null ? Props.stripRounds : (int)ammunition.Fuel;
            }
        }

        public void NotifyShotFired()
        {
            if (rounds > 0) rounds--;
            lastShotTick = Find.TickManager.TicksGame;
            changeTick = Idle;
        }

        public override void CompTick()
        {
            base.CompTick();
            int available = Available;
            if (rounds > available) rounds = available;
            if (rounds > 0 || available <= 0) return;
            // The last step of the old strip finishes before it is thrown clear.
            int now = Find.TickManager.TicksGame;
            if (now - lastShotTick < Props.stepTicks) return;
            spentStripLeaves = lastShotTick != Idle;
            rounds = System.Math.Min(Props.stripRounds, available);
            changeTick = spentStripLeaves ? now : now - Props.ejectTicks;
        }

        public override void PostDraw()
        {
            base.PostDraw();
            TurretTop top = AnimatedTurretUtility.Top(parent);
            if (top == null) return;

            Quaternion rotation = Quaternion.AngleAxis(top.CurRotation, Vector3.UnitY);
            Vector3 center = parent.DrawPos.ToNative();
            center.Y = AltitudeLayer.BuildingOnTop.AltitudeFor();
            Vector2 body = new Vector2(Props.drawSize, Props.drawSize);
            Draw(center, rotation, body, lowerMaterial ??= MaterialPool.MatFrom(Props.lowerTexPath, ShaderDatabase.Cutout));
            DrawStrip(center + Vector3.UnitY * 0.001f, rotation);
            Draw(center + Vector3.UnitY * 0.002f, rotation, body, upperMaterial ??= MaterialPool.MatFrom(Props.upperTexPath, ShaderDatabase.Cutout));
        }

        private void DrawStrip(Vector3 center, Quaternion rotation)
        {
            int age = ChangeAge;
            if (age < Props.ejectTicks)
            {
                if (!spentStripLeaves) return;
                float gone = age / (float)Props.ejectTicks;
                DrawStripAt(center, rotation, Props.stripRounds, Props.stripRounds * Props.stripPitch + gone * Props.changeDistance, 1f - gone * gone);
                return;
            }

            if (rounds <= 0)
            {
                // Out of ammunition: the empty strip stays in the gun until the crew has another.
                if (lastShotTick != Idle) DrawStripAt(center, rotation, Props.stripRounds, StripTravel, 1f);
                return;
            }

            float left = 0f, alpha = 1f;
            if (age < Props.ejectTicks + Props.insertTicks)
            {
                float arrived = (age - Props.ejectTicks) / (float)Props.insertTicks;
                left = (1f - arrived) * (1f - arrived) * Props.changeDistance;
                alpha = System.Math.Min(1f, arrived * 3f);
            }
            DrawStripAt(center, rotation, Props.stripRounds - rounds, StripTravel - left, alpha);
        }

        private void DrawStripAt(Vector3 center, Quaternion rotation, int fired, float travel, float alpha)
        {
            Material material = StripMaterial(fired);
            if (alpha < 1f) material = FadedMaterialPool.FadedVersionOf(material, alpha);
            Vector3 offset = new Vector3(Props.stripOffset.x + travel, 0f, Props.stripOffset.y);
            Draw(center + Vector3.Transform(offset, rotation), rotation, new Vector2(Props.stripDrawSize.x, Props.stripDrawSize.y), material);
        }

        private Material StripMaterial(int fired)
        {
            stripMaterials ??= new Material[Props.stripRounds + 1];
            return stripMaterials[fired] ??= MaterialPool.MatFrom(Props.StripTexture(fired), ShaderDatabase.Transparent);
        }

        private static void Draw(Vector3 position, Quaternion rotation, Vector2 size, Material material)
        {
            Vector3 scale = new Vector3(size.X, 1f, size.Y);
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(position, rotation, scale).ToGame(), material, 0);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref rounds, "feedStripRounds");
        }
    }
}
