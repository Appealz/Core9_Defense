using System;
using Cysharp.Threading.Tasks;

public sealed class GameEndPresenter : IDisposable, IUpdatable
{
    private readonly GameEndView _view;
    private readonly GameEndFlowManager _flowManager;
    private readonly GameStateManager _gameStateManager;
    private int _lastCooldown = -1;

    public GameEndPresenter(
        GameEndView view,
        GameEndFlowManager flowManager,
        GameStateManager gameStateManager)
    {
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _flowManager = flowManager ?? throw new ArgumentNullException(nameof(flowManager));
        _gameStateManager = gameStateManager ?? throw new ArgumentNullException(nameof(gameStateManager));

        _view.Initialize();
        _view.ContinueClicked += HandleContinueClicked;
        _view.FinishClicked += HandleFinishClicked;
        _view.DoubleRewardClicked += HandleDoubleRewardClicked;
        _view.RestartClicked += HandleRestartClicked;
        _view.MainMenuClicked += HandleMainMenuClicked;
        _flowManager.GameOverReady += HandleGameOverReady;
        _flowManager.ResultReady += HandleResultReady;
        _gameStateManager.StateChanged += HandleStateChanged;
    }

    private void HandleGameOverReady(GameRunSnapshot snapshot, bool canContinue)
    {
        _view.ShowGameOver(snapshot, canContinue);
        RefreshCooldown();
    }

    private void HandleResultReady(GameRunSnapshot snapshot, int totalReward, bool canDoubleReward)
    {
        _view.ShowResult(snapshot, totalReward, canDoubleReward);
        RefreshCooldown();
    }

    private void HandleStateChanged(GameState previousState, GameState nextState)
    {
        if (nextState == GameState.Playing)
            _view.Hide();
    }

    private void HandleContinueClicked()
    {
        _flowManager.ContinueAsync().Forget();
        _view.SetBusy(_flowManager.IsBusy);
    }

    private void HandleFinishClicked()
    {
        _view.SetBusy(true);
        _flowManager.FinishRun();
    }

    private void HandleDoubleRewardClicked()
    {
        _flowManager.DoubleRewardAsync().Forget();
        _view.SetBusy(_flowManager.IsBusy);
    }

    private void HandleRestartClicked()
    {
        _view.SetBusy(true);
        _flowManager.RestartGame();
    }

    private void HandleMainMenuClicked()
    {
        _view.SetBusy(true);
        _flowManager.GoToMainMenu();
    }

    public void Update(float _)
    {
        if (_flowManager.IsBusy ||
            (_gameStateManager.CurrentState != GameState.GameOver && _gameStateManager.CurrentState != GameState.GameResult))
            return;

        if (_lastCooldown != _flowManager.AdCooldownRemainingSeconds)
            RefreshCooldown();
    }

    private void RefreshCooldown()
    {
        _lastCooldown = _flowManager.AdCooldownRemainingSeconds;
        _view.SetAdCooldown(_lastCooldown);
    }

    public void Dispose()
    {
        _view.ContinueClicked -= HandleContinueClicked;
        _view.FinishClicked -= HandleFinishClicked;
        _view.DoubleRewardClicked -= HandleDoubleRewardClicked;
        _view.RestartClicked -= HandleRestartClicked;
        _view.MainMenuClicked -= HandleMainMenuClicked;
        _flowManager.GameOverReady -= HandleGameOverReady;
        _flowManager.ResultReady -= HandleResultReady;
        _gameStateManager.StateChanged -= HandleStateChanged;
    }
}
