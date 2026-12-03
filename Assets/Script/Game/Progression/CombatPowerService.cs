using System;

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
        if (!_towerCatalog.TryGetTowerPart(towerType, out TowerPartData towerPart))
        {
            result = default;
            return false;
        }

        var coreModifiers = new TowerStatModifiers();
        var towerModifiers = new TowerStatModifiers();

        if (!_persistentUpgradeService.TryLoadModifiers(
                PermanentUpgradeTarget.Core,
                TowerType.Basic,
                coreModifiers) ||
            !_persistentUpgradeService.TryLoadModifiers(
                PermanentUpgradeTarget.Tower,
                towerType,
                towerModifiers))
        {
            result = default;
            return false;
        }

        result = _calculator.Calculate(towerPart, coreModifiers, towerModifiers);
        return true;
    }
}
