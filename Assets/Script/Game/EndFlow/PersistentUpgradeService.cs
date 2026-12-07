using System;
using UnityEngine;

public interface IPersistentCurrencySpender
{
    bool TrySpend(int amount);
}

public interface IPersistentUpgradeStore
{
    int GetLevel(string key);
    void SetLevel(string key, int level);
    void DeleteLevel(string key);
    void Save();
}

public sealed class PlayerPrefsPersistentUpgradeStore : IPersistentUpgradeStore
{
    public int GetLevel(string key) => Mathf.Max(0, PlayerPrefs.GetInt(key, 0));

    public void SetLevel(string key, int level)
    {
        PlayerPrefs.SetInt(key, Mathf.Max(0, level));
        PlayerPrefs.Save();
    }

    public void DeleteLevel(string key) => PlayerPrefs.DeleteKey(key);
    public void Save() => PlayerPrefs.Save();
}

public enum PersistentUpgradePurchaseStatus
{
    Unavailable,
    Locked,
    MaxLevel,
    AttackSpeedCapped,
    InsufficientCoins,
    Available
}

public readonly struct PersistentUpgradeQuote
{
    public int Level { get; }
    public int Cost { get; }
    public PersistentUpgradePurchaseStatus Status { get; }
    public bool CanPurchase => Status == PersistentUpgradePurchaseStatus.Available;

    public PersistentUpgradeQuote(int level, PersistentUpgradePurchaseStatus status, int cost = 0)
    {
        Level = level;
        Status = status;
        Cost = cost;
    }
}

public sealed class PersistentUpgradeService
{
    private const string KeyPrefix = "Core9.PersistentUpgrade";

    private readonly PersistentUpgradeCatalog _catalog;
    private readonly TowerCatalog _towerCatalog;
    private readonly IPersistentCurrencyWallet _wallet;
    private readonly IPersistentCurrencySpender _currencySpender;
    private readonly IPersistentUpgradeStore _store;
    private bool _purchaseInProgress;

    public event Action ProgressChanged;

    public PersistentUpgradeService(
        PersistentUpgradeCatalog catalog,
        IPersistentCurrencyWallet wallet,
        IPersistentUpgradeStore store = null,
        TowerCatalog towerCatalog = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
        _currencySpender = wallet as IPersistentCurrencySpender;
        _store = store ?? new PlayerPrefsPersistentUpgradeStore();
        _towerCatalog = towerCatalog;
    }

    public int GetLevel(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatType statType,
        PermanentUpgradeKind kind)
    {
        return _store.GetLevel(CreateKey(target, towerType, statType, kind));
    }

    public bool TryLoadModifiers(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatModifiers destination)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));

        var loadedModifiers = new TowerStatModifiers();

        for (int i = 0; i < _catalog.Definitions.Count; i++)
        {
            PersistentUpgradeDefinition definition = _catalog.Definitions[i];

            if (definition == null)
                continue;

            if (!TryAddStoredModifier(
                    target,
                    towerType,
                    definition,
                    PermanentUpgradeKind.Flat,
                    loadedModifiers) ||
                !TryAddStoredModifier(
                    target,
                    towerType,
                    definition,
                    PermanentUpgradeKind.Rate,
                    loadedModifiers))
            {
                return false;
            }
        }

        destination.CopyFrom(loadedModifiers);
        return true;
    }

    public bool IsUnlocked(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatType statType,
        PermanentUpgradeKind kind)
    {
        return _catalog.TryGetDefinition(statType, out PersistentUpgradeDefinition definition) &&
            IsUnlocked(target, towerType, definition, kind);
    }

    private bool IsUnlocked(
        PermanentUpgradeTarget target,
        TowerType towerType,
        PersistentUpgradeDefinition definition,
        PermanentUpgradeKind kind)
    {
        if (!definition.SupportsKind(kind))
            return false;

        bool MeetsFlatRequirement(TowerStatType requiredStat, int requiredLevel) =>
            GetLevel(target, towerType, requiredStat, PermanentUpgradeKind.Flat) >= requiredLevel;

        int requiredFlatLevel = definition.FlatPrerequisiteLevel;
        bool statUnlocked = definition.FlatPrerequisite switch
        {
            PermanentUpgradePrerequisite.None => true,
            PermanentUpgradePrerequisite.BaseStats =>
                MeetsFlatRequirement(TowerStatType.AttackDamage, requiredFlatLevel) &&
                MeetsFlatRequirement(TowerStatType.AttackSpeed, requiredFlatLevel) &&
                MeetsFlatRequirement(TowerStatType.MaxHp, requiredFlatLevel),
            PermanentUpgradePrerequisite.CriticalChance =>
                MeetsFlatRequirement(TowerStatType.CriticalChance, requiredFlatLevel),
            _ => false
        };

        return statUnlocked && (kind == PermanentUpgradeKind.Flat ||
            MeetsFlatRequirement(definition.StatType, definition.RateUnlockFlatLevel));
    }

    public bool TryPurchase(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatType statType,
        PermanentUpgradeKind kind)
    {
        if (_purchaseInProgress)
            return false;

        PersistentUpgradeQuote quote = GetPurchaseQuote(target, towerType, statType, kind);
        if (!quote.CanPurchase)
            return false;

        _purchaseInProgress = true;
        try
        {
            if (!_currencySpender.TrySpend(quote.Cost))
                return false;

            _store.SetLevel(CreateKey(target, towerType, statType, kind), quote.Level + 1);
            ProgressChanged?.Invoke();
            return true;
        }
        finally
        {
            _purchaseInProgress = false;
        }
    }

    public PersistentUpgradeQuote GetPurchaseQuote(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatType statType,
        PermanentUpgradeKind kind)
    {
        if (!_catalog.TryGetDefinition(statType, out PersistentUpgradeDefinition definition) ||
            !definition.SupportsKind(kind))
        {
            return default;
        }

        int level = GetLevel(target, towerType, statType, kind);
        if (!IsUnlocked(target, towerType, definition, kind))
            return new PersistentUpgradeQuote(level, PersistentUpgradePurchaseStatus.Locked);
        if (definition.IsAtMaxLevel(kind, level))
            return new PersistentUpgradeQuote(level, PersistentUpgradePurchaseStatus.MaxLevel);

        int multiplier = target == PermanentUpgradeTarget.Core ? _catalog.CoreCostMultiplier : 1;
        if (_currencySpender == null || !definition.TryGetNextCost(kind, level, multiplier, out int cost))
            return new PersistentUpgradeQuote(level, PersistentUpgradePurchaseStatus.Unavailable);
        if (statType == TowerStatType.AttackSpeed)
        {
            if (_towerCatalog == null)
                return new PersistentUpgradeQuote(level, PersistentUpgradePurchaseStatus.Unavailable);
            if (!ImprovesAttackSpeed(target, towerType, definition, kind))
                return new PersistentUpgradeQuote(level, PersistentUpgradePurchaseStatus.AttackSpeedCapped);
        }

        var status = _wallet.Balance < cost
            ? PersistentUpgradePurchaseStatus.InsufficientCoins
            : PersistentUpgradePurchaseStatus.Available;
        return new PersistentUpgradeQuote(level, status, cost);
    }

    private bool ImprovesAttackSpeed(
        PermanentUpgradeTarget target,
        TowerType towerType,
        PersistentUpgradeDefinition definition,
        PermanentUpgradeKind kind)
    {
        bool isCore = target == PermanentUpgradeTarget.Core;
        TowerStatModifiers current = LoadAttackSpeedModifiers(target, towerType, definition);
        TowerStatModifiers upgraded = LoadAttackSpeedModifiers(target, towerType, definition, kind);
        if (!isCore)
        {
            if (!_towerCatalog.TryGetTowerPart(towerType, out TowerPartData part))
                return false;

            TowerStatModifiers core = LoadAttackSpeedModifiers(PermanentUpgradeTarget.Core, towerType, definition);
            return HasShorterAttackInterval(part, core, current, upgraded, isCore);
        }

        foreach (TowerPartData part in _towerCatalog.TowerParts)
        {
            if (part == null)
                continue;

            TowerStatModifiers tower = LoadAttackSpeedModifiers(PermanentUpgradeTarget.Tower, part.TowerType, definition);
            if (HasShorterAttackInterval(part, current, tower, upgraded, isCore))
                return true;
        }

        return false;
    }

    private TowerStatModifiers LoadAttackSpeedModifiers(
        PermanentUpgradeTarget target,
        TowerType towerType,
        PersistentUpgradeDefinition definition,
        PermanentUpgradeKind? nextKind = null)
    {
        var modifiers = new TowerStatModifiers();
        TryAddStoredModifier(target, towerType, definition, PermanentUpgradeKind.Flat, modifiers,
            nextKind == PermanentUpgradeKind.Flat);
        TryAddStoredModifier(target, towerType, definition, PermanentUpgradeKind.Rate, modifiers,
            nextKind == PermanentUpgradeKind.Rate);
        return modifiers;
    }

    private static bool HasShorterAttackInterval(
        TowerPartData part, TowerStatModifiers core, TowerStatModifiers tower,
        TowerStatModifiers upgraded, bool upgradeCore)
    {
        var currentStats = new TowerStats(part, core, tower);
        var upgradedStats = new TowerStats(part, upgradeCore ? upgraded : core, upgradeCore ? tower : upgraded);
        return upgradedStats.AttackInterval < currentStats.AttackInterval;
    }

    public void ResetAllLevels()
    {
        for (int i = 0; i < _catalog.Definitions.Count; i++)
        {
            PersistentUpgradeDefinition definition = _catalog.Definitions[i];

            if (definition == null)
                continue;

            DeleteStoredLevels(
                PermanentUpgradeTarget.Core,
                TowerType.Basic,
                definition.StatType);

            if (_towerCatalog != null)
            {
                for (int towerIndex = 0; towerIndex < _towerCatalog.TowerParts.Count; towerIndex++)
                {
                    TowerPartData tower = _towerCatalog.TowerParts[towerIndex];

                    if (tower != null)
                    {
                        DeleteStoredLevels(
                            PermanentUpgradeTarget.Tower,
                            tower.TowerType,
                            definition.StatType);
                    }
                }
            }
            else
            {
                foreach (TowerType towerType in Enum.GetValues(typeof(TowerType)))
                {
                    DeleteStoredLevels(
                        PermanentUpgradeTarget.Tower,
                        towerType,
                        definition.StatType);
                }
            }
        }

        _store.Save();
        ProgressChanged?.Invoke();
    }

    private static string CreateKey(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatType statType,
        PermanentUpgradeKind kind)
    {
        string targetId = target == PermanentUpgradeTarget.Core
            ? "Core"
            : $"Tower.{towerType}";
        return $"{KeyPrefix}.{targetId}.{statType}.{kind}";
    }

    private bool TryAddStoredModifier(
        PermanentUpgradeTarget target,
        TowerType towerType,
        PersistentUpgradeDefinition definition,
        PermanentUpgradeKind kind,
        TowerStatModifiers destination,
        bool nextLevel = false)
    {
        if (!definition.SupportsKind(kind))
            return true;

        int level = GetLevel(target, towerType, definition.StatType, kind);
        float amount = definition.GetAccumulatedAmount(kind, nextLevel ? level + 1 : level);

        if (amount <= 0f)
            return true;

        StatModifierType modifierType = kind == PermanentUpgradeKind.Flat
            ? StatModifierType.Flat
            : StatModifierType.Percent;
        return destination.TryAdd(definition.StatType, modifierType, amount);
    }

    private void DeleteStoredLevels(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatType statType)
    {
        _store.DeleteLevel(CreateKey(
            target,
            towerType,
            statType,
            PermanentUpgradeKind.Flat));
        _store.DeleteLevel(CreateKey(
            target,
            towerType,
            statType,
            PermanentUpgradeKind.Rate));
    }
}
