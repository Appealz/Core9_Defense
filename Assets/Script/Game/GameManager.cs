using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

public class GameManager : IUpdatable, IDisposable
{
    private const float RearrangementDuration = 30f;

    private readonly GameStateManager _gameStateManager;
    private readonly WaveManager _waveManager;
    private readonly RewardSelectionManager _rewardSelectionManager;
    private readonly WavePlanGenerator _wavePlanGenerator;
    private readonly WaveGenerationSettings _waveGenerationSettings;
    private readonly PlayerProgression _playerProgression;
    private readonly TowerManager _towerManager;
    private readonly PreparationAutoSkipSetting _preparationAutoSkipSetting;
    private readonly RewardSelectionCountdown _rewardSelectionCountdown = new();
    private readonly WaveRunProgress _runWaves;

    private CancellationTokenSource _waveCancellationSource;
    private int _waveRunVersion;

    private float _rearrangementTimeRemaining;
    private bool _isRewardApplying;
    private int _rewardBatchTotal;
    private int _rewardBatchProcessed;

    public event Action<int> RearrangementTimeChanged;
    public event Action<IReadOnlyList<RewardData>, int, int> RewardChoicesChanged;
    public event Action<int> RewardSelectionTimeChanged;
    public event Action<RewardData, bool> RewardSelectionCommitted;
    public event Action<int> WaveNumberChanged;

    public int StartWave => _runWaves.StartWave;
    public int CurrentWaveNumber => _runWaves.ReachedWave == 0 ? StartWave : _runWaves.ReachedWave;
    public int ReachedWave => _runWaves.ReachedWave;
    public int PlayedWaveCount => _runWaves.PlayedWaveCount;
    public int ClearedWaveCount => _runWaves.ClearedWaveCount;
    public int RearrangementRemainingSeconds => Mathf.CeilToInt(_rearrangementTimeRemaining);
    public int RewardSelectionRemainingSeconds => _rewardSelectionCountdown.RemainingSeconds;

    public GameManager(
        GameStateManager gameStateManager,
        WaveManager waveManager,
        RewardSelectionManager rewardSelectionManager,
        WavePlanGenerator wavePlanGenerator,
        WaveGenerationSettings waveGenerationSettings,
        PlayerProgression playerProgression,
        TowerManager towerManager,
        PreparationAutoSkipSetting preparationAutoSkipSetting = null,
        int startWave = 1)
    {
        _gameStateManager = gameStateManager;
        _waveManager = waveManager;
        _rewardSelectionManager = rewardSelectionManager;
        _wavePlanGenerator = wavePlanGenerator ?? throw new ArgumentNullException(nameof(wavePlanGenerator));
        _waveGenerationSettings = waveGenerationSettings != null
            ? waveGenerationSettings
            : throw new ArgumentNullException(nameof(waveGenerationSettings));
        _playerProgression = playerProgression ?? throw new ArgumentNullException(nameof(playerProgression));
        _towerManager = towerManager ?? throw new ArgumentNullException(nameof(towerManager));
        _preparationAutoSkipSetting = preparationAutoSkipSetting ?? new PreparationAutoSkipSetting();
        _runWaves = new WaveRunProgress(startWave);
        _gameStateManager.StateChanged += OnGameStateChanged;
    }

    public void StartGame()
    {
        CancelCurrentWave();
        _runWaves.Begin();
        _towerManager.SetCurrentWaveNumber(CurrentWaveNumber);
        WaveNumberChanged?.Invoke(CurrentWaveNumber);
        if (StartWave == 1)
            _playerProgression.Reset();
        _gameStateManager.ChangeState(GameState.Playing);
        BeginCurrentWave();
    }

    public void StartNextWave()
    {
        if (_gameStateManager.CurrentState != GameState.Rearrangement)
            return;

        AdvanceToNextWave();
    }

    private void AdvanceToNextWave()
    {
        _rearrangementTimeRemaining = 0f;
        _runWaves.Advance();
        _towerManager.SetCurrentWaveNumber(CurrentWaveNumber);
        WaveNumberChanged?.Invoke(CurrentWaveNumber);
        _gameStateManager.ChangeState(GameState.Playing);
        BeginCurrentWave();
    }

    public async UniTask SelectRewardAsync(RewardData rewardData)
    {
        await SelectRewardAsync(rewardData, false);
    }

    public async UniTask SelectRewardAsync(RewardData rewardData, bool automatically)
    {
        if (_gameStateManager.CurrentState != GameState.RewardSelection || _isRewardApplying)
            return;

        _isRewardApplying = true;
        _rewardSelectionCountdown.Cancel();
        RewardSelectionCommitted?.Invoke(rewardData, automatically);

        try
        {
            bool isApplied = await _rewardSelectionManager.ApplyAsync(rewardData, automatically);

            if (!isApplied)
            {
                if (automatically)
                    CompleteFailedAutomaticSelection(rewardData, null);
                else
                    PublishCurrentChoices();
                return;
            }

            CompleteRewardSelection();
        }
        catch (Exception exception)
        {
            if (automatically)
                CompleteFailedAutomaticSelection(rewardData, exception);
            else
            {
                Debug.LogException(exception);

                if (_gameStateManager.CurrentState != GameState.GameOver)
                    PublishCurrentChoices();
            }
        }
        finally
        {
            _isRewardApplying = false;
        }
    }

    public void GameOver()
    {
        if (_gameStateManager.CurrentState == GameState.GameOver ||
            _gameStateManager.CurrentState == GameState.GameResult)
            return;

        CancelCurrentWave();
        _gameStateManager.ChangeState(GameState.GameOver);
        Debug.Log("Game Over");
    }

    public bool ResumeCurrentWaveAfterContinue()
    {
        if (_gameStateManager.CurrentState != GameState.GameOver)
            return false;

        _gameStateManager.ChangeState(GameState.Playing);
        BeginCurrentWave();
        return true;
    }

    public bool ShowGameResult()
    {
        if (_gameStateManager.CurrentState != GameState.GameOver)
            return false;

        CancelCurrentWave();
        _gameStateManager.ChangeState(GameState.GameResult);
        return true;
    }

    public bool ShowEarlyExitResult()
    {
        if (_gameStateManager.CurrentState != GameState.Paused)
            return false;

        CancelCurrentWave();
        _gameStateManager.ChangeState(GameState.GameResult);
        return true;
    }

    public void Dispose()
    {
        CancelCurrentWave();
        _rewardSelectionCountdown.Cancel();
        _gameStateManager.StateChanged -= OnGameStateChanged;
    }

    public void Update(float _)
    {
        if (_gameStateManager.CurrentState == GameState.RewardSelection)
        {
            UpdateRewardSelection(Time.unscaledDeltaTime);
            return;
        }

        if (_gameStateManager.CurrentState != GameState.Rearrangement || Time.timeScale <= 0f)
            return;

        UpdateRearrangement(Time.unscaledDeltaTime);
    }

    private void UpdateRearrangement(float deltaTime)
    {
        int previousSeconds = RearrangementRemainingSeconds;
        _rearrangementTimeRemaining = Mathf.Max(0f, _rearrangementTimeRemaining - deltaTime);
        int remainingSeconds = RearrangementRemainingSeconds;

        if (previousSeconds != remainingSeconds)
            RearrangementTimeChanged?.Invoke(remainingSeconds);

        if (_rearrangementTimeRemaining <= 0f)
            StartNextWave();
    }

    private void BeginCurrentWave()
    {
        CancelCurrentWave();
        _waveCancellationSource = new CancellationTokenSource();
        int runVersion = unchecked(++_waveRunVersion);
        PlayCurrentWaveAsync(runVersion, _waveCancellationSource.Token).Forget();
    }

    private async UniTask PlayCurrentWaveAsync(int runVersion, CancellationToken cancellationToken)
    {
        try
        {
            int seed = _waveGenerationSettings.UseFixedRandomSeed
                ? unchecked(_waveGenerationSettings.RandomSeed + CurrentWaveNumber)
                : unchecked(Environment.TickCount * 397 ^ CurrentWaveNumber ^ runVersion);
            WavePlan wavePlan = _wavePlanGenerator.CreatePlan(CurrentWaveNumber, seed);
            await _waveManager.PlayWaveAsync(wavePlan, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            GameOver();
            return;
        }

        if (cancellationToken.IsCancellationRequested ||
            runVersion != _waveRunVersion ||
            _gameStateManager.CurrentState != GameState.Playing)
            return;

        _runWaves.RecordClear();
        _gameStateManager.ChangeState(GameState.WaveClear);
        Debug.Log($"Wave {CurrentWaveNumber} Clear");

        if (_playerProgression.PendingRewardCount <= 0)
        {
            CompletePostWave();
            return;
        }

        _rewardBatchTotal = _playerProgression.PendingRewardCount;
        _rewardBatchProcessed = 0;
        ShowNextRewardSelection();
    }

    private void CancelCurrentWave()
    {
        if (_waveCancellationSource == null)
            return;

        _waveCancellationSource.Cancel();
        _waveCancellationSource.Dispose();
        _waveCancellationSource = null;
    }

    private void ShowNextRewardSelection()
    {
        IReadOnlyList<RewardData> choices = _rewardSelectionManager.CreateChoices();

        if (choices.Count == 0)
        {
            Debug.LogWarning("선택 가능한 보상이 없어 선택권을 보존하고 재배치 단계로 진행합니다.");
            CompletePostWave();
            return;
        }

        if (_gameStateManager.CurrentState != GameState.RewardSelection)
            _gameStateManager.ChangeState(GameState.RewardSelection);

        StartRewardSelectionCountdown();
        RewardChoicesChanged?.Invoke(choices, _rewardBatchProcessed + 1, _rewardBatchTotal);
    }

    private void PublishCurrentChoices()
    {
        if (_gameStateManager.CurrentState != GameState.RewardSelection)
            _gameStateManager.ChangeState(GameState.RewardSelection);

        StartRewardSelectionCountdown();
        RewardChoicesChanged?.Invoke(
            _rewardSelectionManager.CurrentChoices,
            _rewardBatchProcessed + 1,
            _rewardBatchTotal);
    }

    private void BeginRearrangement()
    {
        _rearrangementTimeRemaining = RearrangementDuration;
        _gameStateManager.ChangeState(GameState.Rearrangement);
    }

    private void CompletePostWave()
    {
        if (_preparationAutoSkipSetting.IsEnabled)
        {
            AdvanceToNextWave();
            return;
        }

        BeginRearrangement();
    }

    private void StartRewardSelectionCountdown()
    {
        _rewardSelectionCountdown.Start(_rewardSelectionManager.SelectionTimeoutSeconds);
        RewardSelectionTimeChanged?.Invoke(_rewardSelectionCountdown.RemainingSeconds);
    }

    private void UpdateRewardSelection(float unscaledDeltaTime)
    {
        int previousSeconds = _rewardSelectionCountdown.RemainingSeconds;
        bool expired = _rewardSelectionCountdown.Tick(unscaledDeltaTime);
        int remainingSeconds = _rewardSelectionCountdown.RemainingSeconds;

        if (previousSeconds != remainingSeconds)
            RewardSelectionTimeChanged?.Invoke(remainingSeconds);

        if (!expired ||
            _gameStateManager.CurrentState != GameState.RewardSelection ||
            _isRewardApplying)
        {
            return;
        }

        if (_rewardSelectionManager.TryGetAutomaticChoice(out RewardData rewardData))
        {
            SelectRewardAsync(rewardData, true).Forget();
            return;
        }

        Debug.LogWarning("Reward selection timed out without an available card.");
        _rewardSelectionManager.ClearCurrentChoices();
        CompleteRewardSelection();
    }

    private void CompleteFailedAutomaticSelection(RewardData rewardData, Exception exception)
    {
        if (_gameStateManager.CurrentState == GameState.GameOver)
            return;

        string rewardName = rewardData != null ? rewardData.RewardName : "Unknown";
        string reason = exception != null ? exception.Message : "automatic placement returned false";
        Debug.LogWarning(
            $"Automatic reward placement failed for '{rewardName}' ({reason}). " +
            "The selection is consumed without choosing another reward.");
        _rewardSelectionManager.ClearCurrentChoices();
        CompleteRewardSelection();
    }

    private void CompleteRewardSelection()
    {
        _playerProgression.TryConsumeReward();
        _rewardBatchProcessed++;

        if (_gameStateManager.CurrentState == GameState.GameOver)
            return;

        if (_playerProgression.PendingRewardCount > 0)
            ShowNextRewardSelection();
        else
            CompletePostWave();
    }

    private void OnGameStateChanged(GameState previousState, GameState nextState)
    {
        if (previousState == GameState.RewardSelection && nextState != GameState.RewardSelection)
            _rewardSelectionCountdown.Cancel();
    }
}

public sealed class RewardSelectionCountdown
{
    private const float ExpirationEpsilon = 0.0001f;
    private float _timeRemaining;

    public bool IsRunning { get; private set; }
    public int RemainingSeconds => Mathf.CeilToInt(_timeRemaining);

    public void Start(float durationSeconds)
    {
        _timeRemaining = Mathf.Max(0f, durationSeconds);
        IsRunning = _timeRemaining > 0f;
    }

    public bool Tick(float unscaledDeltaTime)
    {
        if (!IsRunning || unscaledDeltaTime <= 0f)
            return false;

        _timeRemaining = Mathf.Max(0f, _timeRemaining - unscaledDeltaTime);

        if (_timeRemaining > ExpirationEpsilon)
            return false;

        _timeRemaining = 0f;
        IsRunning = false;
        return true;
    }

    public void Cancel()
    {
        IsRunning = false;
        _timeRemaining = 0f;
    }
}
