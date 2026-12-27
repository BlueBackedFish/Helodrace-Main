using System;
using System.Collections.Generic;
using System.Numerics;
using Helodrace.Foundation.Roe;

internal static class Program
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static RoeViolation Shot(RoeViolationKind kind, int tick, int rounds = 1, string victim = null, string culprit = "A", string key = "")
    {
        var violation = new RoeViolation { kind = kind, firstTick = tick, lastTick = tick, rounds = rounds, culpritId = culprit, detailKey = key };
        if (victim != null) { violation.victimIds.Add(victim); violation.victimLabels.Add(victim); }
        return violation;
    }

    private static RoeAssessment Assess(RoeTariff tariff, RoeViolation[] violations, RoeCasualty[] casualties, RoePropertyLoss[] property)
        => RoeAssessor.Assess(violations ?? Array.Empty<RoeViolation>(), casualties ?? Array.Empty<RoeCasualty>(),
            property ?? Array.Empty<RoePropertyLoss>(), tariff);

    private static void Merging()
    {
        var list = new List<RoeViolation>();
        for (int i = 0; i < 6; i++) RoeLedger.Record(list, Shot(RoeViolationKind.LineObstructed, i * 10, 1, "V"), RoeLedger.MergeWindow, out _);
        Check(list.Count == 1 && list[0].rounds == 6 && list[0].victimIds.Count == 1, "A burst past one person is one violation");
        RoeLedger.Record(list, Shot(RoeViolationKind.StrayHit, 60, 0, "V"), RoeLedger.MergeWindow, out bool isNew);
        Check(!isNew && list.Count == 1 && list[0].kind == RoeViolationKind.StrayHit && list[0].rounds == 6, "A hit upgrades the obstructed line");
        RoeLedger.Record(list, Shot(RoeViolationKind.LineObstructed, 70, 1, "W"), RoeLedger.MergeWindow, out _);
        Check(list.Count == 1 && list[0].kind == RoeViolationKind.StrayHit && list[0].victimIds.Count == 2, "A later round does not downgrade the hit");
        RoeLedger.Record(list, Shot(RoeViolationKind.LineObstructed, 75, 1, "V", "B"), RoeLedger.MergeWindow, out isNew);
        Check(isNew && list.Count == 2, "Another shooter answers for their own shot");
        RoeLedger.Record(list, Shot(RoeViolationKind.LineObstructed, 70 + RoeLedger.MergeWindow + 1, 1, "V"), RoeLedger.MergeWindow, out isNew);
        Check(isNew && list.Count == 3, "A new burst after a pause is another violation");

        list.Clear();
        for (int i = 0; i < 5; i++) RoeLedger.Record(list, Shot(RoeViolationKind.StrayHit, 100, 0, "V" + i), RoeLedger.MergeWindow, out _);
        Check(list.Count == 1 && list[0].victimIds.Count == 5 && list[0].rounds == 1, "One blast with five victims is one violation");
        RoeLedger.Record(list, Shot(RoeViolationKind.BannedWeapon, 100, 1, null, "A", "WP"), RoeLedger.MergeWindow, out _);
        RoeLedger.Record(list, Shot(RoeViolationKind.BannedWeapon, 100, 1, null, "A", "Gas"), RoeLedger.MergeWindow, out _);
        Check(list.Count == 3, "Different banned weapons stay apart");

        list.Clear();
        for (int tick = 0; tick <= RoeLedger.MaxSpan + 100; tick += 100) RoeLedger.Record(list, Shot(RoeViolationKind.NonThreatFire, tick), RoeLedger.MergeWindow, out _);
        Check(list.Count == 2, "Sustained fire does not stay one violation forever");
        RoeLedger.Record(list, Shot(RoeViolationKind.NonThreatFire, 5000, 0), 5000, out isNew);
        Check(!isNew && list.Count == 2, "A late effect joins the shot that caused it");

        var ticks = new List<int>();
        Check(!RoeLedger.CountExplosive(ticks, 0, 600, 2) && !RoeLedger.CountExplosive(ticks, 100, 600, 2), "Within the explosive limit");
        Check(RoeLedger.CountExplosive(ticks, 200, 600, 2), "Third explosive passes the limit");
        Check(!RoeLedger.CountExplosive(ticks, 700, 600, 2) && ticks.Count == 2, "Old explosives leave the window");
        Check(!RoeLedger.CountExplosive(ticks, 701, 600, 0), "Zero means no limit");
    }

    private static void Casualties()
    {
        var c = new RoeCasualty();
        RoeLedger.ApplyDamage(c, 10f, false, true);
        Check(c.harm == RoeHarm.None && c.otherHarm == RoeHarm.Incapacitated, "Enemy fire is not the player's harm");
        RoeLedger.ApplyDamage(c, 4f, true, false);
        RoeLedger.ApplyDeath(c, RoeKiller.Unknown);
        Check(c.harm == RoeHarm.Wounded && c.otherHarm == RoeHarm.Killed, "Bleeding out from mostly enemy wounds is the enemy's kill");
        RoeLedger.ApplyDeath(c, RoeKiller.Player);
        Check(c.harm == RoeHarm.Wounded, "A death is settled once");

        c = new RoeCasualty();
        RoeLedger.ApplyDamage(c, 10f, true, false);
        RoeLedger.ApplyDamage(c, 3f, false, false);
        RoeLedger.ApplyDeath(c, RoeKiller.Unknown);
        Check(c.harm == RoeHarm.Killed, "Bleeding out from mostly own wounds is the player's kill");

        c = new RoeCasualty();
        RoeLedger.ApplyDamage(c, 10f, true, true);
        RoeLedger.ApplyDeath(c, RoeKiller.Other);
        Check(c.harm == RoeHarm.Incapacitated && c.otherHarm == RoeHarm.Killed, "A third party's finishing shot is theirs");

        c = new RoeCasualty();
        RoeLedger.ApplyDeath(c, RoeKiller.Unknown);
        Check(c.harm == RoeHarm.None, "An unexplained death is not charged");
    }

    private static void Geometry()
    {
        Vector2 a = Vector2.Zero, b = new Vector2(20f, 0f);
        Check(RoeFireLine.Blocks(a, b, new Vector2(10f, 0.3f), 5f, 0.6f), "Person on the line");
        Check(!RoeFireLine.Blocks(a, b, new Vector2(10f, 1f), 5f, 0.6f), "Person beside the line");
        Check(!RoeFireLine.Blocks(a, b, new Vector2(3f, 0f), 5f, 0.6f), "Person next to the shooter");
        Check(!RoeFireLine.Blocks(a, b, new Vector2(20f, 0f), 5f, 0.6f), "The target itself");
        Check(!RoeFireLine.Blocks(a, b, new Vector2(25f, 0f), 5f, 0.6f), "Behind the target");
        Check(!RoeFireLine.Blocks(a, b, new Vector2(-10f, 0f), 5f, 0.6f), "Behind the shooter");
        Check(RoeFireLine.Blocks(a, new Vector2(12f, 12f), new Vector2(7f, 7.4f), 5f, 0.6f), "Diagonal line");
        Check(!RoeFireLine.Blocks(a, a, b, 5f, 0.6f), "No line without distance");

        Check(RoeForce.Classify(0f, true, false, 3f) == RoeForceLevel.SmallArms, "No blast is small arms");
        Check(RoeForce.Classify(1.9f, false, false, 3f) == RoeForceLevel.LightExplosive, "Grenade");
        Check(RoeForce.Classify(4f, false, false, 3f) == RoeForceLevel.HeavyExplosive, "Rocket");
        Check(RoeForce.Classify(1.9f, true, false, 3f) == RoeForceLevel.IndirectFire, "Mortar");
        Check(RoeForce.Classify(1.9f, false, true, 3f) == RoeForceLevel.IndirectFire, "Called support");
    }

    private static void Assessment()
    {
        var tariff = new RoeTariff();
        RoeAssessment clean = Assess(tariff, null, null, null);
        Check(clean.grade == RoeGrade.Clean && clean.TotalCost == 0 && clean.rewardFactor == 1f && clean.goodwillChange == 0, "Clean operation");

        RoeAssessment minor = Assess(tariff, new[] { Shot(RoeViolationKind.LineObstructed, 0) }, null, null);
        Check(minor.grade == RoeGrade.Minor && minor.fines == 50 && minor.TotalCost == 50, "One obstructed line is minor");

        var dead = new RoeCasualty { status = RoePersonStatus.Civilian, marketValue = 1750f, harm = RoeHarm.Killed };
        RoeAssessment killed = Assess(tariff, null, new[] { dead }, null);
        Check(killed.casualtyCost == 1750 && killed.grade == RoeGrade.Serious, "A civilian death costs their value and is serious");
        dead.intentional = true;
        Check(Assess(tariff, null, new[] { dead }, null).grade == RoeGrade.Grave, "A deliberate one is grave");

        var wounded = new RoeCasualty { status = RoePersonStatus.Friendly, marketValue = 1000f, harm = RoeHarm.Wounded };
        var down = new RoeCasualty { status = RoePersonStatus.Protected, marketValue = 1000f, harm = RoeHarm.Incapacitated };
        Check(Assess(tariff, null, new[] { wounded, down }, null).casualtyCost == 550, "Harm scales the value");

        var enemyVictim = new RoeCasualty { status = RoePersonStatus.Civilian, marketValue = 1750f, otherHarm = RoeHarm.Killed };
        RoeAssessment others = Assess(tariff, null, new[] { enemyVictim }, null);
        Check(others.grade == RoeGrade.Clean && others.TotalCost == 0, "Harm done by the enemy is not charged");

        RoeAssessment property = Assess(tariff, null, null, new[]
        {
            new RoePropertyLoss { owner = RoePropertyOwner.Neutral, value = 1200.4f },
            new RoePropertyLoss { owner = RoePropertyOwner.Own, value = 300f },
            new RoePropertyLoss { owner = RoePropertyOwner.Hostile, value = 9000f }
        });
        Check(property.propertyCost == 1500 && property.grade == RoeGrade.Minor, "Hostile property is not charged by default");
        Check(Assess(tariff, null, null, new[] { new RoePropertyLoss { owner = RoePropertyOwner.Neutral, value = 40f } }).grade == RoeGrade.Clean,
            "Trifling damage alone keeps a clean grade");

        var many = new RoeViolation[5];
        for (int i = 0; i < many.Length; i++) many[i] = Shot(RoeViolationKind.BannedWeapon, i * 10000);
        RoeAssessment critical = Assess(tariff, many, null, null);
        Check(critical.grade == RoeGrade.Critical && critical.rewardFactor == 0f && critical.goodwillChange == -40 && critical.fines == 4000, "Critical at sixty points");

        RoeGrade last = RoeGrade.Clean;
        for (int count = 0; count <= 70; count++)
        {
            var list = new RoeViolation[count];
            for (int i = 0; i < count; i++) list[i] = Shot(RoeViolationKind.LineObstructed, 0);
            RoeGrade grade = Assess(tariff, list, null, null).grade;
            Check(grade >= last, "More violations never improve the grade");
            last = grade;
        }
        Check(last == RoeGrade.Critical, "Grades reach critical");

        tariff.rewardFactors = new List<float> { 1f, 0.5f };
        tariff.goodwillChanges = new List<int>();
        RoeAssessment shortTables = Assess(tariff, many, null, null);
        Check(shortTables.rewardFactor == 0.5f && shortTables.goodwillChange == 0, "Short tables use their last entry");
    }

    private static void Main()
    {
        Merging();
        Casualties();
        Geometry();
        Assessment();
        Console.WriteLine("RulesOfEngagement: " + checks + " checks passed.");
    }
}
