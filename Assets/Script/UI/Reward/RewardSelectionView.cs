using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class RewardSelectionView : MonoBehaviour
{
    [SerializeField] private RewardCardView _cardPrefab;
    [SerializeField] private Transform _cardContainer;
    [SerializeField] private TMP_Text _selectionProgressText;

    public event Action<RewardData> RewardSelected;

    private readonly List<RewardCardView> _cards = new();
    private int _currentSelection;
    private int _totalSelections;
    private int _remainingSeconds;

    public void Show(IReadOnlyList<RewardData> rewards, int currentSelection, int totalSelections)
    {
        gameObject.SetActive(true);
        EnsureCardCount(rewards.Count);

        _currentSelection = currentSelection;
        _totalSelections = totalSelections;
        RefreshProgressText();

        for (int i = 0; i < _cards.Count; i++)
        {
            bool isActive = i < rewards.Count;
            _cards[i].gameObject.SetActive(isActive);

            if (isActive)
                _cards[i].Bind(rewards[i]);
        }
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    public void SetCountdown(int remainingSeconds)
    {
        _remainingSeconds = Mathf.Max(0, remainingSeconds);
        RefreshProgressText();
    }

    private void EnsureCardCount(int count)
    {
        while (_cards.Count < count)
        {
            RewardCardView card = Instantiate(_cardPrefab, _cardContainer);
            card.Selected += OnRewardSelected;
            _cards.Add(card);
        }
    }

    private void OnRewardSelected(RewardData rewardData)
    {
        foreach (RewardCardView card in _cards)
            card.SetInteractable(false);

        RewardSelected?.Invoke(rewardData);
    }

    private void RefreshProgressText()
    {
        if (_selectionProgressText == null)
            return;

        _selectionProgressText.text =
            $"Reward Selection {_currentSelection} / {_totalSelections}\n" +
            $"Time Left: {_remainingSeconds}s";
    }

    private void OnDestroy()
    {
        foreach (RewardCardView card in _cards)
        {
            if (card != null)
                card.Selected -= OnRewardSelected;
        }
    }
}
