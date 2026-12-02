using System;

namespace Helodrace.Ballistics
{
    /// <summary>The blast load on a person inside (or outside) a room, and what a thermobaric fill adds.</summary>
    public readonly struct InteriorBlastLoad
    {
        /// <summary>Free-field incident overpressure at the person, kPa (Kingery-Bulmash).</summary>
        public readonly float IncidentKPa;
        /// <summary>First shock with wall reflection inside the room, kPa (0 outdoors).</summary>
        public readonly float ReflectedKPa;
        /// <summary>Quasi-static gas pressure of the whole room, kPa (0 outdoors).</summary>
        public readonly float QuasiStaticKPa;
        /// <summary>Share of the quasi-static load the person takes before the room vents (0..1).</summary>
        public readonly float VentShare;
        /// <summary>Load the person takes: max(incident, reflected, quasi-static x vent share), kPa.</summary>
        public readonly float EffectiveKPa;
        /// <summary>Afterburn energy released in the room, J (thermobaric fill, oxygen-limited).</summary>
        public readonly float AfterburnJ;
        /// <summary>Share of the room's oxygen the afterburn used (0..1).</summary>
        public readonly float OxygenConsumedShare;

        public InteriorBlastLoad(float incident, float reflected, float quasiStatic, float ventShare, float afterburnJ,
            float oxygenShare)
        {
            IncidentKPa = incident;
            ReflectedKPa = reflected;
            QuasiStaticKPa = quasiStatic;
            VentShare = ventShare;
            EffectiveKPa = MathF.Max(incident, MathF.Max(reflected, quasiStatic * ventShare));
            AfterburnJ = afterburnJ;
            OxygenConsumedShare = oxygenShare;
        }
    }

    /// <summary>
    /// Confined blast and thermobaric afterburn (Docs/CombatExtended_Integration.md §26.3.2). Uses BlastModel's
    /// Kingery-Bulmash incident wave, wall reflection, quasi-static pressure and vent time constant. A thermobaric fill
    /// adds afterburn energy: the fuel burns with the room's air, so the energy is limited by the oxygen there. The
    /// afterburn feeds the quasi-static (sustained) pressure, not the detonation wave.
    /// </summary>
    public static class InteriorBlastModel
    {
        /// <summary>Air density at sea level, kg/m^3. [physical]</summary>
        public const float AirDensityKgPerM3 = 1.2f;
        /// <summary>Mass share of oxygen in dry air. [physical]</summary>
        public const float OxygenMassShare = 0.232f;
        /// <summary>
        /// Heat released per kg of oxygen consumed, J (Thornton's rule, about 13.1 MJ/kg O2 for most organic fuels).
        /// [experimental] Applied to a metallised thermobaric fill as well. [game]
        /// </summary>
        public const float HeatPerKgOxygenJ = 13.1e6f;

        /// <summary>
        /// Afterburn energy of a fill whose full combustion equals <paramref name="afterburnTntKg"/> kg of TNT, J,
        /// limited by the oxygen in <paramref name="volumeM3"/> of air. Outdoors (volume 0 or less) the air is unlimited.
        /// </summary>
        public static float AfterburnEnergyJ(float afterburnTntKg, float volumeM3, out float oxygenShare)
        {
            oxygenShare = 0f;
            if (!(afterburnTntKg > 0f)) return 0f;
            float fuelJ = afterburnTntKg * BlastModel.TntEnergyJPerKg;
            if (!(volumeM3 > 0f)) return fuelJ;
            float oxygenJ = HeatPerKgOxygenJ * OxygenMassShare * AirDensityKgPerM3 * volumeM3;
            float burnt = MathF.Min(fuelJ, oxygenJ);
            oxygenShare = oxygenJ > 0f ? Math.Clamp(burnt / oxygenJ, 0f, 1f) : 0f;
            return burnt;
        }

        /// <summary>
        /// Load at <paramref name="rangeM"/> from a burst of <paramref name="tntKg"/> (plus a thermobaric afterburn).
        /// Outdoors: the incident wave only. Indoors: the first shock is reflected by the walls (BlastModel.InteriorReflection)
        /// and the room fills with quasi-static gas pressure from detonation plus afterburn, vented by its openings.
        /// </summary>
        public static InteriorBlastLoad Load(float tntKg, float afterburnTntKg, float rangeM, bool indoors,
            float volumeM3, float ventAreaM2)
        {
            float incident = BlastModel.IncidentOverpressureKPa(rangeM, tntKg, out _);
            if (!indoors || !(volumeM3 > 0f))
            {
                return new InteriorBlastLoad(incident, 0f, 0f, 0f, AfterburnEnergyJ(afterburnTntKg, 0f, out _), 0f);
            }
            float afterburnJ = AfterburnEnergyJ(afterburnTntKg, volumeM3, out float oxygenShare);
            float energyTntKg = Math.Max(0f, tntKg) + afterburnJ / BlastModel.TntEnergyJPerKg;
            float quasiStatic = BlastModel.QuasiStaticPressureKPa(energyTntKg, volumeM3);
            float vent = BlastModel.VentedLoadShare(BlastModel.VentTimeConstantS(volumeM3, ventAreaM2));
            return new InteriorBlastLoad(incident, incident * BlastModel.InteriorReflection, quasiStatic, vent,
                afterburnJ, oxygenShare);
        }

        /// <summary>
        /// Damage the room adds to a person on top of an open-air explosion system's own blast damage: the Helodrace
        /// blast damage (BlastModel.CrewBlastDamage) at the indoor load less the same at the open-air incident load.
        /// Zero outdoors, so open-air balance stays with the host explosion system. [game]
        /// </summary>
        public static float ExtraDamage(float baseDamage, InteriorBlastLoad load) =>
            MathF.Max(0f, BlastModel.CrewBlastDamage(baseDamage, load.EffectiveKPa)
                - BlastModel.CrewBlastDamage(baseDamage, load.IncidentKPa));

        /// <summary>
        /// Hypoxia severity (0..1) of a person in a room whose oxygen a thermobaric afterburn used: the consumed share,
        /// scaled by how long the room keeps the burnt air (vent share). [game]
        /// </summary>
        public static float HypoxiaSeverity(InteriorBlastLoad load) =>
            Math.Clamp(load.OxygenConsumedShare * MathF.Max(load.VentShare, 0.25f), 0f, 1f);
    }
}
