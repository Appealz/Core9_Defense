using System;
using UnityEngine;

[Serializable]
public sealed class CombatPowerSettings
{
    public const float DefaultBaseCombatPower = 100f;
    public const float DefaultExpectedDpsWeight = 0.75f;
    public const float DefaultMaxHpWeight = 0.25f;

    [SerializeField, Min(0.01f)]
    private float _baseCombatPower = DefaultBaseCombatPower;

    [SerializeField, Min(0f)]
    private float _expectedDpsWeight = DefaultExpectedDpsWeight;

    [SerializeField, Min(0f)]
    private float _maxHpWeight = DefaultMaxHpWeight;

    public float BaseCombatPower => IsPositiveFinite(_baseCombatPower)
        ? _baseCombatPower
        : DefaultBaseCombatPower;

    public float ExpectedDpsWeight => IsNonNegativeFinite(_expectedDpsWeight)
        ? _expectedDpsWeight
        : DefaultExpectedDpsWeight;

    public float MaxHpWeight => IsNonNegativeFinite(_maxHpWeight)
        ? _maxHpWeight
        : DefaultMaxHpWeight;

    public CombatPowerSettings()
    {
    }

    public CombatPowerSettings(
        float baseCombatPower,
        float expectedDpsWeight,
        float maxHpWeight)
    {
        if (!IsPositiveFinite(baseCombatPower))
            throw new ArgumentOutOfRangeException(nameof(baseCombatPower));

        if (!IsNonNegativeFinite(expectedDpsWeight))
            throw new ArgumentOutOfRangeException(nameof(expectedDpsWeight));

        if (!IsNonNegativeFinite(maxHpWeight))
            throw new ArgumentOutOfRangeException(nameof(maxHpWeight));

        _baseCombatPower = baseCombatPower;
        _expectedDpsWeight = expectedDpsWeight;
        _maxHpWeight = maxHpWeight;
    }

    private static bool IsPositiveFinite(float value) =>
        value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);

    private static bool IsNonNegativeFinite(float value) =>
        value >= 0f && !float.IsNaN(value) && !float.IsInfinity(value);
}
