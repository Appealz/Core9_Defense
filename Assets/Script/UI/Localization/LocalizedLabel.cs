using TMPro;
using UnityEngine;

[RequireComponent(typeof(TMP_Text))]
public sealed class LocalizedLabel : MonoBehaviour
{
    [SerializeField] private string _key;
    private TMP_Text _label;
    private string _fallback;

    private void Awake()
    {
        _label = GetComponent<TMP_Text>();
        _fallback = _label.text;
    }

    private void OnEnable()
    {
        GameLocalization.Changed += Refresh;
        Refresh();
    }

    private void OnDisable() => GameLocalization.Changed -= Refresh;

    private void Refresh()
    {
        if (!string.IsNullOrEmpty(_key))
            _label.text = GameLocalization.Content(_key, _fallback);
    }
}
