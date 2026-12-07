using System;
using System.Diagnostics;
using System.Globalization;
using Cysharp.Threading.Tasks;
using UnityEngine;

public interface IRewardedAdCooldownStore
{
    long LoadDeadline();
    void SaveDeadline(long deadline);
}

public sealed class PlayerPrefsRewardedAdCooldownStore : IRewardedAdCooldownStore
{
    public const string PreferenceKey = "Core9.RewardedAdAvailableUtcMs";

    public long LoadDeadline() => long.TryParse(PlayerPrefs.GetString(PreferenceKey),
        NumberStyles.Integer, CultureInfo.InvariantCulture, out long deadline) ? deadline : 0L;

    public void SaveDeadline(long deadline)
    {
        PlayerPrefs.SetString(PreferenceKey, deadline.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
    }
}

public sealed class RewardedAdCooldown
{
    private readonly Func<long> _now;
    private readonly IRewardedAdCooldownStore _store;
    private long _deadline;
    private bool _loaded;
    private bool _requesting;

    private static RewardedAdCooldown _shared;

    public static RewardedAdCooldown Shared
    {
        get
        {
            if (_shared == null)
            {
                long utcAtStartup = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var stopwatch = Stopwatch.StartNew();
                _shared = new RewardedAdCooldown(
                    () => utcAtStartup + stopwatch.ElapsedMilliseconds,
                    new PlayerPrefsRewardedAdCooldownStore());
            }

            return _shared;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPlaySession() => _shared = null;

    public RewardedAdCooldown(Func<long> millisecondsNow, IRewardedAdCooldownStore store)
    {
        _now = millisecondsNow;
        _store = store;
    }

    public int RemainingSeconds
    {
        get
        {
            if (!_loaded)
            {
                _deadline = Math.Max(0, _store.LoadDeadline());
                _loaded = true;
            }

            return (int)Math.Min(int.MaxValue, Math.Ceiling(Math.Max(0d, _deadline - (double)_now()) / 1000d));
        }
    }

    public bool TryBegin()
    {
        if (_requesting || RemainingSeconds > 0)
            return false;

        _requesting = true;
        return true;
    }

    public void End(bool succeeded, int durationSeconds)
    {
        if (!_requesting)
            return;

        try
        {
            if (succeeded)
            {
                _deadline = _now() + Math.Max(0, durationSeconds) * 1000L;
                _store.SaveDeadline(_deadline);
            }
        }
        finally
        {
            _requesting = false;
        }
    }
}

public sealed class CooldownRewardedAdService : IRewardedAdService
{
    private readonly IRewardedAdService _provider;
    private readonly RewardedAdCooldown _cooldown;
    private readonly int _seconds;

    public CooldownRewardedAdService(IRewardedAdService provider, RewardedAdCooldown cooldown, int seconds)
    {
        _provider = provider;
        _cooldown = cooldown;
        _seconds = seconds;
    }

    public int RemainingSeconds => _cooldown.RemainingSeconds;

    public async UniTask<bool> ShowAsync(string placementId)
    {
        if (!_cooldown.TryBegin())
            return false;

        bool succeeded = false;
        try
        {
            succeeded = await _provider.ShowAsync(placementId);
            return succeeded;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exception)
        {
            UnityEngine.Debug.LogWarning($"Rewarded ad failed ({placementId}): {exception.Message}");
            return false;
        }
        finally
        {
            try
            {
                _cooldown.End(succeeded, _seconds);
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogWarning($"Could not persist rewarded ad cooldown: {exception.Message}");
            }
        }
    }
}
