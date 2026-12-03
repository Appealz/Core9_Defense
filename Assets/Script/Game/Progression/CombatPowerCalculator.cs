using System;

public readonly struct CombatPowerResult
{
    public double RawValue { get; }
    public int DisplayValue { get; }
    public double ExpectedDpsRatio { get; }
    public double MaxHpRatio { get; }
    public double BaseExpectedDps { get; }
    public double UpgradedExpectedDps { get; }
    public float BaseMaxHp { get; }
    public float UpgradedMaxHp { get; }
    public float CriticalChance { get; }
    public float CriticalDamageMultiplier { get; }

    public CombatPowerResult(
        double rawValue,
        double expectedDpsRatio,
        double maxHpRatio,
        double baseExpectedDps,
        double upgradedExpectedDps,
        float baseMaxHp,
        float upgradedMaxHp,
        float criticalChance,
        float criticalDamageMultiplier)
    {
        RawValue = rawValue;
        DisplayValue = CombatPowerCalculator.RoundForDisplay(rawValue);
        ExpectedDpsRatio = expectedDpsRatio;
        MaxHpRatio = maxHpRatio;
        BaseExpectedDps = baseExpectedDps;
        UpgradedExpectedDps = upgradedExpectedDps;
        BaseMaxHp = baseMaxHp;
        UpgradedMaxHp = upgradedMaxHp;
        CriticalChance = criticalChance;
        CriticalDamageMultiplier = criticalDamageMultiplier;
    }
}

public sealed class CombatPowerCalculator
{
    private readonly CombatPowerSettings _settings;

    public CombatPowerCalculator(CombatPowerSettings settings = null)
    {
        _settings = settings ?? new CombatPowerSettings();
    }

    public CombatPowerResult Calculate(
        TowerPartData towerPart,
        TowerStatModifiers corePersistentModifiers,
        TowerStatModifiers towerPersistentModifiers)
    {
        if (towerPart == null)
            throw new ArgumentNullException(nameof(towerPart));

        var emptyModifiers = new TowerStatModifiers();
        var baseStats = new TowerStats(
            towerPart,
            emptyModifiers,
            null,
            emptyModifiers);
        var upgradedStats = new TowerStats(
            towerPart,
            corePersistentModifiers ?? emptyModifiers,
            null,
            towerPersistentModifiers ?? emptyModifiers);

        double baseExpectedDps = CalculateExpectedDps(baseStats);
        double upgradedExpectedDps = CalculateExpectedDps(upgradedStats);

        if (baseExpectedDps <= 0d)
        {
            throw new InvalidOperationException(
                $"Combat power requires positive base expected DPS for {towerPart.name}.");
        }

        double expectedDpsRatio = upgradedExpectedDps / baseExpectedDps;
        double maxHpRatio = upgradedStats.MaxHp / baseStats.MaxHp;
        double rawValue = _settings.BaseCombatPower *
            Math.Pow(expectedDpsRatio, _settings.ExpectedDpsWeight) *
            Math.Pow(maxHpRatio, _settings.MaxHpWeight);

        return new CombatPowerResult(
            rawValue,
            expectedDpsRatio,
            maxHpRatio,
            baseExpectedDps,
            upgradedExpectedDps,
            baseStats.MaxHp,
            upgradedStats.MaxHp,
            upgradedStats.CriticalChance,
            upgradedStats.CriticalDamageMultiplier);
    }

    public static double CalculateExpectedDps(TowerStats stats)
    {
        if (stats == null)
            throw new ArgumentNullException(nameof(stats));

        double attacksPerSecond = 1d / stats.AttackInterval;
        double expectedCriticalMultiplier = 1d +
            stats.CriticalChance * (stats.CriticalDamageMultiplier - 1d);
        return stats.AttackDamage * attacksPerSecond * expectedCriticalMultiplier;
    }

    public static int RoundForDisplay(double rawValue)
    {
        if (double.IsNaN(rawValue) || rawValue <= 0d)
            return 0;

        if (double.IsPositiveInfinity(rawValue) || rawValue >= int.MaxValue)
            return int.MaxValue;

        return (int)Math.Round(rawValue, MidpointRounding.AwayFromZero);
    }
}
