using System;
using System.Collections.Generic;
using System.Linq;

public sealed class WaveCheckpointCatalog
{
    private readonly PlayerLevelData _playerLevels;
    public IReadOnlyDictionary<string, TowerPartData> Towers { get; }
    public IReadOnlyDictionary<string, TowerTypeUpgradeData> TowerTypes { get; }
    public IReadOnlyDictionary<string, TowerGoldUpgradeData> TowerGold { get; }
    public IReadOnlyDictionary<string, CoreGoldUpgradeData> CoreGold { get; }
    public IReadOnlyDictionary<string, CoreSlotEffectDefinition> SlotEffects { get; }
    private readonly HashSet<string> _rewardIds;

    public WaveCheckpointCatalog(GameStartData data)
    {
        _playerLevels = data.Balance.PlayerLevels;
        Towers = data.Towers.TowerParts.Where(item => item != null)
            .ToDictionary(item => item.TowerType.ToString(), StringComparer.Ordinal);
        TowerTypes = data.Towers.TowerTypeUpgrades.Where(item => item != null)
            .ToDictionary(item => item.TowerType.ToString(), StringComparer.Ordinal);
        TowerGold = data.Towers.TowerGoldUpgrades.Where(item => item != null)
            .ToDictionary(item => item.UpgradeId, StringComparer.Ordinal);
        CoreGold = data.Towers.CoreGoldUpgrades.Where(item => item != null)
            .ToDictionary(item => item.UpgradeId, StringComparer.Ordinal);
        _rewardIds = new HashSet<string>(data.Rewards.Rewards.Where(item => item != null)
            .Select(item => item.RewardId), StringComparer.Ordinal);
        SlotEffects = data.Rewards.Rewards.Where(item => item != null)
            .Select(item => item.RewardDefinition).OfType<CoreSlotEnhancementRewardDefinition>()
            .SelectMany(item => item.Effects).Where(item => item != null).Distinct()
            .ToDictionary(item => item.SlotEffectId, StringComparer.Ordinal);
    }

    public bool IsValid(int wave, WaveCheckpointSnapshot candidate, out WaveCheckpointSnapshot snapshot)
    {
        snapshot = null;
        if (candidate == null || wave <= 1 || candidate.Wave != wave ||
            candidate.Version != WaveCheckpointSnapshot.CurrentVersion ||
            candidate.Gold < 0 || candidate.PlayerLevel < 1 || candidate.Experience < 0 ||
            candidate.Experience >= _playerLevels.GetRequiredExperience(candidate.PlayerLevel) ||
            candidate.RewardRandomState == 0 ||
            !ValidModifiers(candidate.GlobalRewards) || !ValidModifiers(candidate.CoreGoldModifiers) ||
            !ValidLevels(candidate.CoreGold, (id, level) =>
                CoreGold.TryGetValue(id, out var data) && (!data.HasMaxLevel || level <= data.MaxLevel)) ||
            !ValidLevels(candidate.TowerTypes, (id, level) =>
                TowerTypes.TryGetValue(id, out var data) && level <= data.MaxLevel) ||
            !ValidLevels(candidate.Rewards, (id, _) => _rewardIds.Contains(id)) ||
            !ValidSlots(candidate.Slots) || !ValidTowers(candidate, wave) ||
            candidate.Projectiles == null || !candidate.Projectiles.All(ValidProjectile) ||
            candidate.Lasers == null || !candidate.Lasers.All(ValidLaser))
            return false;

        snapshot = candidate;
        return true;
    }

    private bool ValidSlots(WaveCheckpointSlot[] slots)
    {
        var used = new HashSet<int>();
        return slots != null && slots.All(slot =>
        {
            if (slot == null || !ValidSlot(slot.Slot) || !used.Add(slot.Slot) ||
                slot.EffectIds == null || slot.EffectIds.Length == 0 ||
                slot.EffectIds.Any(id => id == null || !SlotEffects.ContainsKey(id)))
                return false;

            var effects = slot.EffectIds.Select(id => SlotEffects[id].CreateEffect()).ToArray();
            return new CoreSlot(slot.Slot).CanAddEffects(effects);
        });
    }

    private bool ValidTowers(WaveCheckpointSnapshot candidate, int wave)
    {
        var positions = new HashSet<int>();
        if (candidate.Towers == null || candidate.Towers.Length == 0 ||
            candidate.Towers.Length > TowerCapacityPolicy.GetMaxTowerCount(wave))
            return false;

        foreach (WaveCheckpointTower tower in candidate.Towers)
        {
            if (!ValidTower(tower, false) || !positions.Add(tower.Slot))
                return false;
            WaveCheckpointSlot slot = Array.Find(candidate.Slots, item => item.Slot == tower.Slot);
            int regenCount = slot?.EffectIds.Count(id => SlotEffects[id] is HealthRegenerationCoreSlotEffectDefinition) ?? 0;
            if (tower.SlotTimers.Length != regenCount)
                return false;
        }

        return candidate.LastDestroyedTower == null || ValidTower(candidate.LastDestroyedTower, true);
    }

    private bool ValidTower(WaveCheckpointTower tower, bool destroyed)
    {
        return tower != null && tower.Id != null && Towers.TryGetValue(tower.Id, out TowerPartData part) &&
            ValidSlot(tower.Slot) && Finite(tower.HpRatio) &&
            (destroyed ? tower.HpRatio == 0f : tower.HpRatio > 0f && tower.HpRatio <= 1f) &&
            NonNegative(tower.AttackRemaining) && NonNegative(tower.BurstTimer) && tower.BurstShots >= 0 &&
            (tower.BurstShots == 0 || part.FireModeDefinition is BurstFireModeDefinition) &&
            ValidModifiers(tower.GoldModifiers) && tower.SlotTimers != null && tower.SlotTimers.All(NonNegative) &&
            ValidLevels(tower.GoldLevels, (id, level) =>
                TowerGold.TryGetValue(id, out var data) && (!data.HasMaxLevel || level <= data.MaxLevel));
    }

    private static bool ValidProjectile(WaveCheckpointProjectile item) =>
        item != null && Enum.IsDefined(typeof(WaveCheckpointImpact), item.Impact) &&
        ValidPoint(item.Position) && ValidPoint(item.DirectionOrTarget) &&
        Positive(item.Damage) && Positive(item.Speed) && Positive(item.Lifetime) &&
        NonNegative(item.CollisionRadius) && (item.Impact != WaveCheckpointImpact.Core || !item.Homing) &&
        (item.Impact != WaveCheckpointImpact.Explosion || Positive(item.ExplosionRadius)) &&
        (item.Homing || (Positive(item.Distance) && item.DirectionOrTarget.ToVector().sqrMagnitude > 0f));

    private static bool ValidLaser(WaveCheckpointLaser item) =>
        item != null && ValidPoint(item.Origin) && ValidPoint(item.End) &&
        ValidPoint(item.BoundsMin) && ValidPoint(item.BoundsMax) &&
        item.End.ToVector() != item.Origin.ToVector() && item.BoundsMax.X > item.BoundsMin.X &&
        item.BoundsMax.Y > item.BoundsMin.Y && Positive(item.Damage) && Positive(item.Width) &&
        Positive(item.Remaining) && Positive(item.DamageInterval) && Finite(item.DamageTimer);

    private static bool ValidPoint(WaveCheckpointPoint point) => Finite(point.X) && Finite(point.Y) && Finite(point.Z);
    private static bool ValidSlot(int slot) => slot >= 1 && slot <= CoreBoard.SlotCount;
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool NonNegative(float value) => value >= 0f && Finite(value);
    private static bool Positive(float value) => value > 0f && Finite(value);

    private static bool ValidLevels(WaveCheckpointLevel[] levels, Func<string, int, bool> valid)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        return levels != null && levels.All(item => item != null && !string.IsNullOrEmpty(item.Id) &&
            item.Level > 0 && used.Add(item.Id) && valid(item.Id, item.Level));
    }

    private static bool ValidModifiers(WaveCheckpointModifier[] modifiers) =>
        modifiers != null && modifiers.All(item => item != null &&
            TowerStatModifiers.CanModify(item.Stat, item.Kind, item.Value)) &&
        modifiers.Select(item => (item.Stat, item.Kind)).Distinct().Count() == modifiers.Length;

    public static WaveCheckpointModifier[] CaptureModifiers(TowerStatModifiers source)
    {
        var result = new List<WaveCheckpointModifier>();
        foreach (TowerStatType stat in Enum.GetValues(typeof(TowerStatType)))
        {
            float flat = source.GetFlat(stat);
            float percent = source.GetPercent(stat);
            if (flat > 0f)
                result.Add(new WaveCheckpointModifier { Stat = stat, Kind = StatModifierType.Flat, Value = flat });
            if (percent > 0f)
                result.Add(new WaveCheckpointModifier { Stat = stat, Kind = StatModifierType.Percent, Value = percent });
        }

        return result.ToArray();
    }

    public static void RestoreModifiers(TowerStatModifiers target, WaveCheckpointModifier[] values)
    {
        foreach (WaveCheckpointModifier modifier in values)
            if (!target.TryAdd(modifier.Stat, modifier.Kind, modifier.Value))
                throw new InvalidOperationException($"Cannot restore {modifier.Stat} checkpoint modifier.");
    }
}
