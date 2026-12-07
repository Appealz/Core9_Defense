using UnityEngine;

[CreateAssetMenu(fileName = "EconomyBalanceData", menuName = "Core9/Balance/Economy Balance")]
public sealed class EconomyBalanceData : ScriptableObject
{
    [SerializeField, Min(0)] private int _scorePerEnemy = 100;
    [SerializeField, Min(0)] private int _baseCoins = 30;
    [SerializeField, Min(0)] private int _coinsPerWave = 10;
    [SerializeField, Min(1)] private int _coinRewardStartWave = 1;
    [SerializeField, Range(0f, 1f)] private float _earlyExitCoinsPenaltyRate = 0.2f;

    [SerializeField, Min(1)] private int _rewardedAdCooldownSeconds = 180;

    public int RewardedAdCooldownSeconds => Mathf.Max(1, _rewardedAdCooldownSeconds);
    public int ScorePerEnemy => Mathf.Max(0, _scorePerEnemy);
    public int BaseCoins => Mathf.Max(0, _baseCoins);
    public int CoinsPerWave => Mathf.Max(0, _coinsPerWave);
    public int CoinRewardStartWave => Mathf.Max(1, _coinRewardStartWave);
    public float EarlyExitCoinsPenaltyRate => Mathf.Clamp01(_earlyExitCoinsPenaltyRate);
}
