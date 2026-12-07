using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class LobbyView : MonoBehaviour
{
    [SerializeField] private GameObject _root;
    [SerializeField] private Button _playButton;
    [SerializeField] private Button _upgradeButton;
    [SerializeField] private Button _rankButton;
    [SerializeField] private Button _settingsButton;
    [SerializeField] private TMP_Text _accountCombatPowerText;
    [SerializeField] private TMP_Text _highestWaveText;

    private bool _initialized;

    public event Action PlayClicked;
    public event Action UpgradeClicked;
    public event Action OptionsClicked;

    public bool IsConfigured => _root != null && _playButton != null && _upgradeButton != null &&
        _rankButton != null && _settingsButton != null && _accountCombatPowerText != null && _highestWaveText != null;

    public void Configure(
        GameObject root,
        Button playButton,
        Button upgradeButton,
        Button rankButton,
        Button settingsButton,
        TMP_Text accountCombatPowerText,
        TMP_Text highestWaveText)
    {
        _root = root;
        _playButton = playButton;
        _upgradeButton = upgradeButton;
        _rankButton = rankButton;
        _settingsButton = settingsButton;
        _accountCombatPowerText = accountCombatPowerText;
        _highestWaveText = highestWaveText;
    }

    public void Initialize()
    {
        if (_initialized)
            return;

        _initialized = true;
        _playButton.onClick.AddListener(() => PlayClicked?.Invoke());
        _upgradeButton.onClick.AddListener(() => UpgradeClicked?.Invoke());
        _settingsButton.onClick.AddListener(() => OptionsClicked?.Invoke());

        _rankButton.interactable = false;
    }

    public void RenderProgress(int? accountCombatPower, int highestWave)
    {
        _accountCombatPowerText.text = accountCombatPower?.ToString("N0") ?? "—";
        _highestWaveText.text = highestWave.ToString("N0");
    }

    public void SetVisible(bool visible)
    {
        if (_root != null)
            _root.SetActive(visible);
    }
}
