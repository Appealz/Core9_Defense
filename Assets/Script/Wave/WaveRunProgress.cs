using System;

public sealed class WaveRunProgress
{
    private int _lastClearedWave;

    public int StartWave { get; }
    public int ReachedWave { get; private set; }
    public int PlayedWaveCount => ReachedWave == 0 ? 0 : ReachedWave - StartWave + 1;
    public int ClearedWaveCount { get; private set; }

    public WaveRunProgress(int startWave)
    {
        StartWave = Math.Max(1, startWave);
    }

    public void Begin()
    {
        ReachedWave = StartWave;
        _lastClearedWave = StartWave - 1;
        ClearedWaveCount = 0;
    }

    public void Advance()
    {
        if (ReachedWave == 0)
            throw new InvalidOperationException("Start the run before advancing the wave.");

        ReachedWave++;
    }

    public void RecordClear()
    {
        if (ReachedWave == 0 || _lastClearedWave >= ReachedWave)
            return;

        _lastClearedWave = ReachedWave;
        ClearedWaveCount++;
    }
}
