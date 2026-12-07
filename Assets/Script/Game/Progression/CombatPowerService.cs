using System;
using System.Collections.Generic;

public sealed class CombatPowerService
{
    private readonly TowerCatalog _towerCatalog;
    private readonly PersistentUpgradeService _persistentUpgradeService;
    private readonly CombatPowerCalculator _calculator;

    public CombatPowerService(
        TowerCatalog towerCatalog,
        PersistentUpgradeService persistentUpgradeService,
        CombatPowerSettings settings = null)
    {
        _towerCatalog = towerCatalog ?? throw new ArgumentNullException(nameof(towerCatalog));
        _persistentUpgradeService = persistentUpgradeService ??
            throw new ArgumentNullException(nameof(persistentUpgradeService));
        _calculator = new CombatPowerCalculator(settings);
    }

    public bool TryGetStartingTowerCombatPower(out CombatPowerResult result)
    {
        TowerPartData startingTower = _towerCatalog.StartingTower;

        if (startingTower == null)
        {
            result = default;
            return false;
        }

        return TryGetTowerCombatPower(startingTower.TowerType, out result);
    }

    public bool TryGetTowerCombatPower(
        TowerType towerType,
        out CombatPowerResult result)
    {
        var coreModifiers = new TowerStatModifiers();
        if (!_towerCatalog.TryGetTowerPart(towerType, out TowerPartData towerPart) ||
            !TryLoadCoreModifiers(coreModifiers))
        {
            result = default;
            return false;
        }

        return TryCalculateTowerCombatPower(towerPart, coreModifiers, out result);
    }

    public bool TryGetAccountCombatPower(out int displayValue)
    {
        bool success = TryGetRawAccountCombatPower(out double rawValue);
        displayValue = success ? CombatPowerCalculator.RoundForDisplay(rawValue) : 0;
        return success;
    }

    public bool TryGetRawAccountCombatPower(out double rawValue)
    {
        rawValue = 0d;
        var coreModifiers = new TowerStatModifiers();
        if (!TryLoadCoreModifiers(coreModifiers))
            return false;

        double total = 0d;
        var countedTypes = new HashSet<TowerType>();
        foreach (TowerPartData towerPart in _towerCatalog.TowerParts)
        {
            if (towerPart == null || !countedTypes.Add(towerPart.TowerType))
                continue;

            if (!TryCalculateTowerCombatPower(towerPart, coreModifiers, out CombatPowerResult result))
                return false;

            total += result.RawValue;
        }

        if (countedTypes.Count == 0)
            return false;

        rawValue = total / countedTypes.Count;
        return true;
    }

    private bool TryLoadCoreModifiers(TowerStatModifiers modifiers) =>
        _persistentUpgradeService.TryLoadModifiers(PermanentUpgradeTarget.Core, TowerType.Basic, modifiers);

    private bool TryCalculateTowerCombatPower(
        TowerPartData towerPart, TowerStatModifiers coreModifiers, out CombatPowerResult result)
    {
        var towerModifiers = new TowerStatModifiers();
        if (!_persistentUpgradeService.TryLoadModifiers(
                PermanentUpgradeTarget.Tower,
                towerPart.TowerType,
                towerModifiers))
        {
            result = default;
            return false;
        }

        result = _calculator.Calculate(towerPart, coreModifiers, towerModifiers);
        return true;
    }
}
