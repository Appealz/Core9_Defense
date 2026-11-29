
using System;
using Cysharp.Threading.Tasks;

public class RewardSelectionPresenter : IDisposable
{
    private readonly RewardSelectionView _view;
    private readonly GameStateManager _gameStateManager;
    private readonly GameManager _gameManager;
    private readonly RewardSelectionManager _rewardSelectionManager;

    public RewardSelectionPresenter(RewardSelectionView view, GameStateManager gameStateManager, GameManager gameManager, RewardSelectionManager rewardSelectionManager)
    {
        _view = view;
        _gameStateManager = gameStateManager;
        _gameManager = gameManager;
        _rewardSelectionManager = rewardSelectionManager;

        _gameStateManager.StateChanged += OnStateChanged;
        _gameManager.RewardChoicesChanged += OnRewardChoicesChanged;
        _gameManager.RewardSelectionTimeChanged += OnRewardSelectionTimeChanged;
        _gameManager.RewardSelectionCommitted += OnRewardSelectionCommitted;
        _view.RewardSelected += OnRewardSelected;

        _view.Hide();
    }

    private void OnStateChanged(GameState previousState, GameState nextState)
    {
        if (nextState != GameState.RewardSelection)
            _view.Hide();
    }

    private void OnRewardChoicesChanged(
        System.Collections.Generic.IReadOnlyList<RewardData> rewards,
        int currentSelection,
        int totalSelections)
    {
        _view.Show(rewards, currentSelection, totalSelections);
        _view.SetCountdown(_gameManager.RewardSelectionRemainingSeconds);
    }

    private void OnRewardSelectionTimeChanged(int remainingSeconds)
    {
        _view.SetCountdown(remainingSeconds);
    }

    private void OnRewardSelectionCommitted(RewardData rewardData, bool automatically)
    {
        _view.Hide();
    }

    private void OnRewardSelected(RewardData rewardData)
    {
        _gameManager.SelectRewardAsync(rewardData).Forget();
    }

    public void Dispose()
    {
        _gameStateManager.StateChanged -= OnStateChanged;
        _gameManager.RewardChoicesChanged -= OnRewardChoicesChanged;
        _gameManager.RewardSelectionTimeChanged -= OnRewardSelectionTimeChanged;
        _gameManager.RewardSelectionCommitted -= OnRewardSelectionCommitted;
        _view.RewardSelected -= OnRewardSelected;
    }
}
