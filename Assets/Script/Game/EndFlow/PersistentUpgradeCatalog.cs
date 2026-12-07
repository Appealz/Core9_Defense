using System;
using System.Collections.Generic;
using UnityEngine;

public enum PermanentUpgradeTarget
{
    Core = 0,
    Tower = 1
}

public enum PermanentUpgradeKind
{
    Flat = 0,
    Rate = 1
}

public enum PermanentUpgradePrerequisite
{
    None = 0,
    BaseStats = 1,
    CriticalChance = 2
}

[Serializable]
public sealed class PersistentUpgradeDefinition
{
    [SerializeField] private TowerStatType _statType;
    [SerializeField] private string _displayName;

    [SerializeField, Min(0f)] private float _flatAmountPerLevel = 1f;
    [SerializeField, Min(0f)] private float _rateAmountPerLevel = 0.01f;
    [SerializeField, Min(0)] private int _flatBaseCost = 10;
    [SerializeField, Min(0)] private int _flatCostPerLevel;
    [SerializeField, Min(0)] private int _rateBaseCost = 200;
    [SerializeField, Min(0)] private int _rateCostPerLevel;
    [SerializeField, Min(0)] private int _rateUnlockFlatLevel = 10;
    [SerializeField, Min(0)] private int _flatMaxLevel;
    [SerializeField] private PermanentUpgradePrerequisite _flatPrerequisite;
    [SerializeField, Min(0)] private int _flatPrerequisiteLevel;

    public TowerStatType StatType => _statType;
    public string DisplayName => _displayName;
    public float FlatAmountPerLevel => _flatAmountPerLevel;
    public float RateAmountPerLevel => _rateAmountPerLevel;
    public int RateUnlockFlatLevel => _rateUnlockFlatLevel;
    public int FlatMaxLevel => _flatMaxLevel;
    public PermanentUpgradePrerequisite FlatPrerequisite => _flatPrerequisite;
    public int FlatPrerequisiteLevel => _flatPrerequisiteLevel;

    public bool SupportsKind(PermanentUpgradeKind kind) => kind switch
    {
        PermanentUpgradeKind.Flat => true,
        PermanentUpgradeKind.Rate => _statType is not (TowerStatType.CriticalChance or TowerStatType.CriticalDamage),
        _ => false
    };

    public float GetAccumulatedAmount(PermanentUpgradeKind kind, int level)
    {
        return Mathf.Clamp(level, 0, GetMaxLevel(kind)) * GetAmountPerLevel(kind);
    }

    public bool IsAtMaxLevel(PermanentUpgradeKind kind, int level) =>
        level >= GetMaxLevel(kind);

    internal bool TryGetNextCost(PermanentUpgradeKind kind, int currentLevel, int multiplier, out int cost)
    {
        int baseCost = kind == PermanentUpgradeKind.Flat ? _flatBaseCost : _rateBaseCost;
        cost = 0;

        if (baseCost <= 0 || GetAmountPerLevel(kind) <= 0f || IsAtMaxLevel(kind, currentLevel))
            return false;

        int costPerLevel = kind == PermanentUpgradeKind.Flat
            ? _flatCostPerLevel
            : _rateCostPerLevel;
        long nextCost = baseCost + (long)costPerLevel * Mathf.Max(0, currentLevel);
        cost = (int)Math.Min(int.MaxValue, Math.Min(int.MaxValue, nextCost) * multiplier);
        return true;
    }

    private float GetAmountPerLevel(PermanentUpgradeKind kind)
    {
        if (!SupportsKind(kind))
            return 0f;

        return kind == PermanentUpgradeKind.Flat ? _flatAmountPerLevel : _rateAmountPerLevel;
    }

    private int GetMaxLevel(PermanentUpgradeKind kind) =>
        kind == PermanentUpgradeKind.Flat && _flatMaxLevel > 0 ? _flatMaxLevel : int.MaxValue;

    public void Configure(
        TowerStatType statType,
        string displayName,
        float flatAmountPerLevel,
        float rateAmountPerLevel,
        int flatBaseCost,
        int rateBaseCost,
        int rateUnlockFlatLevel,
        int flatMaxLevel = 0,
        PermanentUpgradePrerequisite flatPrerequisite = PermanentUpgradePrerequisite.None,
        int flatPrerequisiteLevel = 0)
    {
        _statType = statType;
        _displayName = displayName;
        _flatAmountPerLevel = Mathf.Max(0f, flatAmountPerLevel);
        _rateAmountPerLevel = Mathf.Max(0f, rateAmountPerLevel);
        _flatBaseCost = Mathf.Max(0, flatBaseCost);
        _rateBaseCost = Mathf.Max(0, rateBaseCost);
        _rateUnlockFlatLevel = SupportsKind(PermanentUpgradeKind.Rate) ? Mathf.Max(1, rateUnlockFlatLevel) : 0;
        _flatMaxLevel = Mathf.Max(0, flatMaxLevel);
        _flatPrerequisite = flatPrerequisite;
        _flatPrerequisiteLevel = Mathf.Max(0, flatPrerequisiteLevel);
    }
}

[CreateAssetMenu(
    fileName = "PersistentUpgradeCatalog",
    menuName = "Core9/Persistent Upgrade Catalog")]
public sealed class PersistentUpgradeCatalog : ScriptableObject
{
    [SerializeField, Min(1)] private int _coreCostMultiplier = 1;
    [SerializeField] private List<PersistentUpgradeDefinition> _definitions = new();

    public int CoreCostMultiplier => Mathf.Max(1, _coreCostMultiplier);
    public IReadOnlyList<PersistentUpgradeDefinition> Definitions => _definitions;

    public bool TryGetDefinition(
        TowerStatType statType,
        out PersistentUpgradeDefinition definition)
    {
        for (int i = 0; i < _definitions.Count; i++)
        {
            PersistentUpgradeDefinition candidate = _definitions[i];

            if (candidate != null && candidate.StatType == statType)
            {
                definition = candidate;
                return true;
            }
        }

        definition = null;
        return false;
    }

    public void Configure(List<PersistentUpgradeDefinition> definitions)
    {
        _definitions = definitions ?? new List<PersistentUpgradeDefinition>();
    }
}
