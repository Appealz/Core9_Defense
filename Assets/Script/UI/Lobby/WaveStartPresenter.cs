using System;
using System.Linq;

public sealed class WaveStartPresenter : IDisposable
{
    private readonly WaveStartView _view;
    private readonly WaveCheckpointSelection _checkpoints;
    private readonly SceneTransition _transition;
    private WaveStartOption[] _options = Array.Empty<WaveStartOption>();
    private int _selectedIndex;

    public WaveStartPresenter(WaveStartView view, WaveCheckpointSelection checkpoints, SceneTransition transition)
    {
        _view = view;
        _checkpoints = checkpoints;
        _transition = transition;
        _view.Initialize();
        _view.WaveSelected += SelectWave;
        _view.StartClicked += Start;
        _view.CancelClicked += Cancel;
        GameLocalization.Changed += RefreshVisible;
    }

    public void Show()
    {
        if (_transition.IsTransitioning)
            return;

        _selectedIndex = 0;
        _options = _checkpoints.GetOptions().ToArray();
        _view.SetVisible(true);
        RefreshVisible();
    }

    public bool TryClose()
    {
        if (!_view.IsVisible)
            return false;

        _view.SetVisible(false);
        return true;
    }

    private void Cancel() => TryClose();

    private void RefreshVisible()
    {
        if (!_view.IsVisible)
            return;

        var labels = _options.Select(option => GameLocalization.Text(
            option.Status == WaveStartStatus.Available ? option.IsBase ? "checkpoint.wave" : "checkpoint.extra"
                : "checkpoint.locked", option.Wave)).ToList();
        string account = GameLocalization.Text("checkpoint.account",
            CombatPowerCalculator.RoundForDisplay(_checkpoints.CurrentCombatPower), _checkpoints.HighestReachedWave);
        _view.Render(labels, _selectedIndex, account);
        RefreshSelected();
    }

    private void SelectWave(int index)
    {
        if (index < 0 || index >= _options.Length)
            return;

        _selectedIndex = index;
        RefreshSelected();
    }

    private void RefreshSelected()
    {
        WaveStartOption selected = _options[_selectedIndex];
        string detail = selected.Status switch
        {
            WaveStartStatus.HighestWaveRequired => GameLocalization.Text("checkpoint.needRecord", selected.RequiredHighest),
            WaveStartStatus.SnapshotRequired => GameLocalization.Text("checkpoint.needSnapshot"),
            WaveStartStatus.CombatPowerRequired => GameLocalization.Text("checkpoint.needCp", Math.Ceiling(selected.RequiredCp)),
            _ => selected.RequiredCp > 0m
                ? GameLocalization.Text("checkpoint.needCp", Math.Ceiling(selected.RequiredCp))
                : selected.Wave > 1 ? GameLocalization.Text("checkpoint.base") : string.Empty
        };
        if (selected.RequiredCp > 0m && selected.Status is WaveStartStatus.HighestWaveRequired or WaveStartStatus.SnapshotRequired)
            detail += "\n" + GameLocalization.Text("checkpoint.needCp", Math.Ceiling(selected.RequiredCp));

        bool canStart = _checkpoints.CanStart(selected.Wave);
        if (selected.Status == WaveStartStatus.Available && !canStart)
            detail = GameLocalization.Text("checkpoint.unavailable");

        _view.RenderSelected(canStart, detail);
    }

    private void Start()
    {
        if (!_view.IsVisible)
            return;

        if (_transition.TryLoadBattle(_options[_selectedIndex].Wave, _checkpoints))
            TryClose();
        else
        {
            _options = _checkpoints.GetOptions().ToArray();
            _selectedIndex = Math.Min(_selectedIndex, _options.Length - 1);
            RefreshVisible();
        }
    }

    public void Dispose()
    {
        GameLocalization.Changed -= RefreshVisible;
        _view.WaveSelected -= SelectWave;
        _view.StartClicked -= Start;
        _view.CancelClicked -= Cancel;
    }
}
