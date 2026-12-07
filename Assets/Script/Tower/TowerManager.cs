
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

public class TowerManager : ICoreGoldUpgradeApplier, ITowerGoldUpgradeApplier, IDisposable
{
    public event Action AllTowersDestroyed;
    public event Action<Tower> TowerRemoved;
    public event Action<Tower> TowerStatsChanged;

    private readonly TowerFactory _towerFactory;
    private readonly CoreManager _coreManager;
    private readonly CoreLayout _coreLayout;
    private readonly TowerStatModifiers _globalStatModifiers;
    private readonly TowerStatModifiers _coreGoldStatModifiers;
    private readonly TowerStatModifiers _globalRewardModifiers = new();
    public TowerStatModifiers GlobalRewardModifiers => _globalRewardModifiers;
    public bool HasPendingPlacement => _reservedPlacementSlots.Count > 0;
    private readonly TowerTypeUpgradeState _typeUpgradeState;
    private readonly List<Tower> _activeTowers = new();
    private readonly HashSet<int> _reservedPlacementSlots = new();
    private DestroyedTowerSnapshot _lastDestroyedTower;
    private int _currentWaveNumber = 1;

    public int ActiveTowerCount => _activeTowers.Count;
    public int MaxTowerCount => TowerCapacityPolicy.GetMaxTowerCount(_currentWaveNumber);
    public bool CanRestoreLastDestroyedTower => _lastDestroyedTower != null;

    public TowerManager(
        TowerFactory towerFactory,
        CoreManager coreManager,
        CoreLayout coreLayout,
        TowerStatModifiers globalStatModifiers,
        TowerStatModifiers coreGoldStatModifiers,
        TowerTypeUpgradeState typeUpgradeState)
    {
        _towerFactory = towerFactory;
        _coreManager = coreManager;
        _coreLayout = coreLayout;
        _globalStatModifiers = globalStatModifiers;
        _coreGoldStatModifiers = coreGoldStatModifiers;
        _typeUpgradeState = typeUpgradeState;
        _coreManager.SlotEffectsChanged += HandleSlotEffectsChanged;
        _coreLayout.LayoutChanged += HandleCoreLayoutChanged;
    }

    public async UniTask<bool> TryPlaceTowerAsync(int slotNumber, TowerPartData partData, bool suspendForCheckpoint = false)
    {
        if (!TryReservePlacement(slotNumber))
            return false;

        Tower tower = null;

        try
        {
            tower = await _towerFactory.CreateAsync(partData);

            if (_activeTowers.Count >= MaxTowerCount ||
                !_coreManager.TryPlaceTower(slotNumber, tower))
            {
                _towerFactory.Release(tower);
                tower = null;
                return false;
            }

            tower.CheckpointCombatSuspended = suspendForCheckpoint;
            tower.transform.position = _coreLayout.GetSlotPosition(slotNumber);
            Tower placedTower = tower;
            tower.Health.Died += () => HandleTowerDied(placedTower);
            _activeTowers.Add(tower);
            RefreshTowerForSlot(slotNumber);

            tower = null;
            return true;
        }
        catch
        {
            if (tower != null)
                _towerFactory.Release(tower);

            throw;
        }
        finally
        {
            _reservedPlacementSlots.Remove(slotNumber);
        }
    }

    public bool CanPlaceNextTower()
    {
        return ActiveTowerCount + _reservedPlacementSlots.Count < MaxTowerCount &&
            TryFindAvailablePlacementSlotNumber(out _);
    }

    public async UniTask<bool> TryPlaceNextTowerAsync(TowerPartData partData)
    {
        if (!CanPlaceNextTower() || !TryFindAvailablePlacementSlotNumber(out int slotNumber))
            return false;

        return await TryPlaceTowerAsync(slotNumber, partData);
    }

    public void SetCurrentWaveNumber(int waveNumber)
    {
        _currentWaveNumber = waveNumber < 1 ? 1 : waveNumber;
    }

    public bool TryMoveOrSwapTower(int fromSlotNumber, int toSlotNumber)
    {
        if (!_coreManager.TryGetTower(fromSlotNumber, out Tower movingTower))
            return false;

        _coreManager.TryGetTower(toSlotNumber, out Tower targetTower);

        if (!_coreManager.TryMoveOrSwapTower(fromSlotNumber, toSlotNumber))
            return false;

        movingTower.transform.position = _coreLayout.GetSlotPosition(toSlotNumber);

        if (targetTower != null)
            targetTower.transform.position = _coreLayout.GetSlotPosition(fromSlotNumber);

        RefreshTowerForSlot(fromSlotNumber);
        RefreshTowerForSlot(toSlotNumber);

        return true;
    }

    public bool TryApplyGlobalStatUpgrade(TowerStatType statType, StatModifierType modifierType, float value)
    {
        if (!_globalStatModifiers.TryAdd(statType, modifierType, value))
            return false;

        _globalRewardModifiers.TryAdd(statType, modifierType, value);
        RefreshAllTowers();

        return true;
    }

    public bool CanApplyCoreGoldUpgrade(TowerStatType statType, float flatValue)
    {
        return TowerStatModifiers.CanModify(statType, StatModifierType.Flat, flatValue);
    }

    public bool TryApplyCoreGoldUpgrade(TowerStatType statType, float flatValue)
    {
        if (!CanApplyCoreGoldUpgrade(statType, flatValue) ||
            !_coreGoldStatModifiers.TryAdd(statType, StatModifierType.Flat, flatValue))
        {
            return false;
        }

        try
        {
            RefreshAllTowers();
            return true;
        }
        catch
        {
            _coreGoldStatModifiers.TryRemove(statType, StatModifierType.Flat, flatValue);

            try
            {
                RefreshAllTowers();
            }
            catch
            {
                // Preserve the purchase failure after restoring the modifier state.
            }

            return false;
        }
    }

    public bool IsTowerActive(Tower tower)
    {
        return tower != null && tower.IsAlive && _activeTowers.Contains(tower);
    }

    public bool TryGetStatSummary(Tower tower, out TowerStatSummary summary)
    {
        if (!IsTowerActive(tower) || tower.Stats == null)
        {
            summary = default;
            return false;
        }

        TowerStatModifiers typeModifiers = _typeUpgradeState.GetStatModifiers(tower.TowerType);
        summary = tower.Stats.CreateStatSummary(
            _globalStatModifiers,
            _coreGoldStatModifiers,
            typeModifiers,
            tower.IndividualGoldModifiers);
        return true;
    }

    public bool CanApplyTowerGoldUpgrade(Tower tower, TowerStatType statType, float flatValue)
    {
        return IsTowerActive(tower) &&
            TowerStatModifiers.CanModify(statType, StatModifierType.Flat, flatValue) &&
            (statType == TowerStatType.AttackDamage ||
             statType == TowerStatType.AttackSpeed ||
             statType == TowerStatType.MaxHp);
    }

    public bool TryApplyTowerGoldUpgrade(Tower tower, TowerStatType statType, float flatValue)
    {
        if (!CanApplyTowerGoldUpgrade(tower, statType, flatValue) ||
            !tower.IndividualGoldModifiers.TryAdd(statType, StatModifierType.Flat, flatValue))
        {
            return false;
        }

        try
        {
            if (!_coreManager.TryFindTowerSlotNumber(tower, out int slotNumber))
                throw new InvalidOperationException("The tower is not placed in a core slot.");

            RefreshTowerForSlot(slotNumber, false);
            return true;
        }
        catch
        {
            tower.IndividualGoldModifiers.TryRemove(statType, StatModifierType.Flat, flatValue);

            if (_coreManager.TryFindTowerSlotNumber(tower, out int slotNumber))
            {
                try
                {
                    RefreshTowerForSlot(slotNumber, false);
                }
                catch
                {
                    // Keep the original transaction failure after restoring modifier state.
                }
            }

            return false;
        }
    }

    public bool HasTowerType(TowerType towerType)
    {
        for (int i = 0; i < _activeTowers.Count; i++)
        {
            if (_activeTowers[i] != null && _activeTowers[i].TowerType == towerType)
                return true;
        }

        return false;
    }

    public int GetTowerTypeUpgradeLevel(TowerType towerType) => _typeUpgradeState.GetLevel(towerType);
    public int GetTowerTypeUpgradeMaxLevel(TowerType towerType) => _typeUpgradeState.GetMaxLevel(towerType);

    public bool CanApplyTowerTypeUpgrade(TowerTypeUpgradeData data, int targetLevel)
    {
        return data != null && HasTowerType(data.TowerType) && _typeUpgradeState.CanApply(data, targetLevel);
    }

    public bool TryApplyTowerTypeUpgrade(TowerTypeUpgradeData data, int targetLevel)
    {
        if (!CanApplyTowerTypeUpgrade(data, targetLevel) || !_typeUpgradeState.TryApply(data, targetLevel))
            return false;

        for (int slotNumber = 1; slotNumber <= CoreBoard.SlotCount; slotNumber++)
        {
            if (_coreManager.TryGetTower(slotNumber, out Tower tower) && tower.TowerType == data.TowerType)
                RefreshTowerForSlot(slotNumber, false);
        }

        return true;
    }

    public async UniTask<bool> TryRestoreLastDestroyedTowerAsync()
    {
        DestroyedTowerSnapshot snapshot = _lastDestroyedTower;

        if (snapshot == null || snapshot.PartData == null)
            return false;

        bool isPlaced = await TryPlaceTowerAsync(snapshot.SlotNumber, snapshot.PartData);

        if (!isPlaced || !_coreManager.TryGetTower(snapshot.SlotNumber, out Tower tower))
            return false;

        tower.IndividualGoldModifiers.CopyFrom(snapshot.IndividualGoldModifiers);
        RefreshTowerForSlot(snapshot.SlotNumber);
        _lastDestroyedTower = null;
        return true;
    }

    public WaveCheckpointTower CaptureLastDestroyedTower()
    {
        if (_lastDestroyedTower == null)
            return null;

        return new WaveCheckpointTower
        {
            Id = _lastDestroyedTower.PartData.TowerType.ToString(),
            Slot = _lastDestroyedTower.SlotNumber,
            HpRatio = 0,
            GoldLevels = Array.Empty<WaveCheckpointLevel>(),
            GoldModifiers = WaveCheckpointCatalog.CaptureModifiers(_lastDestroyedTower.IndividualGoldModifiers),
            SlotTimers = Array.Empty<float>()
        };
    }

    public void RestoreLastDestroyedTower(WaveCheckpointTower saved, TowerPartData partData,
        TowerStatModifiers goldModifiers)
    {
        _lastDestroyedTower = new DestroyedTowerSnapshot(saved.Slot, partData, goldModifiers);
    }

    public void RefreshRestoredTower(int slot) => RefreshTowerForSlot(slot, false);

    private void HandleSlotEffectsChanged(int slotNumber)
    {
        RefreshTowerForSlot(slotNumber);
    }

    private bool TryReservePlacement(int slotNumber)
    {
        if (slotNumber < 1 || slotNumber > CoreBoard.SlotCount ||
            ActiveTowerCount + _reservedPlacementSlots.Count >= MaxTowerCount ||
            _reservedPlacementSlots.Contains(slotNumber) ||
            _coreManager.TryGetTower(slotNumber, out _))
        {
            return false;
        }

        return _reservedPlacementSlots.Add(slotNumber);
    }

    private bool TryFindAvailablePlacementSlotNumber(out int slotNumber)
    {
        return _coreManager.TryFindPlacementSlotNumber(_reservedPlacementSlots, out slotNumber);
    }

    private void HandleCoreLayoutChanged()
    {
        for (int slotNumber = 1; slotNumber <= CoreBoard.SlotCount; slotNumber++)
        {
            if (_coreManager.TryGetTower(slotNumber, out Tower tower))
                tower.transform.position = _coreLayout.GetSlotPosition(slotNumber);
        }
    }

    private void RefreshTowerForSlot(int slotNumber, bool rebindRuntimeEffects = true)
    {
        if (!_coreManager.TryGetTower(slotNumber, out Tower tower) ||
            !_coreManager.TryGetSlotEffects(slotNumber, out IReadOnlyList<CoreSlotEffect> effects))
        {
            return;
        }

        TowerStatModifiers slotModifiers = new TowerStatModifiers();

        for (int i = 0; i < effects.Count; i++)
            effects[i].AddStatModifiers(slotModifiers);

        TowerStatModifiers typeModifiers = _typeUpgradeState.GetStatModifiers(tower.TowerType);
        tower.Stats.ApplyModifiers(
            _globalStatModifiers,
            _coreGoldStatModifiers,
            slotModifiers,
            typeModifiers,
            tower.IndividualGoldModifiers);
        tower.Health.UpdateMaxHp(tower.Stats.MaxHp);
        tower.RefreshAttackEffect();
        TowerStatsChanged?.Invoke(tower);

        if (rebindRuntimeEffects)
            tower.BindSlotEffects(effects);
    }

    private void RefreshAllTowers()
    {
        for (int slotNumber = 1; slotNumber <= CoreBoard.SlotCount; slotNumber++)
            RefreshTowerForSlot(slotNumber, false);
    }

    private void HandleTowerDied(Tower tower)
    {
        if (!_activeTowers.Remove(tower))
            return;

        if (_coreManager.TryFindTowerSlotNumber(tower, out int destroyedSlotNumber))
        {
            _lastDestroyedTower = new DestroyedTowerSnapshot(
                destroyedSlotNumber,
                tower.PartData,
                tower.IndividualGoldModifiers.Clone());
        }

        bool removedFromBoard = _coreManager.TryRemoveTower(tower);

        TowerRemoved?.Invoke(tower);

        if (!removedFromBoard)
            return;

        _towerFactory.Release(tower);

        if (!_coreManager.HasAnyTower())
            AllTowersDestroyed?.Invoke();
    }

    public void Dispose()
    {
        _coreManager.SlotEffectsChanged -= HandleSlotEffectsChanged;
        _coreLayout.LayoutChanged -= HandleCoreLayoutChanged;
    }

    private sealed class DestroyedTowerSnapshot
    {
        public int SlotNumber { get; }
        public TowerPartData PartData { get; }
        public TowerStatModifiers IndividualGoldModifiers { get; }

        public DestroyedTowerSnapshot(
            int slotNumber,
            TowerPartData partData,
            TowerStatModifiers individualGoldModifiers)
        {
            SlotNumber = slotNumber;
            PartData = partData;
            IndividualGoldModifiers = individualGoldModifiers;
        }
    }
}
