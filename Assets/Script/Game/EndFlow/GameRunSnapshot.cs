public readonly struct GameRunSnapshot
{
    public int Score { get; }
    public int ReachedWave { get; }
    public int StartWave { get; }
    public int PlayedWaveCount => ReachedWave - StartWave + 1;
    public int ClearedWaveCount { get; }
    public int BaseCurrencyReward { get; }
    public bool IsEarlyExit { get; }

    public GameRunSnapshot(int score, int reachedWave, int baseCurrencyReward, int startWave = 1, int clearedWaveCount = 0, bool isEarlyExit = false)
    {
        Score = score < 0 ? 0 : score;
        StartWave = startWave < 1 ? 1 : startWave;
        ReachedWave = reachedWave < StartWave ? StartWave : reachedWave;
        ClearedWaveCount = clearedWaveCount < 0 ? 0 : clearedWaveCount;
        IsEarlyExit = isEarlyExit;
        BaseCurrencyReward = baseCurrencyReward < 0 ? 0 : baseCurrencyReward;
    }
}
