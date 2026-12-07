using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Core9.DataTables.Editor
{
    public static class Core9DataTableDiffEngine
    {
        internal const string GameStartDataPath = "Assets/Script/Game/GameStartData.asset";

        public static void AppendDiff(DataTableSet data, DataTableReport report)
        {
            GameStartData startData = AssetDatabase.LoadAssetAtPath<GameStartData>(GameStartDataPath);

            AppendDiff(data, report, startData);
        }

        public static void AppendDiff(DataTableSet data, DataTableReport report, GameStartData startData)
        {
            AppendDiff(data, report, startData, null);
        }

        internal static void AppendDiff(
            DataTableSet data,
            DataTableReport report,
            GameStartData startData,
            IReadOnlyDictionary<string, CoreSlotEffectDefinition> slotEffects)
        {

            if (startData == null)
            {
                AddError(report, "GameStartData", string.Empty, string.Empty, "GameStartData asset is missing.");
                return;
            }

            Dictionary<string, CoreSlotPatternData> patterns = LoadById<CoreSlotPatternData>(
                "Assets/Script/Core/Enhancement", pattern => pattern.PatternId, "PatternId", report);
            IReadOnlyDictionary<string, CoreSlotEffectDefinition> effects = slotEffects ??
                LoadById<CoreSlotEffectDefinition>(
                    "Assets/Script/Core/Enhancement", effect => effect.SlotEffectId, "SlotEffectId", report);

            CompareCore(data, report, startData, effects);
            CompareEnemies(data, report, startData);
            CompareGameConfig(data, report, startData);
            CompareGems(data, report, startData);
            CompareRewards(data, report, startData, patterns, effects);
            CompareTowers(data, report, startData);
            CompareWaves(data, report, startData);
            AddUnityOnlyFieldWarnings(report);
        }

        private static void CompareCore(
            DataTableSet data,
            DataTableReport report,
            GameStartData startData,
            IReadOnlyDictionary<string, CoreSlotEffectDefinition> effects)
        {
            if (data.TryGetSheet("Core_Table.xlsx", "CoreGoldUpgrade", out DataTableSheet goldSheet))
            {
                Dictionary<string, CoreGoldUpgradeData> upgrades = startData.Towers.CoreGoldUpgrades
                    .Where(value => value != null)
                    .ToDictionary(value => value.UpgradeId, StringComparer.Ordinal);

                foreach (DataTableRow row in goldSheet.Rows)
                {
                    string id = row.GetValue("UpgradeId");

                    if (!TryGet(upgrades, id, "CoreGoldUpgrade", report, out CoreGoldUpgradeData upgrade))
                        continue;

                    Compare(row, report, "CoreGoldUpgrade", id, "Scope", "Core");
                    Compare(row, report, "CoreGoldUpgrade", id, "UpgradeId", upgrade.UpgradeId);
                    Compare(row, report, "CoreGoldUpgrade", id, "StatType", upgrade.StatType);
                    Compare(row, report, "CoreGoldUpgrade", id, "IncreasePerLevel", upgrade.FlatIncreasePerLevel);
                    Compare(row, report, "CoreGoldUpgrade", id, "BaseCost", upgrade.BaseCost);
                    Compare(row, report, "CoreGoldUpgrade", id, "CostGrowth", upgrade.CostGrowth);
                    Compare(row, report, "CoreGoldUpgrade", id, "CostGrowthValue", upgrade.CostGrowthValue);
                    Compare(row, report, "CoreGoldUpgrade", id, "HasMaxLevel", upgrade.HasMaxLevel);
                    Compare(row, report, "CoreGoldUpgrade", id, "MaxLevel", upgrade.MaxLevel);
                }
            }

            if (data.TryGetSheet("Core_Table.xlsx", "CoreSlotEffect", out DataTableSheet effectSheet))
            {
                foreach (DataTableRow row in effectSheet.Rows)
                {
                    string id = row.GetValue("SlotEffectId");

                    if (!TryGet(effects, id, "CoreSlotEffect", report, out CoreSlotEffectDefinition effect))
                        continue;

                    Compare(row, report, "CoreSlotEffect", id, "SlotEffectId", effect.SlotEffectId);
                    Compare(row, report, "CoreSlotEffect", id, "EffectId", GetField(effect, "_effectId"));
                    Compare(row, report, "CoreSlotEffect", id, "MaxStackCount", GetField(effect, "_maxStackCount"));
                    object statType = effect is HealthRegenerationCoreSlotEffectDefinition
                        ? "HealthRegeneration"
                        : GetField(effect, "_statType");
                    object modifierType = effect is HealthRegenerationCoreSlotEffectDefinition
                        ? "Healing"
                        : GetField(effect, "_modifierType");
                    Compare(row, report, "CoreSlotEffect", id, "StatType", statType);
                    Compare(row, report, "CoreSlotEffect", id, "ModifierType", modifierType);
                    Compare(row, report, "CoreSlotEffect", id, "Value", GetField(effect, "_value"));
                    Compare(row, report, "CoreSlotEffect", id, "MaxTotalValue", GetField(effect, "_maxTotalValue"));
                    Compare(row, report, "CoreSlotEffect", id, "FlatHealing", GetField(effect, "_flatHealing"));
                    Compare(row, report, "CoreSlotEffect", id, "MaxHpPercentHealing", GetField(effect, "_maxHpPercentHealing"));
                    Compare(row, report, "CoreSlotEffect", id, "Interval", GetField(effect, "_interval"));
                }
            }
        }

        private static void CompareEnemies(DataTableSet data, DataTableReport report, GameStartData startData)
        {
            Dictionary<string, EnemyConfig> enemies = startData.Enemies.Entries
                .Where(entry => entry != null && entry.Config != null)
                .ToDictionary(entry => entry.Id, entry => entry.Config, StringComparer.Ordinal);
            Dictionary<EnemyConfig, string> enemyIds = enemies.ToDictionary(pair => pair.Value, pair => pair.Key);

            if (data.TryGetSheet("Enemy_Table.xlsx", "Enemy", out DataTableSheet enemySheet))
            {
                foreach (DataTableRow row in enemySheet.Rows)
                {
                    string id = row.GetValue("EnemyId");

                    if (!TryGet(enemies, id, "Enemy", report, out EnemyConfig enemy))
                        continue;

                    Compare(row, report, "Enemy", id, "EnemyId", id);
                    Compare(row, report, "Enemy", id, "Role", enemy.Role);
                    Compare(row, report, "Enemy", id, "MaxHp", enemy.MaxHp);
                    Compare(row, report, "Enemy", id, "AttackDamage", enemy.AttackDamage);
                    Compare(row, report, "Enemy", id, "MoveSpeed", enemy.MoveSpeed);
                    Compare(row, report, "Enemy", id, "AttackRange", enemy.AttackRange);
                    Compare(row, report, "Enemy", id, "AttackCooldown", enemy.AttackCooldown);
                    Compare(row, report, "Enemy", id, "GoldReward", enemy.GoldReward);
                    Compare(row, report, "Enemy", id, "ExperienceReward", enemy.ExperienceReward);
                    Compare(row, report, "Enemy", id, "MovementType", TypeName(enemy.MovementDefinition));
                    Compare(row, report, "Enemy", id, "AttackType", TypeName(enemy.AttackDefinition));
                    Compare(row, report, "Enemy", id, "AbilityType", TypeName(enemy.AbilityDefinition));
                    Compare(row, report, "Enemy", id, "DeathType", TypeName(enemy.DeathBehaviorDefinition));
                }
            }

            if (data.TryGetSheet("Enemy_Table.xlsx", "EnemySpecialStats", out DataTableSheet specialSheet))
            {
                foreach (DataTableRow row in specialSheet.Rows)
                {
                    string ownerId = row.GetValue("OwnerId");
                    string id = ownerId + "/" + row.GetValue("DefinitionType") + "/" + row.GetValue("Parameter");

                    if (!TryGet(enemies, ownerId, "EnemySpecialStats", report, out EnemyConfig enemy))
                        continue;

                    object definition = FindEnemyDefinition(enemy, row.GetValue("DefinitionType"));

                    if (definition == null)
                    {
                        AddError(report, "EnemySpecialStats", id, "DefinitionType", "SO definition does not exist.");
                        continue;
                    }

                    Compare(row, report, "EnemySpecialStats", id, "OwnerType", "Enemy");
                    Compare(row, report, "EnemySpecialStats", id, "OwnerId", ownerId);
                    Compare(row, report, "EnemySpecialStats", id, "DefinitionType", definition.GetType().Name);
                    CompareParameter(row, report, "EnemySpecialStats", id, definition, enemyIds);
                }
            }
        }

        private static void CompareGameConfig(DataTableSet data, DataTableReport report, GameStartData startData)
        {
            if (data.TryGetSheet("GameConfig_Table.xlsx", "GameSettings", out DataTableSheet gameSheet))
            {
                foreach (DataTableRow row in gameSheet.Rows)
                {
                    string setting = row.GetValue("Setting");
                    object current = setting switch
                    {
                        "InitialTowerSlotNumber" => startData.Towers.InitialTowerSlotNumber,
                        "StartingTowerId" => startData.Towers.StartingTower == null
                            ? null
                            : Core9DataId.ToTowerId(startData.Towers.StartingTower.TowerType),
                        _ => null
                    };
                    Compare(row, report, "GameSettings", setting, "Value", current);
                }
            }

            if (data.TryGetSheet("GameConfig_Table.xlsx", "TowerCapacity", out DataTableSheet capacitySheet))
            {
                foreach (DataTableRow row in capacitySheet.Rows)
                {
                    int unlockWave = ParseInt(row.GetValue("UnlockWave"));
                    string id = unlockWave.ToString(CultureInfo.InvariantCulture);
                    Compare(row, report, "TowerCapacity", id, "UnlockWave", unlockWave);
                    Compare(row, report, "TowerCapacity", id, "MaxTowerCount", TowerCapacityPolicy.GetMaxTowerCount(unlockWave));
                }

                report.Issues.Add(new DataTableIssue(
                    DataTableIssueSeverity.Warning,
                    "TowerCapacity",
                    string.Empty,
                    string.Empty,
                    "Values are compared with TowerCapacityPolicy but are not yet importable because the rule is code-backed."));
            }

            if (data.TryGetSheet("GameConfig_Table.xlsx", "EconomySettings", out DataTableSheet economySheet))
            {
                foreach (DataTableRow row in economySheet.Rows)
                {
                    string setting = row.GetValue("Setting");
                    object current = setting switch
                    {
                        "ScorePerEnemy" => startData.Balance.Economy.ScorePerEnemy,
                        "BaseCoins" => startData.Balance.Economy.BaseCoins,
                        "CoinsPerWave" => startData.Balance.Economy.CoinsPerWave,
                        "CoinRewardStartWave" => startData.Balance.Economy.CoinRewardStartWave,
                        "EarlyExitCoinsPenaltyRate" => startData.Balance.Economy.EarlyExitCoinsPenaltyRate,
                        "RewardedAdCooldownSeconds" => startData.Balance.Economy.RewardedAdCooldownSeconds,
                        "SpawnIntervalMin" => startData.Balance.FlyingGems.SpawnIntervalMin,
                        "SpawnIntervalMax" => startData.Balance.FlyingGems.SpawnIntervalMax,
                        "MaxActiveGems" => startData.Balance.FlyingGems.MaxActiveGems,
                        "RewardMin" => startData.Balance.FlyingGems.RewardMin,
                        "RewardMax" => startData.Balance.FlyingGems.RewardMax,
                        _ => null
                    };

                    if (current != null)
                        Compare(row, report, "EconomySettings", setting, "Value", current);
                }
            }

            if (data.TryGetSheet("GameConfig_Table.xlsx", "PlayerExp", out DataTableSheet playerSheet))
            {
                int cumulative = 0;

                foreach (DataTableRow row in playerSheet.Rows)
                {
                    int level = ParseInt(row.GetValue("Level"));
                    int required = startData.Balance.PlayerLevels.GetRequiredExperience(level);
                    cumulative += required;
                    string id = level.ToString(CultureInfo.InvariantCulture);
                    Compare(row, report, "PlayerExp", id, "Level", level);
                    Compare(row, report, "PlayerExp", id, "RequiredExp", required);

                    string setting = row.GetValue("Setting");

                    if (setting == "FallbackInitialRequirement")
                        Compare(row, report, "PlayerExp", setting, "Value", GetField(startData.Balance.PlayerLevels, "_fallbackInitialRequirement"));
                    else if (setting == "RequirementIncreaseBeyondTable")
                        Compare(row, report, "PlayerExp", setting, "Value", GetField(startData.Balance.PlayerLevels, "_requirementIncreaseBeyondTable"));
                }
            }
        }

        private static void CompareGems(DataTableSet data, DataTableReport report, GameStartData startData)
        {
            if (!data.TryGetSheet("Gem_Table.xlsx", "GemSettings", out DataTableSheet sheet))
                return;

            FlyingGemSettings settings = startData.Balance.FlyingGems;

            foreach (DataTableRow row in sheet.Rows)
            {
                string setting = row.GetValue("Setting");
                PropertyInfo property = typeof(FlyingGemSettings).GetProperty(setting, BindingFlags.Instance | BindingFlags.Public);

                if (property == null)
                {
                    AddError(report, "GemSettings", setting, "Setting", "Unsupported Gem setting.");
                    continue;
                }

                Compare(row, report, "GemSettings", setting, "Value", property.GetValue(settings));
            }
        }

        private static void CompareRewards(
            DataTableSet data,
            DataTableReport report,
            GameStartData startData,
            IReadOnlyDictionary<string, CoreSlotPatternData> patterns,
            IReadOnlyDictionary<string, CoreSlotEffectDefinition> effects)
        {
            if (!startData.Rewards.TryValidate(out string catalogError))
                AddError(report, "RewardCatalog", string.Empty, "RewardId", catalogError);

            Dictionary<string, RewardData> rewards = startData.Rewards.Rewards
                .Where(reward => reward != null)
                .GroupBy(reward => reward.RewardId, StringComparer.Ordinal)
                .Where(group => !string.IsNullOrWhiteSpace(group.Key))
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

            if (data.TryGetSheet("Reward_Table.xlsx", "Reward", out DataTableSheet rewardSheet))
            {
                foreach (DataTableRow row in rewardSheet.Rows)
                {
                    string id = row.GetValue("RewardId");
                    string patternId = row.GetValue("PatternId");
                    string slotEffectId = row.GetValue("SlotEffectId");

                    if (!string.IsNullOrWhiteSpace(patternId) && !patterns.ContainsKey(patternId))
                        AddError(report, "Reward", id, "PatternId", $"Referenced PatternId does not exist: {patternId}");
                    if (!string.IsNullOrWhiteSpace(slotEffectId) && !effects.ContainsKey(slotEffectId))
                        AddError(report, "Reward", id, "SlotEffectId", $"Referenced SlotEffectId does not exist: {slotEffectId}");

                    if (!TryGet(rewards, id, "Reward", report, out RewardData reward))
                        continue;

                    RewardDefinition definition = reward.RewardDefinition;
                    Compare(row, report, "Reward", id, "RewardId", reward.RewardId);
                    Compare(row, report, "Reward", id, "RewardName", reward.RewardName);
                    Compare(row, report, "Reward", id, "Category", reward.Category);
                    Compare(row, report, "Reward", id, "Rarity", reward.Rarity);
                    Compare(row, report, "Reward", id, "SelectionWeight", reward.SelectionWeight);
                    Compare(row, report, "Reward", id, "EffectType", TypeName(definition));

                    switch (definition)
                    {
                        case GlobalStatRewardDefinition:
                            Compare(row, report, "Reward", id, "StatType", GetField(definition, "_statType"));
                            Compare(row, report, "Reward", id, "ModifierType", GetField(definition, "_modifierType"));
                            Compare(row, report, "Reward", id, "Value", GetField(definition, "_value"));
                            break;
                        case GoldRewardDefinition:
                            Compare(row, report, "Reward", id, "Value", GetField(definition, "_amount"));
                            break;
                        case NewTowerRewardDefinition:
                            TowerPartData towerPart = GetField(definition, "_towerPartData") as TowerPartData;
                            Compare(row, report, "Reward", id, "TargetId", towerPart == null
                                ? null
                                : Core9DataId.ToTowerId(towerPart.TowerType));
                            break;
                        case TowerTypeUpgradeRewardDefinition:
                            TowerTypeUpgradeData upgradeData = GetField(definition, "_upgradeData") as TowerTypeUpgradeData;
                            Compare(row, report, "Reward", id, "TargetId", upgradeData == null
                                ? null
                                : Core9DataId.ToTowerId(upgradeData.TowerType));
                            Compare(row, report, "Reward", id, "TargetLevel", GetField(definition, "_targetLevel"));
                            break;
                        case CoreSlotEnhancementRewardDefinition:
                            CoreSlotPatternData pattern = GetField(definition, "_pattern") as CoreSlotPatternData;
                            IList definitionEffects = GetField(definition, "_effects") as IList;
                            CoreSlotEffectDefinition effect = definitionEffects?.Count > 0
                                ? definitionEffects[0] as CoreSlotEffectDefinition
                                : null;
                            Compare(row, report, "Reward", id, "PatternId", pattern?.PatternId);
                            Compare(row, report, "Reward", id, "SlotEffectId", effect?.SlotEffectId);
                            break;
                    }
                }
            }

            if (data.TryGetSheet("Reward_Table.xlsx", "RewardSettings", out DataTableSheet settingsSheet))
            {
                RewardSelectionSettings settings = startData.Rewards.SelectionSettings;

                foreach (DataTableRow row in settingsSheet.Rows)
                {
                    string setting = row.GetValue("Setting");
                    object current = setting switch
                    {
                        "CardCount" => settings.CardCount,
                        "MinimumNewTowerCards" => settings.MinimumNewTowerCards,
                        "BronzeProbability" => settings.GetRarityProbability(RewardRarity.Bronze),
                        "SilverProbability" => settings.GetRarityProbability(RewardRarity.Silver),
                        "GoldProbability" => settings.GetRarityProbability(RewardRarity.Gold),
                        "PlatinumProbability" => settings.GetRarityProbability(RewardRarity.Platinum),
                        _ => null
                    };

                    if (current == null)
                        AddError(report, "RewardSettings", setting, "Setting", "Unsupported reward setting.");
                    else
                        Compare(row, report, "RewardSettings", setting, "Value", current);
                }
            }

            ValidateReferencedAssets(patterns, effects, report);
        }

        private static void CompareTowers(DataTableSet data, DataTableReport report, GameStartData startData)
        {
            Dictionary<string, TowerPartData> towers = startData.Towers.TowerParts
                .Where(tower => tower != null)
                .ToDictionary(tower => Core9DataId.ToTowerId(tower.TowerType), StringComparer.Ordinal);
            Dictionary<TowerType, TowerTypeUpgradeData> upgrades = startData.Towers.TowerTypeUpgrades
                .Where(upgrade => upgrade != null)
                .ToDictionary(upgrade => upgrade.TowerType);

            if (data.TryGetSheet("Tower_Table.xlsx", "Tower", out DataTableSheet towerSheet))
            {
                foreach (DataTableRow row in towerSheet.Rows)
                {
                    string id = row.GetValue("TowerId");

                    if (!TryGet(towers, id, "Tower", report, out TowerPartData tower))
                        continue;

                    Compare(row, report, "Tower", id, "TowerId", tower.TowerType);
                    Compare(row, report, "Tower", id, "TowerName", tower.TowerName);
                    Compare(row, report, "Tower", id, "MaxHp", tower.MaxHp);
                    Compare(row, report, "Tower", id, "AttackDamage", tower.AttackDamage);
                    Compare(row, report, "Tower", id, "AttackRange", tower.AttackRange);
                    Compare(row, report, "Tower", id, "AttackRate", tower.AttackRate);
                    Compare(row, report, "Tower", id, "CriticalChance", tower.CriticalChance);
                    Compare(row, report, "Tower", id, "CriticalDamageMultiplier", tower.CriticalDamageMultiplier);
                    Compare(row, report, "Tower", id, "CriticalChanceCap", tower.CriticalChanceCap);
                    Compare(row, report, "Tower", id, "MinimumAttackInterval", tower.MinimumAttackInterval);
                    Compare(row, report, "Tower", id, "MaxUpgradeLevel",
                        upgrades.TryGetValue(tower.TowerType, out TowerTypeUpgradeData upgrade) ? upgrade.MaxLevel : 0);
                    Compare(row, report, "Tower", id, "AttackType", TypeName(tower.AttackDefinition));
                    Compare(row, report, "Tower", id, "FireMode", TypeName(tower.FireModeDefinition));
                }
            }

            if (data.TryGetSheet("Tower_Table.xlsx", "TowerSpecialStats", out DataTableSheet specialSheet))
            {
                foreach (DataTableRow row in specialSheet.Rows)
                {
                    string ownerId = row.GetValue("OwnerId");
                    string id = ownerId + "/" + row.GetValue("DefinitionType") + "/" + row.GetValue("Parameter");

                    if (!TryGet(towers, ownerId, "TowerSpecialStats", report, out TowerPartData tower))
                        continue;

                    object definition = FindTowerDefinition(tower, row.GetValue("DefinitionType"));

                    if (definition == null)
                    {
                        AddError(report, "TowerSpecialStats", id, "DefinitionType", "SO definition does not exist.");
                        continue;
                    }

                    Compare(row, report, "TowerSpecialStats", id, "OwnerType", "Tower");
                    Compare(row, report, "TowerSpecialStats", id, "OwnerId", ownerId);
                    Compare(row, report, "TowerSpecialStats", id, "DefinitionType", definition.GetType().Name);
                    CompareParameter(row, report, "TowerSpecialStats", id, definition, null);
                }
            }

            CompareTowerTypeUpgrades(data, report, upgrades);
            CompareGoldUpgrades(data, report, startData.Towers.TowerGoldUpgrades, "TowerGoldUpgrade", "Tower");
            ComparePersistentUpgrades(data, report, startData.Towers.PersistentUpgrades);

            if (data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgradeSettings", out DataTableSheet settings))
            {
                foreach (DataTableRow row in settings.Rows)
                {
                    string setting = row.GetValue("Setting");
                    if (setting == nameof(PersistentUpgradeCatalog.CoreCostMultiplier))
                        Compare(row, report, "PersistentUpgradeSettings", setting, "Value", startData.Towers.PersistentUpgrades.CoreCostMultiplier);
                }
            }
        }

        private static void CompareTowerTypeUpgrades(
            DataTableSet data,
            DataTableReport report,
            IReadOnlyDictionary<TowerType, TowerTypeUpgradeData> upgrades)
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", "TowerTypeUpgrade", out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string towerId = row.GetValue("TowerId");
                int level = ParseInt(row.GetValue("Level"));
                string group = row.GetValue("EffectGroup");
                int effectIndex = ParseInt(row.GetValue("EffectIndex"));
                string id = towerId + "/" + level + "/" + group + "/" + effectIndex;

                if (!Core9DataId.TryParseTowerId(towerId, out TowerType towerType) ||
                    !upgrades.TryGetValue(towerType, out TowerTypeUpgradeData upgrade) ||
                    !upgrade.TryGetLevel(level, out TowerTypeUpgradeLevelData levelData))
                {
                    AddError(report, "TowerTypeUpgrade", id, "TowerId/Level", "SO upgrade level does not exist.");
                    continue;
                }

                object value = null;
                object statType = null;
                object modifierType = null;

                if (group == "StatUpgrades" && effectIndex >= 0 && effectIndex < levelData.StatUpgrades.Count)
                {
                    TowerStatUpgradeValue stat = levelData.StatUpgrades[effectIndex];
                    statType = stat.StatType;
                    modifierType = stat.ModifierType;
                    value = stat.Value;
                }
                else if (group == "UniqueUpgrades" && effectIndex >= 0 && effectIndex < levelData.UniqueUpgrades.Count)
                {
                    TowerUniqueUpgradeValue stat = levelData.UniqueUpgrades[effectIndex];
                    statType = stat.StatType;
                    modifierType = stat.ModifierType;
                    value = stat.Value;
                }
                else
                {
                    AddError(report, "TowerTypeUpgrade", id, "EffectIndex", "SO upgrade effect does not exist.");
                    continue;
                }

                Compare(row, report, "TowerTypeUpgrade", id, "TowerId", towerType);
                Compare(row, report, "TowerTypeUpgrade", id, "Level", level);
                Compare(row, report, "TowerTypeUpgrade", id, "EffectGroup", group);
                Compare(row, report, "TowerTypeUpgrade", id, "EffectIndex", effectIndex);
                Compare(row, report, "TowerTypeUpgrade", id, "StatType", statType);
                Compare(row, report, "TowerTypeUpgrade", id, "ModifierType", modifierType);
                Compare(row, report, "TowerTypeUpgrade", id, "Value", value);
            }
        }

        private static void CompareGoldUpgrades<T>(
            DataTableSet data,
            DataTableReport report,
            IReadOnlyList<T> source,
            string tableName,
            string scope) where T : UnityEngine.Object
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", tableName, out DataTableSheet sheet))
                return;

            Dictionary<string, T> upgrades = source.Where(item => item != null)
                .ToDictionary(item => Format(GetProperty(item, "UpgradeId")), StringComparer.Ordinal);

            foreach (DataTableRow row in sheet.Rows)
            {
                string id = row.GetValue("UpgradeId");

                if (!TryGet(upgrades, id, tableName, report, out T upgrade))
                    continue;

                Compare(row, report, tableName, id, "Scope", scope);
                Compare(row, report, tableName, id, "UpgradeId", GetProperty(upgrade, "UpgradeId"));
                Compare(row, report, tableName, id, "StatType", GetProperty(upgrade, "StatType"));
                Compare(row, report, tableName, id, "IncreasePerLevel", GetProperty(upgrade, "FlatIncreasePerLevel"));
                Compare(row, report, tableName, id, "BaseCost", GetProperty(upgrade, "BaseCost"));
                Compare(row, report, tableName, id, "CostGrowth", GetProperty(upgrade, "CostGrowth"));
                Compare(row, report, tableName, id, "CostGrowthValue", GetProperty(upgrade, "CostGrowthValue"));
                Compare(row, report, tableName, id, "HasMaxLevel", GetProperty(upgrade, "HasMaxLevel"));
                Compare(row, report, tableName, id, "MaxLevel", GetProperty(upgrade, "MaxLevel"));
            }
        }

        private static void ComparePersistentUpgrades(
            DataTableSet data,
            DataTableReport report,
            PersistentUpgradeCatalog catalog)
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgrade", out DataTableSheet sheet))
                return;

            Dictionary<string, PersistentUpgradeDefinition> definitions = catalog.Definitions
                .Where(definition => definition != null)
                .ToDictionary(definition => definition.StatType.ToString(), StringComparer.Ordinal);

            foreach (DataTableRow row in sheet.Rows)
            {
                string id = row.GetValue("StatType");

                if (!TryGet(definitions, id, "PersistentUpgrade", report, out PersistentUpgradeDefinition definition))
                    continue;

                Compare(row, report, "PersistentUpgrade", id, "StatType", definition.StatType);
                Compare(row, report, "PersistentUpgrade", id, "FlatPerLevel", GetField(definition, "_flatAmountPerLevel"));
                Compare(row, report, "PersistentUpgrade", id, "RatePerLevel", GetField(definition, "_rateAmountPerLevel"));
                Compare(row, report, "PersistentUpgrade", id, "FlatBaseCost", GetField(definition, "_flatBaseCost"));
                Compare(row, report, "PersistentUpgrade", id, "FlatCostPerLevel", GetField(definition, "_flatCostPerLevel"));
                Compare(row, report, "PersistentUpgrade", id, "RateBaseCost", GetField(definition, "_rateBaseCost"));
                Compare(row, report, "PersistentUpgrade", id, "RateCostPerLevel", GetField(definition, "_rateCostPerLevel"));
                Compare(row, report, "PersistentUpgrade", id, "RateUnlockFlatLevel", definition.RateUnlockFlatLevel);
                Compare(row, report, "PersistentUpgrade", id, "FlatMaxLevel", definition.FlatMaxLevel);
                Compare(row, report, "PersistentUpgrade", id, "FlatPrerequisite", definition.FlatPrerequisite);
                Compare(row, report, "PersistentUpgrade", id, "FlatPrerequisiteLevel", definition.FlatPrerequisiteLevel);
            }
        }

        private static void CompareWaves(DataTableSet data, DataTableReport report, GameStartData startData)
        {
            WaveGenerationSettings settings = startData.Balance.WaveGeneration;
            Dictionary<EnemyConfig, string> enemyIds = startData.Enemies.Entries
                .Where(entry => entry != null && entry.Config != null)
                .ToDictionary(entry => entry.Config, entry => entry.Id);

            if (data.TryGetSheet("Wave_Table.xlsx", "WaveEnemies", out DataTableSheet enemySheet))
            {
                foreach (DataTableRow row in enemySheet.Rows)
                {
                    string id = row.GetValue("EnemyId");
                    WaveEnemyPhaseDefinition phase = settings.EnemyPhases.FirstOrDefault(value =>
                        value != null && enemyIds.TryGetValue(value.EnemyConfig, out string enemyId) && enemyId == id);

                    if (phase == null)
                    {
                        AddError(report, "WaveEnemies", id, "EnemyId", "SO wave enemy phase does not exist.");
                        continue;
                    }

                    Compare(row, report, "WaveEnemies", id, "EnemyId", id);
                    Compare(row, report, "WaveEnemies", id, "EnemyType", phase.EnemyType);
                    Compare(row, report, "WaveEnemies", id, "FirstWave", phase.FirstWave);
                    Compare(row, report, "WaveEnemies", id, "FirstWaveMinimumCount", GetField(phase, "_firstWaveMinimumCount"));
                    Compare(row, report, "WaveEnemies", id, "MaximumCount", phase.MaximumCount);
                }
            }

            if (data.TryGetSheet("Wave_Table.xlsx", "WaveRules", out DataTableSheet ruleSheet))
            {
                foreach (DataTableRow row in ruleSheet.Rows)
                {
                    string enemyId = row.GetValue("EnemyId");
                    string ruleType = row.GetValue("RuleType");
                    int ruleIndex = ParseInt(row.GetValue("RuleIndex"));
                    string id = enemyId + "/" + ruleType + "/" + ruleIndex;
                    WaveEnemyPhaseDefinition phase = settings.EnemyPhases.FirstOrDefault(value =>
                        value != null && enemyIds.TryGetValue(value.EnemyConfig, out string currentId) && currentId == enemyId);
                    IList rules = phase == null ? null : GetField(phase,
                        ruleType == "ExcludedWaveRanges" ? "_excludedWaveRanges" : "_minimumCountRules") as IList;

                    if (rules == null || ruleIndex < 0 || ruleIndex >= rules.Count)
                    {
                        AddError(report, "WaveRules", id, "RuleIndex", "SO wave rule does not exist.");
                        continue;
                    }

                    object rule = rules[ruleIndex];
                    Compare(row, report, "WaveRules", id, "EnemyId", enemyId);
                    Compare(row, report, "WaveRules", id, "RuleType", ruleType);
                    Compare(row, report, "WaveRules", id, "RuleIndex", ruleIndex);
                    Compare(row, report, "WaveRules", id, "FirstWave", GetProperty(rule, "FirstWave"));
                    Compare(row, report, "WaveRules", id, "LastWave", GetField(rule, "_lastWave"));

                    if (ruleType == "MinimumCountRules")
                        Compare(row, report, "WaveRules", id, "MinimumCount", GetProperty(rule, "MinimumCount"));
                }
            }

            if (data.TryGetSheet("Wave_Table.xlsx", "WavePatterns", out DataTableSheet patternSheet))
            {
                foreach (DataTableRow row in patternSheet.Rows)
                {
                    string id = row.GetValue("PatternType");
                    WavePatternDefinition pattern = settings.Patterns.FirstOrDefault(value =>
                        value != null && value.PatternType.ToString() == id);

                    if (pattern == null)
                    {
                        AddError(report, "WavePatterns", id, "PatternType", "SO wave pattern does not exist.");
                        continue;
                    }

                    Compare(row, report, "WavePatterns", id, "PatternType", pattern.PatternType);
                    Compare(row, report, "WavePatterns", id, "SelectionWeight", pattern.SelectionWeight);
                    Compare(row, report, "WavePatterns", id, "RequiresEnemy", pattern.RequiresEnemy);
                    Compare(row, report, "WavePatterns", id, "RequiredEnemyType",
                        pattern.RequiresEnemy ? pattern.RequiredEnemyType.ToString() : string.Empty);
                    Compare(row, report, "WavePatterns", id, "NormalWeight", pattern.GetWeight(WaveEnemyType.Normal));
                    Compare(row, report, "WavePatterns", id, "RangedWeight", pattern.GetWeight(WaveEnemyType.Ranged));
                    Compare(row, report, "WavePatterns", id, "TankWeight", pattern.GetWeight(WaveEnemyType.Tank));
                    Compare(row, report, "WavePatterns", id, "SplitWeight", pattern.GetWeight(WaveEnemyType.Split));
                    Compare(row, report, "WavePatterns", id, "HealerWeight", pattern.GetWeight(WaveEnemyType.Healer));
                }
            }

            CompareWaveSettings(data, report, settings);
        }

        private static void CompareWaveSettings(
            DataTableSet data,
            DataTableReport report,
            WaveGenerationSettings settings)
        {
            if (!data.TryGetSheet("Wave_Table.xlsx", "WaveSettings", out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string setting = row.GetValue("Setting");
                object current = setting switch
                {
                    "Wave1" => settings.Difficulty.InitialEnemyCounts[0],
                    "Wave2" => settings.Difficulty.InitialEnemyCounts[1],
                    "Wave3" => settings.Difficulty.InitialEnemyCounts[2],
                    "Wave4" => settings.Difficulty.InitialEnemyCounts[3],
                    "Wave5" => settings.Difficulty.InitialEnemyCounts[4],
                    "WavesPerGrowthSegment" => settings.Difficulty.WavesPerGrowthSegment,
                    "EnemyIncreasePerSegment" => settings.Difficulty.EnemyIncreasePerSegment,
                    "GrowthCurveExponent" => settings.Difficulty.GrowthCurveExponent,
                    "HpMultiplierPerWave" => settings.Difficulty.HpMultiplierPerWave,
                    "WavesPerDamageIncrease" => settings.Difficulty.WavesPerDamageIncrease,
                    "DamageMultiplierPerStep" => settings.Difficulty.DamageMultiplierPerStep,
                    "ReferenceEnemyCount" => settings.SpawnSchedule.ReferenceEnemyCount,
                    "ReferenceSpawnDuration" => settings.SpawnSchedule.ReferenceSpawnDuration,
                    "Wave1SpawnIntervalOverride" => settings.SpawnSchedule.Wave1SpawnIntervalOverride,
                    "SpawnIntervalMultiplierPerWave" => settings.SpawnSchedule.SpawnIntervalMultiplierPerWave,
                    "MinimumSpawnInterval" => settings.SpawnSchedule.MinimumSpawnInterval,
                    "MaximumConsecutiveSameType" => settings.SpawnSchedule.MaximumConsecutiveSameType,
                    "UseFixedRandomSeed" => settings.UseFixedRandomSeed,
                    "RandomSeed" => settings.RandomSeed,
                    "FirstCheckpoint" => settings.Checkpoints.FirstCheckpoint,
                    "CheckpointInterval" => settings.Checkpoints.Interval,
                    "CheckpointRequiredLead" => settings.Checkpoints.RequiredLead,
                    "CheckpointAdditionalCpRate" => settings.Checkpoints.AdditionalCpRate,
                    _ => null
                };

                if (current == null)
                    AddError(report, "WaveSettings", setting, "Setting", "Unsupported wave setting.");
                else
                    Compare(
                        row,
                        report,
                        "WaveSettings",
                        setting,
                        "Value",
                        current,
                        setting == "Wave1SpawnIntervalOverride" ? "0" : null);
            }
        }

        private static void CompareParameter(
            DataTableRow row,
            DataTableReport report,
            string table,
            string id,
            object definition,
            IReadOnlyDictionary<EnemyConfig, string> enemyIds)
        {
            string parameter = row.GetValue("Parameter");
            string fieldName = "_" + char.ToLowerInvariant(parameter[0]) + parameter.Substring(1);
            object current = parameter == "ChildEnemyId" && definition is SplitOnDeathDefinition split
                ? split.ChildConfig
                : GetField(definition, fieldName);

            if (parameter == "ChildEnemyId" && current is EnemyConfig child &&
                enemyIds != null && enemyIds.TryGetValue(child, out string childId))
            {
                current = childId;
            }

            Compare(row, report, table, id, "Parameter", parameter);
            Compare(row, report, table, id, "Value", current);
        }

        private static object FindEnemyDefinition(EnemyConfig enemy, string typeName)
        {
            if (typeName == nameof(EnemyConfig))
                return enemy;

            object[] definitions =
            {
                enemy.MovementDefinition,
                enemy.AttackDefinition,
                enemy.AbilityDefinition,
                enemy.DeathBehaviorDefinition
            };
            return definitions.FirstOrDefault(value => value != null && value.GetType().Name == typeName);
        }

        private static object FindTowerDefinition(TowerPartData tower, string typeName)
        {
            if (tower.AttackDefinition != null && tower.AttackDefinition.GetType().Name == typeName)
                return tower.AttackDefinition;
            if (tower.FireModeDefinition != null && tower.FireModeDefinition.GetType().Name == typeName)
                return tower.FireModeDefinition;
            return null;
        }

        private static Dictionary<string, T> LoadById<T>(
            string folder,
            Func<T, string> idSelector,
            string idName,
            DataTableReport report) where T : UnityEngine.Object
        {
            var result = new Dictionary<string, T>(StringComparer.Ordinal);

            foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { folder }))
            {
                T asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));

                if (asset == null)
                    continue;

                string id = idSelector(asset);

                if (string.IsNullOrWhiteSpace(id))
                {
                    AddError(report, typeof(T).Name, asset.name, idName, "Serialized ID is missing.");
                    continue;
                }

                if (!result.TryAdd(id, asset))
                    AddError(report, typeof(T).Name, id, idName, "Serialized ID is duplicated.");
            }

            return result;
        }

        private static void ValidateReferencedAssets(
            IReadOnlyDictionary<string, CoreSlotPatternData> patterns,
            IReadOnlyDictionary<string, CoreSlotEffectDefinition> effects,
            DataTableReport report)
        {
            foreach (CoreSlotPatternData pattern in patterns.Values)
            {
                if (pattern.Cells == null || pattern.Cells.Count == 0)
                    AddError(report, "CoreSlotPattern", pattern.PatternId, "Cells", "Unity-only pattern geometry is empty.");
            }

            foreach (CoreSlotEffectDefinition effect in effects.Values)
            {
                if (string.IsNullOrWhiteSpace(Format(GetField(effect, "_effectId"))))
                    AddError(report, "CoreSlotEffect", effect.SlotEffectId, "EffectId", "Stacking EffectId is missing.");
            }
        }

        private static void AddUnityOnlyFieldWarnings(DataTableReport report)
        {
            report.Issues.Add(new DataTableIssue(DataTableIssueSeverity.Warning, "UnityOnly", "Tower/Enemy", "Sprite/visual references",
                "Excel does not manage sprites, projectile visuals, healing visuals, or other Unity object references. Preview preserves them."));
            report.Issues.Add(new DataTableIssue(DataTableIssueSeverity.Warning, "UnityOnly", "Reward", "Description/Icon",
                "Excel does not manage reward descriptions or icons. Preview preserves them."));
            report.Issues.Add(new DataTableIssue(DataTableIssueSeverity.Warning, "UnityOnly", "CoreSlotPattern", "Cells",
                "Excel references PatternId but does not manage pattern cell geometry."));
            report.Issues.Add(new DataTableIssue(DataTableIssueSeverity.Warning, "UnityOnly", "CoreSlotEffect", "Color/VisualPriority",
                "Excel does not manage slot colors or visual priority."));
        }

        private static void Compare(
            DataTableRow row,
            DataTableReport report,
            string table,
            string id,
            string property,
            object current,
            string blankExcelValue = null)
        {
            DataTableCell cell = row.GetCell(property);

            if (cell == null)
                return;

            string currentValue = Format(current);
            string excelValue = cell.IsBlank && blankExcelValue != null
                ? blankExcelValue
                : cell.RawValue ?? string.Empty;
            bool changed = !ValuesEqual(currentValue, excelValue);
            report.Entries.Add(new DataTableDiffEntry(table, id, property, currentValue, excelValue, changed));
        }

        internal static bool ValuesEqual(string current, string excel)
        {
            current ??= string.Empty;
            excel ??= string.Empty;

            if (bool.TryParse(current, out bool currentBool) && bool.TryParse(excel, out bool excelBool))
                return currentBool == excelBool;

            if (double.TryParse(current, NumberStyles.Float, CultureInfo.InvariantCulture, out double currentNumber) &&
                double.TryParse(excel, NumberStyles.Float, CultureInfo.InvariantCulture, out double excelNumber))
            {
                return Math.Abs(currentNumber - excelNumber) <= 0.000001d;
            }

            return string.Equals(current, excel, StringComparison.Ordinal);
        }

        internal static string Format(object value)
        {
            if (value == null)
                return string.Empty;

            return value switch
            {
                bool boolean => boolean ? bool.TrueString : bool.FalseString,
                float single => single.ToString("R", CultureInfo.InvariantCulture),
                double number => number.ToString("R", CultureInfo.InvariantCulture),
                decimal decimalValue => decimalValue.ToString(CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };
        }

        private static string TypeName(object value) => value?.GetType().Name ?? string.Empty;

        private static object GetField(object target, string fieldName)
        {
            if (target == null)
                return null;

            Type type = target.GetType();

            while (type != null)
            {
                FieldInfo field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                if (field != null)
                    return field.GetValue(target);

                type = type.BaseType;
            }

            return null;
        }

        private static object GetProperty(object target, string propertyName)
        {
            if (target == null)
                return null;

            return target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?.GetValue(target);
        }

        private static int ParseInt(string value) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

        private static bool TryGet<T>(
            IReadOnlyDictionary<string, T> values,
            string id,
            string table,
            DataTableReport report,
            out T value)
        {
            if (values.TryGetValue(id, out value))
                return true;

            AddError(report, table, id, string.Empty, "Excel row has no matching Unity SO.");
            return false;
        }

        private static void AddError(
            DataTableReport report,
            string table,
            string id,
            string property,
            string message) =>
            report.Issues.Add(new DataTableIssue(DataTableIssueSeverity.Error, table, id, property, message));
    }
}
