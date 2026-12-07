using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

[Serializable]
public sealed class WaveCheckpointRules
{
    [SerializeField, Min(2)] private int _firstCheckpoint = 10;
    [SerializeField, Min(1)] private int _interval = 10;
    [SerializeField, Min(1)] private int _requiredLead = 10;
    [SerializeField, Range(0f, 1f)] private float _additionalCpRate = 0.05f;

    public WaveCheckpointRules(int interval = 10, int requiredLead = 10)
    {
        _interval = interval;
        _requiredLead = requiredLead;
    }

    public int FirstCheckpoint => Math.Max(2, _firstCheckpoint);
    public int Interval => Math.Max(1, _interval);
    public int RequiredLead => Math.Max(1, _requiredLead);
    public float AdditionalCpRate => Mathf.Clamp01(_additionalCpRate);

    public int GetBaseCheckpoint(int wave) => wave < FirstCheckpoint ? 0 :
        FirstCheckpoint + (wave - FirstCheckpoint) / Interval * Interval;

    public bool IsUnlocked(int wave, int highestReachedWave) => wave == 1 ||
        (wave >= FirstCheckpoint && wave == GetBaseCheckpoint(wave) &&
            (long)wave + RequiredLead <= highestReachedWave);

    public IEnumerable<int> GetUnlockedWaves(int highestReachedWave)
    {
        yield return 1;
        long lastUnlocked = (long)highestReachedWave - RequiredLead;
        for (long wave = FirstCheckpoint; wave <= lastUnlocked; wave += Interval)
            yield return (int)wave;
    }

    public bool TryGetNextLocked(int highestReachedWave, out int wave, out int requiredWave)
    {
        long unlockedOffset = (long)highestReachedWave - RequiredLead - FirstCheckpoint;
        long next = FirstCheckpoint + (unlockedOffset < 0 ? 0L : (unlockedOffset / Interval + 1) * Interval);
        long required = next + RequiredLead;
        if (required > int.MaxValue)
        {
            wave = requiredWave = 0;
            return false;
        }

        wave = (int)next;
        requiredWave = (int)required;
        return true;
    }

    public decimal GetRequiredCombatPower(double baseline, int wave)
    {
        decimal rawBaseline = decimal.Parse(baseline.ToString("R", CultureInfo.InvariantCulture),
            NumberStyles.Float, CultureInfo.InvariantCulture);
        return rawBaseline * (1m + (decimal)AdditionalCpRate * (wave - GetBaseCheckpoint(wave)));
    }
}
