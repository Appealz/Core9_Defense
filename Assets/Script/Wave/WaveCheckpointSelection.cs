using System;
using System.Collections.Generic;

public enum WaveStartStatus { Available, HighestWaveRequired, SnapshotRequired, CombatPowerRequired }

public readonly struct WaveStartOption
{
    public readonly int Wave;
    public readonly bool IsBase;
    public readonly long RequiredHighest;
    public readonly decimal RequiredCp;
    public readonly WaveStartStatus Status;

    public WaveStartOption(int wave, bool isBase, long requiredHighest, decimal requiredCp, WaveStartStatus status)
    {
        Wave = wave;
        IsBase = isBase;
        RequiredHighest = requiredHighest;
        RequiredCp = requiredCp;
        Status = status;
    }
}

public sealed class WaveCheckpointSelection
{
    public const bool PlayerStartsEnabled = false;

    private readonly HighestWaveProgress _highestWave;
    private readonly IWaveCheckpointStore _store;
    private readonly WaveCheckpointCatalog _catalog;
    private readonly Func<double> _currentCp;
    private readonly bool _enabled;

    public WaveCheckpointRules Rules { get; }
    public int HighestReachedWave => _highestWave.HighestReachedWave;
    public double CurrentCombatPower => _currentCp();

    public WaveCheckpointSelection(WaveCheckpointRules rules, HighestWaveProgress highestWave,
        IWaveCheckpointStore store, WaveCheckpointCatalog catalog, Func<double> currentCp)
        : this(rules, highestWave, store, catalog, currentCp, PlayerStartsEnabled) { }

    private WaveCheckpointSelection(WaveCheckpointRules rules, HighestWaveProgress highestWave,
        IWaveCheckpointStore store, WaveCheckpointCatalog catalog, Func<double> currentCp, bool enabled)
    {
        Rules = rules;
        _highestWave = highestWave;
        _store = store;
        _catalog = catalog;
        _currentCp = currentCp;
        _enabled = enabled;
    }

    public IEnumerable<WaveStartOption> GetOptions()
    {
        int highest = HighestReachedWave;
        double cp = CurrentCombatPower;
        yield return Evaluate(1, highest, cp, out _);
        long last = Rules.TryGetNextLocked(highest, out int next, out _) ?
            Math.Min(int.MaxValue, (long)next + Rules.Interval - 1) : highest;
        for (long wave = Rules.FirstCheckpoint; wave <= last; wave++)
            yield return Evaluate((int)wave, highest, cp, out _);
    }

    public bool CanStart(int wave) =>
        Evaluate(wave, HighestReachedWave, CurrentCombatPower, out _).Status == WaveStartStatus.Available &&
        (wave == 1 || _enabled);

    // The scene transition consumed a selection that was already authorized to launch.
    public bool TryGetSnapshot(int wave, out WaveCheckpointSnapshot snapshot) =>
        Evaluate(wave, HighestReachedWave, CurrentCombatPower, out snapshot).Status == WaveStartStatus.Available &&
        snapshot != null;

    private WaveStartOption Evaluate(int wave, int highest, double cp, out WaveCheckpointSnapshot snapshot)
    {
        snapshot = null;
        if (wave == 1)
            return new WaveStartOption(wave, true, 0, 0m, WaveStartStatus.Available);

        long requiredHighest = (long)wave + Rules.RequiredLead;
        int baselineWave = Rules.GetBaseCheckpoint(wave);
        bool isBase = baselineWave == wave;
        double? baseline = isBase || baselineWave == 0 ? null : _store.Load(baselineWave)?.BaselineCp;
        decimal requiredCp = IsCp(baseline) ? Rules.GetRequiredCombatPower(baseline.Value, wave) : 0m;
        WaveStartStatus status;
        if (baselineWave == 0 || highest < requiredHighest)
            status = WaveStartStatus.HighestWaveRequired;
        else if ((!isBase && !IsCp(baseline)) || !_catalog.IsValid(wave, _store.Load(wave)?.Snapshot, out snapshot))
            status = WaveStartStatus.SnapshotRequired;
        else if (!isBase && (!IsCp(cp) || cp < (double)requiredCp))
            status = WaveStartStatus.CombatPowerRequired;
        else
            status = WaveStartStatus.Available;

        return new WaveStartOption(wave, isBase, requiredHighest, requiredCp, status);
    }

    public static bool IsCp(double? value) => value.HasValue && value.Value > 0d && value.Value < 1e20;

#if UNITY_EDITOR
    public static WaveCheckpointSelection ForTesting(WaveCheckpointRules rules, HighestWaveProgress highestWave,
        IWaveCheckpointStore store, WaveCheckpointCatalog catalog, Func<double> currentCp) =>
        new(rules, highestWave, store, catalog, currentCp, true);
#endif
}
