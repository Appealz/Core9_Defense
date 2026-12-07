using System;

public sealed class LobbyPresenter : IDisposable
{
    private readonly LobbyView _view;
    private readonly SceneTransition _sceneTransition;
    private readonly CombatPowerService _combatPower;
    private readonly PersistentUpgradeService _upgrades;
    private readonly HighestWaveProgress _waveProgress;

    public event Action UpgradeRequested;
    public event Action OptionsRequested;

    public LobbyPresenter(
        LobbyView view,
        SceneTransition sceneTransition,
        CombatPowerService combatPower,
        PersistentUpgradeService upgrades,
        HighestWaveProgress waveProgress)
    {
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _sceneTransition = sceneTransition ?? throw new ArgumentNullException(nameof(sceneTransition));
        _combatPower = combatPower ?? throw new ArgumentNullException(nameof(combatPower));
        _upgrades = upgrades ?? throw new ArgumentNullException(nameof(upgrades));
        _waveProgress = waveProgress ?? throw new ArgumentNullException(nameof(waveProgress));
        _view.Initialize();
        _view.PlayClicked += HandlePlayClicked;
        _view.UpgradeClicked += HandleUpgradeClicked;
        _view.OptionsClicked += HandleOptionsClicked;
        _upgrades.ProgressChanged += RefreshProgress;
    }

    public void Show()
    {
        RefreshProgress();
        _view.SetVisible(true);
    }

    public void Hide() => _view.SetVisible(false);

    private void RefreshProgress()
    {
        int? combatPower = _combatPower.TryGetAccountCombatPower(out int displayValue) ? displayValue : null;
        _view.RenderProgress(combatPower, _waveProgress.HighestReachedWave);
    }

    private void HandlePlayClicked()
    {
        _sceneTransition.TryLoadScene(GameEndFlowManager.BattleSceneName);
    }

    private void HandleUpgradeClicked() => UpgradeRequested?.Invoke();
    private void HandleOptionsClicked() => OptionsRequested?.Invoke();

    public void Dispose()
    {
        _view.PlayClicked -= HandlePlayClicked;
        _view.UpgradeClicked -= HandleUpgradeClicked;
        _view.OptionsClicked -= HandleOptionsClicked;
        _upgrades.ProgressChanged -= RefreshProgress;
    }
}
