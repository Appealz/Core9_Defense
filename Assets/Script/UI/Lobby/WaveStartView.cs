using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class WaveStartView : MonoBehaviour
{
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Dropdown _waves;
    [SerializeField] private TMP_Text _nextCheckpoint;
    [SerializeField] private TMP_Text _unavailable;
    [SerializeField] private Button _start;
    [SerializeField] private Button _cancel;

    public event Action<int> WaveSelected;
    public event Action StartClicked;
    public event Action CancelClicked;

    public bool IsVisible => gameObject.activeSelf;
    public bool IsConfigured => _title != null && _waves != null && _nextCheckpoint != null &&
        _unavailable != null && _start != null && _cancel != null;

    public void Configure(TMP_Text title, TMP_Dropdown waves, TMP_Text nextCheckpoint, TMP_Text unavailable,
        Button start, Button cancel)
    {
        _title = title;
        _waves = waves;
        _nextCheckpoint = nextCheckpoint;
        _unavailable = unavailable;
        _start = start;
        _cancel = cancel;
    }

    public void Initialize()
    {
        _waves.onValueChanged.AddListener(index => WaveSelected?.Invoke(index));
        _start.onClick.AddListener(() => StartClicked?.Invoke());
        _cancel.onClick.AddListener(() => CancelClicked?.Invoke());
    }

    public void Render(List<string> waves, int selectedIndex, string account)
    {
        _waves.Hide();
        _waves.ClearOptions();
        _waves.AddOptions(waves);
        _waves.SetValueWithoutNotify(selectedIndex);
        _waves.RefreshShownValue();
        _title.text = GameLocalization.Text("checkpoint.title");
        _nextCheckpoint.text = account;
        _start.GetComponentInChildren<TMP_Text>().text = GameLocalization.Text("label.play");
        _cancel.GetComponentInChildren<TMP_Text>().text = GameLocalization.Text("label.cancel");
    }

    public void RenderSelected(bool canStart, string detail)
    {
        _start.interactable = canStart;
        _unavailable.text = detail;
    }

    public void SetVisible(bool visible)
    {
        if (!visible && IsVisible)
            _waves.Hide();
        if (visible)
            transform.SetAsLastSibling();
        gameObject.SetActive(visible);
    }
}
