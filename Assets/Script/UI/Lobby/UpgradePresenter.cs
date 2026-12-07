using System;
using System.Collections.Generic;

public sealed class UpgradePresenter : IDisposable
{
    private static readonly TowerStatType[] DisplayedStats =
    {
        TowerStatType.AttackDamage,
        TowerStatType.AttackSpeed,
        TowerStatType.MaxHp,
        TowerStatType.CriticalChance,
        TowerStatType.CriticalDamage
    };

    private readonly UpgradeView _view;
    private readonly PersistentUpgradeCatalog _catalog;
    private readonly TowerCatalog _towerCatalog;
    private readonly PersistentUpgradeService _service;
    private readonly IPersistentCurrencyWallet _wallet;
    private readonly CombatPowerService _combatPowerService;

    private PermanentUpgradeTarget _selectedTarget = PermanentUpgradeTarget.Core;
    private TowerType _selectedTower = TowerType.Basic;

    public event Action BackRequested;

    public bool IsVisible => _view.IsVisible;

    public UpgradePresenter(
        UpgradeView view,
        PersistentUpgradeCatalog catalog,
        TowerCatalog towerCatalog,
        PersistentUpgradeService service,
        IPersistentCurrencyWallet wallet)
    {
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _towerCatalog = towerCatalog ?? throw new ArgumentNullException(nameof(towerCatalog));
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
        _combatPowerService = new CombatPowerService(_towerCatalog, _service);

        _view.Initialize(_towerCatalog.TowerParts, DisplayedStats.Length);
        _view.BackClicked += HandleBackClicked;
        _view.TargetClicked += HandleTargetClicked;
        _view.TowerClicked += HandleTowerClicked;
        _view.PurchaseClicked += HandlePurchaseClicked;
        _wallet.BalanceChanged += HandleBalanceChanged;
        _service.ProgressChanged += Refresh;
        GameLocalization.Changed += Refresh;
    }

    public void Show()
    {
        _view.SetVisible(true);
        Refresh();
    }

    public void Hide() => _view.SetVisible(false);

    private void HandleBackClicked() => BackRequested?.Invoke();

    private void HandleTargetClicked(PermanentUpgradeTarget target)
    {
        _selectedTarget = target;
        Refresh();
    }

    private void HandleTowerClicked(TowerType towerType)
    {
        _selectedTower = towerType;
        Refresh();
    }

    private void HandlePurchaseClicked(PermanentUpgradeKind kind, TowerStatType statType)
    {
        if (!_service.TryPurchase(_selectedTarget, _selectedTower, statType, kind))
            Refresh();
    }

    private void HandleBalanceChanged(int _) => Refresh();

    private void Refresh()
    {
        var flatRows = new UpgradeRowDisplayData[DisplayedStats.Length];
        var rateRows = new List<UpgradeRowDisplayData>(DisplayedStats.Length);

        for (int i = 0; i < DisplayedStats.Length; i++)
        {
            TowerStatType statType = DisplayedStats[i];

            if (!_catalog.TryGetDefinition(statType, out PersistentUpgradeDefinition definition))
                continue;

            flatRows[i] = CreateRow(definition, PermanentUpgradeKind.Flat);
            if (definition.SupportsKind(PermanentUpgradeKind.Rate))
                rateRows.Add(CreateRow(definition, PermanentUpgradeKind.Rate));
        }

        CombatPowerResult? combatPower = null;
        if (_selectedTarget == PermanentUpgradeTarget.Tower &&
            _combatPowerService.TryGetTowerCombatPower(_selectedTower, out CombatPowerResult result))
        {
            combatPower = result;
        }

        _view.Render(_selectedTarget, _selectedTower, _wallet.Balance, flatRows, rateRows, combatPower);
    }

    private UpgradeRowDisplayData CreateRow(
        PersistentUpgradeDefinition definition,
        PermanentUpgradeKind kind)
    {
        PersistentUpgradeQuote quote = _service.GetPurchaseQuote(
            _selectedTarget,
            _selectedTower,
            definition.StatType,
            kind);
        bool isLocked = quote.Status == PersistentUpgradePurchaseStatus.Locked;
        float amount = definition.GetAccumulatedAmount(kind, quote.Level);
        string amountText = FormatAmount(definition.StatType, kind, amount);
        int maxLevel = kind == PermanentUpgradeKind.Flat ? definition.FlatMaxLevel : 0;
        if (definition.StatType is TowerStatType.CriticalChance or TowerStatType.CriticalDamage)
            amountText += "\n" + GameLocalization.Text("upgrade.perLevel", FormatAmount(definition.StatType, kind, definition.FlatAmountPerLevel));

        string purchaseText = quote.Status switch
        {
            PersistentUpgradePurchaseStatus.Locked => GameLocalization.Text("upgrade.locked"),
            PersistentUpgradePurchaseStatus.MaxLevel => GameLocalization.Text("upgrade.max"),
            PersistentUpgradePurchaseStatus.AttackSpeedCapped => GameLocalization.Text("upgrade.speedCap"),
            PersistentUpgradePurchaseStatus.InsufficientCoins => GameLocalization.Text("upgrade.insufficientCoins", quote.Cost),
            PersistentUpgradePurchaseStatus.Available => quote.Cost.ToString("N0"),
            _ => GameLocalization.Text("upgrade.unavailable")
        };

        return new UpgradeRowDisplayData(
            definition.StatType,
            kind,
            GameLocalization.Stat(definition.StatType, definition.DisplayName),
            quote.Level,
            maxLevel,
            amountText,
            purchaseText,
            !isLocked,
            quote.CanPurchase,
            isLocked ? GetUnlockRequirement(definition, kind) : string.Empty);
    }

    private string GetUnlockRequirement(PersistentUpgradeDefinition definition, PermanentUpgradeKind kind)
    {
        if (kind == PermanentUpgradeKind.Rate && _service.IsUnlocked(
                _selectedTarget, _selectedTower, definition.StatType, PermanentUpgradeKind.Flat))
        {
            return GameLocalization.Text("upgrade.unlockFlat", definition.RateUnlockFlatLevel);
        }

        return definition.FlatPrerequisite switch
        {
            PermanentUpgradePrerequisite.BaseStats =>
                GameLocalization.Text("upgrade.unlockBase", definition.FlatPrerequisiteLevel),
            PermanentUpgradePrerequisite.CriticalChance =>
                GameLocalization.Text("upgrade.unlockCrit", definition.FlatPrerequisiteLevel),
            _ => string.Empty
        };
    }

    private static string FormatAmount(
        TowerStatType statType,
        PermanentUpgradeKind kind,
        float amount)
    {
        if (kind == PermanentUpgradeKind.Rate)
            return $"+{amount * 100f:0.##}%";

        return statType switch
        {
            TowerStatType.AttackSpeed => $"+{amount:0.##}/s",
            TowerStatType.CriticalChance or TowerStatType.CriticalDamage => $"+{amount * 100f:0.##}%p",
            _ => $"+{amount:0.##}"
        };
    }

    public void Dispose()
    {
        _view.BackClicked -= HandleBackClicked;
        _view.TargetClicked -= HandleTargetClicked;
        _view.TowerClicked -= HandleTowerClicked;
        _view.PurchaseClicked -= HandlePurchaseClicked;
        _wallet.BalanceChanged -= HandleBalanceChanged;
        _service.ProgressChanged -= Refresh;
        GameLocalization.Changed -= Refresh;
    }
}
