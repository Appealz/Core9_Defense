using System;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

public sealed class GameEndFlowManager : IDisposable
{
    public const string ContinuePlacementId = "game_over_continue";
    public const string DoubleRewardPlacementId = "game_result_double_currency";
    public const string BattleSceneName = "Battle";
    public const string MainMenuSceneName = "Lobby";

    private readonly GameStateManager _gameStateManager;
    private readonly GameManager _gameManager;
    private readonly TowerManager _towerManager;
    private readonly RunScoreCounter _scoreCounter;
    private readonly GameEndRewardPolicy _rewardPolicy;
    private readonly IPersistentCurrencyWallet _wallet;
    private readonly IRewardedAdService _rewardedAdService;
    private readonly GameCombatCleanupService _combatCleanupService;
    private readonly GameTimePauseService _timePauseService;
    private readonly float _earlyExitPenaltyRate;
    private readonly GameEndRunState _runState;

    private GameRunSnapshot _currentSnapshot;
    private GameEndRewardSession _rewardSession;
    private bool _isBusy;
    private bool _disposed;

    public event Action<GameRunSnapshot, bool> GameOverReady;
    public event Action<GameRunSnapshot, int, bool> ResultReady;

    public bool IsBusy => _isBusy;
    public int AdCooldownRemainingSeconds => (_rewardedAdService as CooldownRewardedAdService)?.RemainingSeconds ?? 0;
    private bool CanContinue => !_runState.ContinueUsed && _towerManager.CanRestoreLastDestroyedTower;
    private bool CanDoubleReward => !_currentSnapshot.IsEarlyExit && _rewardSession != null &&
        _rewardSession.BaseReward > 0 && !_rewardSession.IsAdBonusGranted;

    public GameEndFlowManager(
        GameStateManager gameStateManager,
        GameManager gameManager,
        TowerManager towerManager,
        RunScoreCounter scoreCounter,
        GameEndRewardPolicy rewardPolicy,
        IPersistentCurrencyWallet wallet,
        IRewardedAdService rewardedAdService,
        GameCombatCleanupService combatCleanupService,
        GameTimePauseService timePauseService,
        float earlyExitPenaltyRate = 0.2f,
        GameEndRunState runState = null)
    {
        _gameStateManager = gameStateManager ?? throw new ArgumentNullException(nameof(gameStateManager));
        _gameManager = gameManager ?? throw new ArgumentNullException(nameof(gameManager));
        _towerManager = towerManager ?? throw new ArgumentNullException(nameof(towerManager));
        _scoreCounter = scoreCounter ?? throw new ArgumentNullException(nameof(scoreCounter));
        _rewardPolicy = rewardPolicy ?? throw new ArgumentNullException(nameof(rewardPolicy));
        _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
        _rewardedAdService = rewardedAdService ?? throw new ArgumentNullException(nameof(rewardedAdService));
        _combatCleanupService = combatCleanupService ??
            throw new ArgumentNullException(nameof(combatCleanupService));
        _timePauseService = timePauseService ?? throw new ArgumentNullException(nameof(timePauseService));
        _runState = runState ?? new GameEndRunState();
        _earlyExitPenaltyRate = Math.Max(0f, Math.Min(1f, earlyExitPenaltyRate));

        _gameStateManager.StateChanged += HandleStateChanged;
    }

    private void HandleStateChanged(GameState previousState, GameState nextState)
    {
        if (nextState != GameState.GameOver)
            return;

        _currentSnapshot = CreateSnapshot();
        GameOverReady?.Invoke(
            _currentSnapshot,
            CanContinue);
    }

    public async UniTask ContinueAsync()
    {
        if (_disposed || _isBusy || !CanContinue || AdCooldownRemainingSeconds > 0 ||
            _gameStateManager.CurrentState != GameState.GameOver)
        {
            return;
        }

        _isBusy = true;

        try
        {
            bool rewardEarned = await _rewardedAdService.ShowAsync(ContinuePlacementId);

            if (_disposed || !rewardEarned)
                return;

            _combatCleanupService.ClearForWaveRestart();

            if (!await _towerManager.TryRestoreLastDestroyedTowerAsync())
                return;

            _runState.TryMarkContinueUsed();
            _gameManager.ResumeCurrentWaveAfterContinue();
        }
        finally
        {
            _isBusy = false;

            if (!_disposed && _gameStateManager.CurrentState == GameState.GameOver)
            {
                GameOverReady?.Invoke(
                    _currentSnapshot,
                    CanContinue);
            }
        }
    }

    public void FinishRun()
    {
        if (_isBusy || _rewardSession != null || _gameStateManager.CurrentState != GameState.GameOver)
            return;

        _currentSnapshot = CreateSnapshot();
        _rewardSession = new GameEndRewardSession(_wallet, _currentSnapshot.BaseCurrencyReward);
        _rewardSession.GrantBaseReward();

        if (!_gameManager.ShowGameResult())
            return;

        ResultReady?.Invoke(_currentSnapshot, _rewardSession.TotalGranted, CanDoubleReward);
    }

    public async UniTask DoubleRewardAsync()
    {
        if (_disposed || _isBusy || !CanDoubleReward || AdCooldownRemainingSeconds > 0 ||
            _gameStateManager.CurrentState != GameState.GameResult)
        {
            return;
        }

        _isBusy = true;

        try
        {
            bool rewardEarned = await _rewardedAdService.ShowAsync(DoubleRewardPlacementId);

            if (!_disposed && rewardEarned)
                _rewardSession.GrantAdBonus();
        }
        finally
        {
            _isBusy = false;
            if (!_disposed)
                ResultReady?.Invoke(_currentSnapshot, _rewardSession.TotalGranted, CanDoubleReward);
        }
    }

    public void RestartGame()
    {
        if (_isBusy || _gameStateManager.CurrentState != GameState.GameResult)
            return;

        RestoreTimeAndLoad(BattleSceneName);
    }

    public void GoToMainMenu()
    {
        if (_isBusy || _gameStateManager.CurrentState != GameState.GameResult)
            return;

        RestoreTimeAndLoad(MainMenuSceneName);
    }

    public bool RestartFromPause()
    {
        return TryFinishEarlyExit();
    }

    public bool GoToMainMenuFromPause()
    {
        return TryFinishEarlyExit();
    }

    public EarlyExitRewardQuote GetEarlyExitRewardQuote()
    {
        return _rewardPolicy.CalculateEarlyExitRunReward(
            _gameManager.StartWave,
            _gameManager.ReachedWave,
            _earlyExitPenaltyRate);
    }

    private bool TryFinishEarlyExit()
    {
        if (_disposed || _isBusy || _rewardSession != null || _gameStateManager.CurrentState != GameState.Paused)
            return false;

        EarlyExitRewardQuote quote = GetEarlyExitRewardQuote();
        _currentSnapshot = new GameRunSnapshot(
            _scoreCounter.Score, _gameManager.ReachedWave, quote.ReceivedCoins,
            _gameManager.StartWave, _gameManager.ClearedWaveCount, isEarlyExit: true);
        _rewardSession = new GameEndRewardSession(_wallet, quote.ReceivedCoins);
        _rewardSession.GrantBaseReward();

        if (!_gameManager.ShowEarlyExitResult())
            return false;

        ResultReady?.Invoke(_currentSnapshot, _rewardSession.TotalGranted, false);
        return true;
    }

    private GameRunSnapshot CreateSnapshot()
    {
        int reachedWave = _gameManager.ReachedWave;
        return new GameRunSnapshot(
            _scoreCounter.Score,
            reachedWave,
            _rewardPolicy.CalculateRunCurrencyReward(_gameManager.StartWave, reachedWave),
            _gameManager.StartWave,
            _gameManager.ClearedWaveCount);
    }

    private void RestoreTimeAndLoad(string sceneName)
    {
        _timePauseService.ResetToDefault();
        SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
    }

    public void Dispose()
    {
        _disposed = true;
        _gameStateManager.StateChanged -= HandleStateChanged;
    }
}
