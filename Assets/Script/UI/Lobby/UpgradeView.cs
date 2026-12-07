using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class UpgradeView : MonoBehaviour
{
    private static readonly Color ActiveTabColor = new Color(0.96f, 0.97f, 1f, 1f);
    private static readonly Color IdleTabColor = new Color(0.13f, 0.16f, 0.22f, 1f);

    [SerializeField] private GameObject _root;
    [SerializeField] private Button _backButton;
    [SerializeField] private TMP_Text _currencyText;
    [SerializeField] private Button _coreTabButton;
    [SerializeField] private Image _coreTabImage;
    [SerializeField] private TMP_Text _coreTabText;
    [SerializeField] private Button _towerTabButton;
    [SerializeField] private Image _towerTabImage;
    [SerializeField] private TMP_Text _towerTabText;
    [SerializeField] private GameObject _towerSelectorRoot;
    [SerializeField] private TMP_Text _targetNameText;
    [SerializeField] private TowerSelectionItemView[] _towerItems;
    [SerializeField] private UpgradeRowView[] _flatRows;
    [SerializeField] private UpgradeRowView[] _rateRows;

    private bool _initialized;

    public event Action BackClicked;
    public event Action<PermanentUpgradeTarget> TargetClicked;
    public event Action<TowerType> TowerClicked;
    public event Action<PermanentUpgradeKind, TowerStatType> PurchaseClicked;

    public bool IsVisible => _root != null && _root.activeSelf;

    public void Configure(
        GameObject root,
        Button backButton,
        TMP_Text currencyText,
        Button coreTabButton,
        Image coreTabImage,
        TMP_Text coreTabText,
        Button towerTabButton,
        Image towerTabImage,
        TMP_Text towerTabText,
        GameObject towerSelectorRoot,
        TMP_Text targetNameText,
        TowerSelectionItemView[] towerItems,
        UpgradeRowView[] flatRows,
        UpgradeRowView[] rateRows)
    {
        _root = root;
        _backButton = backButton;
        _currencyText = currencyText;
        _coreTabButton = coreTabButton;
        _coreTabImage = coreTabImage;
        _coreTabText = coreTabText;
        _towerTabButton = towerTabButton;
        _towerTabImage = towerTabImage;
        _towerTabText = towerTabText;
        _towerSelectorRoot = towerSelectorRoot;
        _targetNameText = targetNameText;
        _towerItems = towerItems;
        _flatRows = flatRows;
        _rateRows = rateRows;
    }

    public void Initialize() => Initialize(null);

    public void Initialize(IReadOnlyList<TowerPartData> towers, int flatStatCount = 3)
    {
        if (_initialized)
            return;

        _initialized = true;
        _backButton.onClick.AddListener(() => BackClicked?.Invoke());
        _coreTabButton.onClick.AddListener(() => TargetClicked?.Invoke(PermanentUpgradeTarget.Core));
        _towerTabButton.onClick.AddListener(() => TargetClicked?.Invoke(PermanentUpgradeTarget.Tower));

        if (towers != null && towers.Count > 0)
            ConfigureTowerItems(towers);

        for (int i = 0; i < _towerItems.Length; i++)
        {
            _towerItems[i].Initialize();
            _towerItems[i].Clicked += HandleTowerClicked;
        }

        if (flatStatCount > _flatRows.Length)
            MakeUpgradeListScrollable((RectTransform)_flatRows[0].transform.parent);

        InitializeRows(ref _flatRows, flatStatCount);
        InitializeRows(ref _rateRows, _rateRows.Length);
    }

    private void ConfigureTowerItems(IReadOnlyList<TowerPartData> towers)
    {
        if (_towerItems == null || _towerItems.Length == 0)
            throw new InvalidOperationException("UpgradeView requires at least one tower item template.");

        var items = new List<TowerSelectionItemView>(_towerItems);

        while (items.Count < towers.Count)
        {
            TowerSelectionItemView clone = Instantiate(
                items[0],
                items[0].transform.parent,
                false);
            clone.name = $"TowerSelectionItem_{items.Count}";
            items.Add(clone);
        }

        _towerItems = items.ToArray();

        for (int i = 0; i < _towerItems.Length; i++)
        {
            bool registered = i < towers.Count && towers[i] != null;
            _towerItems[i].gameObject.SetActive(registered);

            if (registered)
                _towerItems[i].ConfigureTowerPart(towers[i]);
        }
    }

    public void SetVisible(bool visible)
    {
        if (_root != null)
            _root.SetActive(visible);
    }

    public void Render(
        PermanentUpgradeTarget target,
        TowerType selectedTower,
        int balance,
        IReadOnlyList<UpgradeRowDisplayData> flatRows,
        IReadOnlyList<UpgradeRowDisplayData> rateRows,
        CombatPowerResult? combatPower = null)
    {
        bool coreSelected = target == PermanentUpgradeTarget.Core;
        _currencyText.text = balance.ToString("N0");
        _coreTabImage.color = coreSelected ? ActiveTabColor : IdleTabColor;
        _towerTabImage.color = coreSelected ? IdleTabColor : ActiveTabColor;
        _coreTabText.color = coreSelected ? Color.black : Color.white;
        _towerTabText.color = coreSelected ? Color.white : Color.black;
        _towerSelectorRoot.SetActive(!coreSelected);
        _targetNameText.text = coreSelected ? GameLocalization.Text("upgrade.allTowers") : GameLocalization.Tower(selectedTower).ToUpperInvariant();
        if (!coreSelected && combatPower is CombatPowerResult stats)
        {
            _targetNameText.text = GameLocalization.Text("upgrade.target", _targetNameText.text, stats.DisplayValue,
                stats.CriticalChance * 100f, stats.CriticalDamageMultiplier * 100f);
        }

        for (int i = 0; i < _towerItems.Length; i++)
            _towerItems[i].SetSelected(_towerItems[i].TowerType == selectedTower);

        RenderRows(_flatRows, flatRows);
        RenderRows(_rateRows, rateRows);
    }

    private void InitializeRows(ref UpgradeRowView[] rows, int statCount)
    {
        int originalCount = rows.Length;
        if (statCount > originalCount)
            Array.Resize(ref rows, statCount);

        for (int i = originalCount; i < rows.Length; i++)
        {
            UpgradeRowView previous = rows[i - 1];
            rows[i] = Instantiate(previous, previous.transform.parent, false);
            rows[i].transform.SetSiblingIndex(previous.transform.GetSiblingIndex() + 1);
        }

        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].Initialize();
            rows[i].PurchaseClicked += HandlePurchaseClicked;
        }
    }

    private static void MakeUpgradeListScrollable(RectTransform content)
    {
        var viewportObject = new GameObject(
            "UpgradeListViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        var viewport = (RectTransform)viewportObject.transform;
        viewport.SetParent(content.parent, false);
        viewport.SetSiblingIndex(content.GetSiblingIndex());
        viewport.anchorMin = content.anchorMin;
        viewport.anchorMax = content.anchorMax;
        viewport.offsetMin = content.offsetMin;
        viewport.offsetMax = content.offsetMax;
        viewportObject.GetComponent<Image>().color = Color.clear;

        content.SetParent(viewport, false);
        content.anchorMin = Vector2.up;
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = viewportObject.GetComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 35f;
    }

    private static void RenderRows(UpgradeRowView[] rowViews, IReadOnlyList<UpgradeRowDisplayData> rows)
    {
        for (int i = 0; i < rowViews.Length; i++)
        {
            bool visible = i < rows.Count && !string.IsNullOrEmpty(rows[i].DisplayName);
            rowViews[i].gameObject.SetActive(visible);
            if (visible)
                rowViews[i].Render(rows[i]);
        }
    }

    private void HandleTowerClicked(TowerType towerType) => TowerClicked?.Invoke(towerType);

    private void HandlePurchaseClicked(PermanentUpgradeKind kind, TowerStatType statType)
    {
        PurchaseClicked?.Invoke(kind, statType);
    }
}
