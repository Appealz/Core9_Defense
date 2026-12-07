using UnityEngine;
using UnityEngine.Localization.Tables;

public sealed class Core9StringTables : ScriptableObject
{
    [SerializeField] private StringTable _english;
    [SerializeField] private StringTable _korean;

    public StringTable English => _english;
    public StringTable Korean => _korean;
}
