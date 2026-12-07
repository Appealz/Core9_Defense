using System;
using UnityEngine;

public interface IHighestWaveStore
{
    int Load();
    void Save(int wave);
}

public sealed class PlayerPrefsHighestWaveStore : IHighestWaveStore
{
    public const string PreferenceKey = "Core9.HighestReachedWave";

    public int Load() => PlayerPrefs.GetInt(PreferenceKey, 0);

    public void Save(int wave)
    {
        PlayerPrefs.SetInt(PreferenceKey, wave);
        PlayerPrefs.Save();
    }
}

public sealed class HighestWaveProgress
{
    private readonly IHighestWaveStore _store;

    public HighestWaveProgress(IHighestWaveStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public int HighestReachedWave => Math.Max(0, _store.Load());

    public void RecordReachedWave(int wave)
    {
        if (wave > HighestReachedWave)
            _store.Save(wave);
    }
}
