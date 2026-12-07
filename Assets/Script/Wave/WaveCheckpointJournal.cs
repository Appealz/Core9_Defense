using System;
using System.Collections.Generic;

public sealed class WaveCheckpointJournal
{
    private readonly WaveCheckpointRules _rules;
    private readonly IWaveCheckpointStore _store;
    private readonly WaveCheckpointCatalog _catalog;
    private readonly Func<double> _currentCp;
    private readonly Dictionary<int, WaveCheckpointSnapshot> _pending = new();
    private int _lastWave;

    public int PendingCount => _pending.Count;

    public WaveCheckpointJournal(WaveCheckpointRules rules, IWaveCheckpointStore store,
        WaveCheckpointCatalog catalog, Func<double> currentCp)
    {
        _rules = rules;
        _store = store;
        _catalog = catalog;
        _currentCp = currentCp;
    }

    public void Record(int reachedWave, int previousHighest, Func<int, WaveCheckpointSnapshot> capture)
    {
        if (_lastWave > 0 && reachedWave != _lastWave + 1)
            _pending.Clear();

        _lastWave = reachedWave;
        int maturedWave = reachedWave - _rules.RequiredLead;
        if (maturedWave >= _rules.FirstCheckpoint)
        {
            bool hasMatured = _pending.Remove(maturedWave, out var matured);
            bool isBase = _rules.GetBaseCheckpoint(maturedWave) == maturedWave;
            bool justUnlocked = isBase && reachedWave > previousHighest;
            if (hasMatured || justUnlocked)
                Publish(maturedWave, matured, isBase);
        }

        if (reachedWave >= _rules.FirstCheckpoint && _catalog.IsValid(reachedWave, capture(reachedWave), out var snapshot))
            _pending[reachedWave] = snapshot;
    }

    private void Publish(int wave, WaveCheckpointSnapshot snapshot, bool isBase)
    {
        WaveCheckpointEntry old = _store.Load(wave);
        double? baseline = old?.BaselineCp;
        if (isBase && !WaveCheckpointSelection.IsCp(baseline))
        {
            double cp = _currentCp();
            if (WaveCheckpointSelection.IsCp(cp))
                baseline = cp;
        }

        if (snapshot != null || (baseline.HasValue && baseline != old?.BaselineCp))
            _store.Save(wave, new WaveCheckpointEntry { BaselineCp = baseline, Snapshot = snapshot ?? old?.Snapshot });
    }
}
