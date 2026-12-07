using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;

public sealed class WaveCheckpointBattle
{
    private readonly WaveCheckpointCatalog _catalog;
    private readonly CoreManager _core;
    private readonly CoreBoundary _coreBoundary;
    private readonly TowerManager _towers;
    private readonly TowerTypeUpgradeState _towerTypes;
    private readonly CoreGoldUpgradeManager _coreGold;
    private readonly TowerGoldUpgradeManager _towerGold;
    private readonly TowerStatModifiers _coreGoldModifiers;
    private readonly GoldManager _gold;
    private readonly PlayerProgression _progression;
    private readonly RewardSelectionManager _rewards;
    private readonly EnemyManager _enemies;
    private readonly ProjectileManager _projectiles;
    private readonly LaserManager _lasers;
    private readonly ExplosionEffectManager _explosions;
    private readonly GameEndRunState _runState;

    public WaveCheckpointBattle(WaveCheckpointCatalog catalog, CoreManager core, CoreBoundary coreBoundary,
        TowerManager towers, TowerTypeUpgradeState towerTypes, CoreGoldUpgradeManager coreGold,
        TowerGoldUpgradeManager towerGold, TowerStatModifiers coreGoldModifiers, GoldManager gold,
        PlayerProgression progression, RewardSelectionManager rewards, EnemyManager enemies,
        ProjectileManager projectiles, LaserManager lasers, ExplosionEffectManager explosions,
        GameEndRunState runState)
    {
        _catalog = catalog;
        _core = core;
        _coreBoundary = coreBoundary;
        _towers = towers;
        _towerTypes = towerTypes;
        _coreGold = coreGold;
        _towerGold = towerGold;
        _coreGoldModifiers = coreGoldModifiers;
        _gold = gold;
        _progression = progression;
        _rewards = rewards;
        _enemies = enemies;
        _projectiles = projectiles;
        _lasers = lasers;
        _explosions = explosions;
        _runState = runState;
    }

    public WaveCheckpointSnapshot Capture(int wave)
    {
        if (_enemies.AliveCount > 0 || _enemies.PendingSpawnCount > 0 || _towers.HasPendingPlacement ||
            _progression.PendingRewardCount > 0 || _rewards.HasUnresolvedChoice ||
            _projectiles.HasPendingCheckpointWork || _lasers.HasPendingCheckpointWork)
            return null;

        var towers = new List<WaveCheckpointTower>();
        var slots = new List<WaveCheckpointSlot>();
        for (int slot = 1; slot <= CoreBoard.SlotCount; slot++)
        {
            if (_core.TryGetSlotEffects(slot, out var effects) && effects.Count > 0)
            {
                slots.Add(new WaveCheckpointSlot
                {
                    Slot = slot,
                    EffectIds = effects.Select(effect => effect.DefinitionId).ToArray()
                });
            }

            if (!_core.TryGetTower(slot, out Tower tower) || !tower.IsAlive)
                continue;

            var saved = new WaveCheckpointTower
            {
                Id = tower.TowerType.ToString(), Slot = slot, HpRatio = tower.Health.CurrentHp / tower.Health.MaxHp,
                GoldLevels = Levels(_catalog.TowerGold.Select(pair =>
                    new KeyValuePair<string, int>(pair.Key, _towerGold.GetLevel(tower, pair.Value)))),
                GoldModifiers = WaveCheckpointCatalog.CaptureModifiers(tower.IndividualGoldModifiers),
                SlotTimers = tower.CaptureSlotTimers()
            };
            tower.Attack.CaptureCheckpoint(saved);
            towers.Add(saved);
        }

        return new WaveCheckpointSnapshot
        {
            Wave = wave, Towers = towers.ToArray(), Slots = slots.ToArray(),
            Gold = _gold.CurrentGold, PlayerLevel = _progression.Level, Experience = _progression.CurrentExperience,
            ContinueUsed = _runState.ContinueUsed, LastDestroyedTower = _towers.CaptureLastDestroyedTower(),
            CoreGold = Levels(_catalog.CoreGold.Select(pair =>
                new KeyValuePair<string, int>(pair.Key, _coreGold.GetLevel(pair.Value)))),
            CoreGoldModifiers = WaveCheckpointCatalog.CaptureModifiers(_coreGoldModifiers),
            TowerTypes = Levels(_catalog.TowerTypes.Select(pair =>
                new KeyValuePair<string, int>(pair.Key, _towerTypes.GetLevel(pair.Value.TowerType)))),
            GlobalRewards = WaveCheckpointCatalog.CaptureModifiers(_towers.GlobalRewardModifiers),
            Rewards = Levels(_rewards.AppliedRewards), RewardRandomState = _rewards.CheckpointRandomState,
            Projectiles = _projectiles.CaptureCheckpoint(), Lasers = _lasers.CaptureCheckpoint()
        };
    }

    private static WaveCheckpointLevel[] Levels(IEnumerable<KeyValuePair<string, int>> values) =>
        values.Where(value => value.Value > 0).OrderBy(value => value.Key, StringComparer.Ordinal)
            .Select(value => new WaveCheckpointLevel { Id = value.Key, Level = value.Value }).ToArray();

    public async UniTask RestoreAsync(WaveCheckpointSnapshot snapshot)
    {
        if (!_catalog.IsValid(snapshot.Wave, snapshot, out _))
            throw new InvalidOperationException("Invalid checkpoint state.");

        _projectiles.CheckpointSuspended = _lasers.CheckpointSuspended = true;
        _towers.SetCurrentWaveNumber(snapshot.Wave);
        foreach (WaveCheckpointSlot slot in snapshot.Slots)
        {
            var effects = slot.EffectIds.Select(id => _catalog.SlotEffects[id].CreateEffect()).ToArray();
            if (!_core.TryAddSlotEffects(new[] { slot.Slot }, effects))
                throw new InvalidOperationException($"Cannot restore effects in slot {slot.Slot}.");
        }

        WaveCheckpointCatalog.RestoreModifiers(_coreGoldModifiers, snapshot.CoreGoldModifiers);
        foreach (WaveCheckpointLevel upgrade in snapshot.CoreGold)
            _coreGold.RestoreLevel(_catalog.CoreGold[upgrade.Id], upgrade.Level);

        foreach (WaveCheckpointLevel upgrade in snapshot.TowerTypes)
        {
            TowerTypeUpgradeData data = _catalog.TowerTypes[upgrade.Id];
            for (int level = 1; level <= upgrade.Level; level++)
                if (!_towerTypes.TryApply(data, level))
                    throw new InvalidOperationException($"Cannot restore {upgrade.Id} tower upgrade.");
        }

        foreach (WaveCheckpointModifier modifier in snapshot.GlobalRewards)
            if (!_towers.TryApplyGlobalStatUpgrade(modifier.Stat, modifier.Kind, modifier.Value))
                throw new InvalidOperationException($"Cannot restore {modifier.Stat} reward.");

        foreach (WaveCheckpointTower saved in snapshot.Towers)
        {
            bool placed = await _towers.TryPlaceTowerAsync(saved.Slot, _catalog.Towers[saved.Id], suspendForCheckpoint: true);
            if (!placed || !_core.TryGetTower(saved.Slot, out Tower tower))
                throw new InvalidOperationException($"Cannot restore tower in slot {saved.Slot}.");

            WaveCheckpointCatalog.RestoreModifiers(tower.IndividualGoldModifiers, saved.GoldModifiers);
            foreach (WaveCheckpointLevel upgrade in saved.GoldLevels)
                _towerGold.RestoreLevel(tower, _catalog.TowerGold[upgrade.Id], upgrade.Level);

            _towers.RefreshRestoredTower(saved.Slot);
            tower.Health.RestoreHpRatio(saved.HpRatio);
            tower.Attack.RestoreCheckpoint(saved);
            tower.RestoreSlotTimers(saved.SlotTimers);
        }

        if (snapshot.LastDestroyedTower != null)
        {
            WaveCheckpointTower saved = snapshot.LastDestroyedTower;
            var modifiers = new TowerStatModifiers();
            WaveCheckpointCatalog.RestoreModifiers(modifiers, saved.GoldModifiers);
            _towers.RestoreLastDestroyedTower(saved, _catalog.Towers[saved.Id], modifiers);
        }

        _runState.RestoreContinueUsed(snapshot.ContinueUsed);
        _rewards.RestoreCheckpoint(snapshot.Rewards, snapshot.RewardRandomState);
        _gold.RestoreBalance(snapshot.Gold);
        _progression.RestoreProgress(snapshot.PlayerLevel, snapshot.Experience);
        await _projectiles.RestoreCheckpointAsync(snapshot.Projectiles, _coreBoundary, _explosions);
        await _lasers.RestoreCheckpointAsync(snapshot.Lasers);
    }

    public void ResumeRestoredCombat()
    {
        for (int slot = 1; slot <= CoreBoard.SlotCount; slot++)
            if (_core.TryGetTower(slot, out Tower tower))
                tower.CheckpointCombatSuspended = false;

        _projectiles.CheckpointSuspended = _lasers.CheckpointSuspended = false;
    }
}
