using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Core9.DataTables.Editor
{
    public static class Core9DataTableValidator
    {
        private static readonly HashSet<string> SupportedTypes = new(StringComparer.Ordinal)
        {
            nameof(ChaseMovementDefinition),
            nameof(StopAtRangeMovementDefinition),
            nameof(HealerMovementDefinition),
            nameof(MeleeAttackDefinition),
            nameof(RangedAttackDefinition),
            nameof(HealerAbilityDefinition),
            nameof(SplitOnDeathDefinition),
            nameof(SingleProjectileAttackDefinition),
            nameof(BombMissileAttackDefinition),
            nameof(LaserAttackDefinition),
            nameof(AreaAttackDefinition),
            nameof(SingleFireModeDefinition),
            nameof(BurstFireModeDefinition),
            nameof(GlobalStatRewardDefinition),
            nameof(GoldRewardDefinition),
            nameof(NewTowerRewardDefinition),
            nameof(TowerTypeUpgradeRewardDefinition),
            nameof(CoreSlotEnhancementRewardDefinition),
            nameof(EnemyConfig)
        };

        public static List<DataTableIssue> Validate(DataTableSet data)
        {
            var issues = new List<DataTableIssue>();
            ValidateSchemas(data, issues);

            if (issues.Any(issue => issue.Severity == DataTableIssueSeverity.Error))
                return issues;

            ValidateReferences(data, issues);
            ValidateSupportedTypes(data, issues);
            ValidateValues(data, issues);
            ValidateTowerValues(data, issues);
            ValidateApplyDomainValues(data, issues);
            return issues;
        }

        private static void ValidateSchemas(DataTableSet data, List<DataTableIssue> issues)
        {
            foreach (string fileName in Core9DataTableSchema.RequiredWorkbookNames)
            {
                if (!data.TryGetWorkbook(fileName, out _))
                    AddError(issues, fileName, string.Empty, string.Empty, "Required workbook is missing.");
            }

            foreach (DataTableSchema schema in Core9DataTableSchema.Tables)
            {
                if (!data.TryGetWorkbook(schema.FileName, out DataTableWorkbook workbook))
                    continue;
                if (!workbook.TryGetSheet(schema.SheetName, out DataTableSheet sheet))
                {
                    AddError(issues, schema.QualifiedName, string.Empty, string.Empty, "Required sheet is missing.");
                    continue;
                }

                var headers = new HashSet<string>(sheet.Headers, StringComparer.Ordinal);

                foreach (DataTableColumnSchema column in schema.Columns)
                {
                    if (!headers.Contains(column.Name))
                        AddError(issues, schema.QualifiedName, string.Empty, column.Name, "Required column is missing.");
                }

                var keys = new HashSet<string>(StringComparer.Ordinal);

                foreach (DataTableRow row in sheet.Rows)
                {
                    string dataId = BuildKey(row, schema.KeyColumns);

                    foreach (DataTableColumnSchema column in schema.Columns)
                    {
                        DataTableCell cell = row.GetCell(column.Name);

                        if (cell == null)
                            continue;

                        if (column.Formula)
                        {
                            if (!cell.IsFormula)
                                AddError(issues, schema.QualifiedName, dataId, column.Name, "Expected a formula cell.");
                            continue;
                        }

                        if (cell.IsFormula)
                        {
                            AddError(issues, schema.QualifiedName, dataId, column.Name, "Input column must not contain a formula.");
                            continue;
                        }

                        if (cell.IsBlank)
                        {
                            if (!column.AllowBlank)
                                AddError(issues, schema.QualifiedName, dataId, column.Name, "Required value is blank.");
                            continue;
                        }

                        if (!IsValidType(cell.RawValue, column.ValueType))
                        {
                            AddError(
                                issues,
                                schema.QualifiedName,
                                dataId,
                                column.Name,
                                $"Value '{cell.RawValue}' is not a valid {column.ValueType}.");
                        }
                    }

                    if (schema.KeyColumns.Any(column => string.IsNullOrWhiteSpace(row.GetValue(column))))
                    {
                        AddError(issues, schema.QualifiedName, dataId, string.Join("+", schema.KeyColumns), "Data ID is incomplete.");
                    }
                    else if (!keys.Add(dataId))
                    {
                        AddError(issues, schema.QualifiedName, dataId, string.Join("+", schema.KeyColumns), "Duplicate data ID.");
                    }
                }
            }
        }

        private static void ValidateReferences(DataTableSet data, List<DataTableIssue> issues)
        {
            HashSet<string> enemyIds = Values(data, "Enemy_Table.xlsx", "Enemy", "EnemyId");
            HashSet<string> towerIds = Values(data, "Tower_Table.xlsx", "Tower", "TowerId");
            HashSet<string> patternIds = Values(data, "Reward_Table.xlsx", "Reward", "PatternId", true);
            HashSet<string> slotEffectIds = Values(data, "Core_Table.xlsx", "CoreSlotEffect", "SlotEffectId");

            CheckReferences(data, issues, "Enemy_Table.xlsx", "EnemySpecialStats", "OwnerId", enemyIds);
            CheckReferences(data, issues, "Tower_Table.xlsx", "TowerSpecialStats", "OwnerId", towerIds);
            CheckReferences(data, issues, "Tower_Table.xlsx", "TowerTypeUpgrade", "TowerId", towerIds);
            CheckReferences(data, issues, "Wave_Table.xlsx", "WaveEnemies", "EnemyId", enemyIds);
            CheckReferences(data, issues, "Wave_Table.xlsx", "WaveRules", "EnemyId", enemyIds);

            if (data.TryGetSheet("GameConfig_Table.xlsx", "GameSettings", out DataTableSheet gameSettings))
            {
                DataTableRow startingTower = gameSettings.Rows.FirstOrDefault(
                    row => row.GetValue("Setting") == "StartingTowerId");

                if (startingTower != null && !towerIds.Contains(startingTower.GetValue("Value")))
                {
                    AddError(issues, "GameSettings", "StartingTowerId", "Value", "Starting tower does not exist.");
                }
            }

            if (data.TryGetSheet("Reward_Table.xlsx", "Reward", out DataTableSheet rewards))
            {
                foreach (DataTableRow row in rewards.Rows)
                {
                    string rewardId = row.GetValue("RewardId");
                    CheckOptionalReference(issues, "Reward", rewardId, "TargetId", row.GetValue("TargetId"), towerIds);
                    CheckOptionalReference(issues, "Reward", rewardId, "PatternId", row.GetValue("PatternId"), patternIds);
                    CheckOptionalReference(issues, "Reward", rewardId, "SlotEffectId", row.GetValue("SlotEffectId"), slotEffectIds);
                }
            }

            if (data.TryGetSheet("Enemy_Table.xlsx", "EnemySpecialStats", out DataTableSheet enemyStats))
            {
                foreach (DataTableRow row in enemyStats.Rows.Where(row => row.GetValue("Parameter") == "ChildEnemyId"))
                    CheckOptionalReference(issues, "EnemySpecialStats", BuildKey(row, new[] { "OwnerId", "DefinitionType", "Parameter" }),
                        "Value", row.GetValue("Value"), enemyIds);
            }
        }

        private static void ValidateSupportedTypes(DataTableSet data, List<DataTableIssue> issues)
        {
            CheckSupportedColumn(data, issues, "Enemy_Table.xlsx", "Enemy", "MovementType");
            CheckSupportedColumn(data, issues, "Enemy_Table.xlsx", "Enemy", "AttackType", true);
            CheckSupportedColumn(data, issues, "Enemy_Table.xlsx", "Enemy", "AbilityType", true);
            CheckSupportedColumn(data, issues, "Enemy_Table.xlsx", "Enemy", "DeathType", true);
            CheckSupportedColumn(data, issues, "Enemy_Table.xlsx", "EnemySpecialStats", "DefinitionType");
            CheckSupportedColumn(data, issues, "Tower_Table.xlsx", "Tower", "AttackType");
            CheckSupportedColumn(data, issues, "Tower_Table.xlsx", "Tower", "FireMode");
            CheckSupportedColumn(data, issues, "Tower_Table.xlsx", "TowerSpecialStats", "DefinitionType");
            CheckSupportedColumn(data, issues, "Reward_Table.xlsx", "Reward", "EffectType");
        }

        private static void ValidateValues(DataTableSet data, List<DataTableIssue> issues)
        {
            foreach (var rule in NonNegativeRules())
            {
                if (!data.TryGetSheet(rule.file, rule.sheet, out DataTableSheet table))
                    continue;

                foreach (DataTableRow row in table.Rows)
                {
                    string raw = row.GetValue(rule.column);

                    if (string.IsNullOrWhiteSpace(raw) ||
                        !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                        continue;

                    if (value < 0d || (rule.strictlyPositive && value <= 0d))
                    {
                        AddError(issues, rule.sheet, GetBestId(row), rule.column,
                            rule.strictlyPositive ? "Value must be greater than zero." : "Value must not be negative.");
                    }
                }
            }

            if (data.TryGetSheet("Reward_Table.xlsx", "RewardSettings", out DataTableSheet rewardSettings))
            {
                double probabilityTotal = rewardSettings.Rows
                    .Where(row => row.GetValue("Setting").EndsWith("Probability", StringComparison.Ordinal))
                    .Sum(row => ParseNumber(row.GetValue("Value")));

                if (Math.Abs(probabilityTotal - 100d) > 0.01d)
                    AddError(issues, "RewardSettings", "RewardSelection", "Probability", "Rarity probabilities must add up to 100%.");
            }

            if (data.TryGetSheet("GameConfig_Table.xlsx", "EconomySettings", out DataTableSheet economy))
            {
                foreach (DataTableRow row in economy.Rows.Where(row =>
                             row.GetValue("Setting") is "EnemyGoldGrowthRate" or "EnemyGoldGrowthStartWave"))
                {
                    if (string.IsNullOrWhiteSpace(row.GetValue("Value")))
                    {
                        issues.Add(new DataTableIssue(
                            DataTableIssueSeverity.Warning,
                            "EconomySettings",
                            row.GetValue("Setting"),
                            "Value",
                            "Value is intentionally undecided and has no runtime mapping."));
                    }
                }
            }
        }

        private static IEnumerable<(string file, string sheet, string column, bool strictlyPositive)> NonNegativeRules()
        {
            yield return ("Core_Table.xlsx", "CoreGoldUpgrade", "IncreasePerLevel", true);
            yield return ("Core_Table.xlsx", "CoreGoldUpgrade", "BaseCost", true);
            yield return ("Core_Table.xlsx", "CoreSlotEffect", "MaxStackCount", true);
            yield return ("Enemy_Table.xlsx", "Enemy", "MaxHp", true);
            yield return ("Enemy_Table.xlsx", "Enemy", "MoveSpeed", false);
            yield return ("Enemy_Table.xlsx", "Enemy", "GoldReward", false);
            yield return ("Enemy_Table.xlsx", "Enemy", "ExperienceReward", false);
            yield return ("Reward_Table.xlsx", "Reward", "SelectionWeight", false);
            yield return ("Tower_Table.xlsx", "Tower", "MaxHp", true);
            yield return ("Tower_Table.xlsx", "Tower", "AttackDamage", false);
            yield return ("Tower_Table.xlsx", "Tower", "AttackRange", false);
            yield return ("Tower_Table.xlsx", "Tower", "AttackRate", false);
            yield return ("Wave_Table.xlsx", "WaveEnemies", "FirstWave", true);
            yield return ("Wave_Table.xlsx", "WaveEnemies", "MaximumCount", false);
            yield return ("GameConfig_Table.xlsx", "TowerCapacity", "UnlockWave", true);
            yield return ("GameConfig_Table.xlsx", "TowerCapacity", "MaxTowerCount", true);
            yield return ("GameConfig_Table.xlsx", "PlayerExp", "RequiredExp", true);
        }

        private static void ValidateTowerValues(DataTableSet data, List<DataTableIssue> issues)
        {
            ValidateRange(data, issues, "Tower", "CriticalChance", 0d, 1d);
            ValidateRange(data, issues, "Tower", "CriticalDamageMultiplier", 1d, TowerStats.CriticalDamageMultiplierCap);
            ValidateRange(data, issues, "Tower", "CriticalChanceCap", 0d, 1d);
            ValidateRange(data, issues, "Tower", "MinimumAttackInterval", double.Epsilon, double.MaxValue);
            ValidateRange(data, issues, "Tower", "MaxUpgradeLevel", 1d, int.MaxValue);
            ValidateRange(data, issues, "TowerTypeUpgrade", "Value", double.Epsilon, double.MaxValue);
            ValidateRange(data, issues, "TowerGoldUpgrade", "IncreasePerLevel", double.Epsilon, double.MaxValue);
            ValidateRange(data, issues, "TowerGoldUpgrade", "BaseCost", 1d, int.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "FlatPerLevel", 0d, double.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "RatePerLevel", 0d, double.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "FlatBaseCost", 0d, int.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "FlatCostPerLevel", 0d, int.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "RateBaseCost", 0d, int.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "RateCostPerLevel", 0d, int.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "RateUnlockFlatLevel", 0d, int.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "FlatMaxLevel", 0d, int.MaxValue);
            ValidateRange(data, issues, "PersistentUpgrade", "FlatPrerequisiteLevel", 0d, int.MaxValue);
            ValidatePersistentUpgradeRules(data, issues);
            ValidateRange(data, issues, "PersistentUpgradeSettings", "Value", 1d, int.MaxValue);
            RequireValues(data, issues, "Tower_Table.xlsx", "PersistentUpgradeSettings", "Setting",
                nameof(PersistentUpgradeCatalog.CoreCostMultiplier));

            if (data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgradeSettings", out DataTableSheet upgradeSettings))
            {
                foreach (DataTableRow row in upgradeSettings.Rows)
                {
                    string setting = row.GetValue("Setting");
                    if (setting != nameof(PersistentUpgradeCatalog.CoreCostMultiplier))
                        AddError(issues, "PersistentUpgradeSettings", setting, "Setting", "Unknown persistent upgrade setting.");
                }
            }

            if (data.TryGetSheet("Tower_Table.xlsx", "TowerGoldUpgrade", out DataTableSheet goldSheet))
            {
                foreach (DataTableRow row in goldSheet.Rows)
                {
                    if (!double.TryParse(row.GetValue("CostGrowthValue"), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out double growth))
                    {
                        continue;
                    }

                    string growthType = row.GetValue("CostGrowth");
                    bool valid = growthType == nameof(CoreGoldUpgradeCostGrowth.Linear)
                        ? growth >= 0d
                        : growth >= 1d;

                    if (!valid)
                        AddError(issues, "TowerGoldUpgrade", GetBestId(row), "CostGrowthValue",
                            "Cost growth value is invalid for the selected growth type.");

                    if (bool.TryParse(row.GetValue("HasMaxLevel"), out bool hasMaxLevel) && hasMaxLevel &&
                        int.TryParse(row.GetValue("MaxLevel"), NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out int maxLevel) && maxLevel <= 0)
                    {
                        AddError(issues, "TowerGoldUpgrade", GetBestId(row), "MaxLevel",
                            "MaxLevel must be positive when HasMaxLevel is true.");
                    }
                }
            }

            if (data.TryGetSheet("Tower_Table.xlsx", "TowerSpecialStats", out DataTableSheet specialSheet))
            {
                foreach (DataTableRow row in specialSheet.Rows)
                {
                    string parameter = row.GetValue("Parameter");
                    bool strictlyPositive = parameter is "StraightProjectileLifetime" or "ProjectileLifetime" or
                        "DamageInterval" or "ShotCount";

                    if (!double.TryParse(row.GetValue("Value"), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out double value) ||
                        double.IsNaN(value) || double.IsInfinity(value))
                    {
                        continue;
                    }

                    if (value < 0d || strictlyPositive && value <= 0d)
                    {
                        AddError(issues, "TowerSpecialStats", GetBestId(row), "Value",
                            strictlyPositive ? "Value must be greater than zero." : "Value must not be negative.");
                    }
                }
            }
        }

        private static void ValidatePersistentUpgradeRules(DataTableSet data, List<DataTableIssue> issues)
        {
            const string table = "PersistentUpgrade";
            if (!data.TryGetSheet("Tower_Table.xlsx", table, out DataTableSheet sheet))
                return;

            string[] rateColumns = { "RatePerLevel", "RateBaseCost", "RateCostPerLevel", "RateUnlockFlatLevel" };
            foreach (DataTableRow row in sheet.Rows)
            {
                string stat = row.GetValue("StatType");
                string prerequisite = row.GetValue("FlatPrerequisite");
                bool noPrerequisite = prerequisite == nameof(PermanentUpgradePrerequisite.None);
                if (!noPrerequisite && prerequisite != nameof(PermanentUpgradePrerequisite.BaseStats) &&
                    prerequisite != nameof(PermanentUpgradePrerequisite.CriticalChance))
                {
                    AddError(issues, table, stat, "FlatPrerequisite", "Unknown Flat prerequisite.");
                }

                if (int.TryParse(row.GetValue("FlatPrerequisiteLevel"), out int level) && (level == 0) != noPrerequisite)
                {
                    AddError(issues, table, stat, "FlatPrerequisiteLevel",
                        "Use zero with None and a positive level with a prerequisite.");
                }

                if (stat is nameof(TowerStatType.CriticalChance) or nameof(TowerStatType.CriticalDamage))
                {
                    foreach (string column in rateColumns)
                        ValidateCellRange(row, issues, table, column, 0d, 0d);
                }
                else
                {
                    ValidateCellRange(row, issues, table, "RateUnlockFlatLevel", 1d, int.MaxValue);
                }
            }
        }

        private static void ValidateApplyDomainValues(DataTableSet data, List<DataTableIssue> issues)
        {
            ValidateRequiredSettingRows(data, issues);
            ValidateRangeInSheet(data, issues, "Enemy_Table.xlsx", "Enemy", "AttackDamage", 0d, double.MaxValue);
            ValidateRangeInSheet(data, issues, "Enemy_Table.xlsx", "Enemy", "AttackRange", 0d, double.MaxValue);
            ValidateRangeInSheet(data, issues, "Enemy_Table.xlsx", "Enemy", "AttackCooldown", 0d, double.MaxValue);
            ValidateSpecialParameters(data, issues, "Enemy_Table.xlsx", "EnemySpecialStats",
                new HashSet<string>(StringComparer.Ordinal)
                {
                    "RetreatMoveSpeed", "ProjectileSpeed", "ProjectileLifetime", "HealRadius", "HealAmount", "HealInterval",
                    "ChildCount"
                });

            ValidateRangeInSheet(data, issues, "Core_Table.xlsx", "CoreGoldUpgrade", "IncreasePerLevel", double.Epsilon, double.MaxValue);
            ValidateRangeInSheet(data, issues, "Core_Table.xlsx", "CoreGoldUpgrade", "BaseCost", 1d, int.MaxValue);
            ValidateRangeInSheet(data, issues, "Core_Table.xlsx", "CoreSlotEffect", "MaxStackCount", 1d, int.MaxValue);
            ValidateOptionalRangeInSheet(data, issues, "Core_Table.xlsx", "CoreSlotEffect", "Value", 0d, double.MaxValue);
            ValidateOptionalRangeInSheet(data, issues, "Core_Table.xlsx", "CoreSlotEffect", "MaxTotalValue", 0d, double.MaxValue);
            ValidateOptionalRangeInSheet(data, issues, "Core_Table.xlsx", "CoreSlotEffect", "FlatHealing", 0d, double.MaxValue);
            ValidateOptionalRangeInSheet(data, issues, "Core_Table.xlsx", "CoreSlotEffect", "MaxHpPercentHealing", 0d, double.MaxValue);
            ValidateOptionalRangeInSheet(data, issues, "Core_Table.xlsx", "CoreSlotEffect", "Interval", 0.05d, double.MaxValue);
            ValidateUpgradeGrowth(data, issues, "Core_Table.xlsx", "CoreGoldUpgrade");

            ValidateWaveValues(data, issues);
            ValidateRewardValues(data, issues);
            ValidateGameConfigValues(data, issues);
            ValidateGemValues(data, issues);
        }

        private static void ValidateRequiredSettingRows(DataTableSet data, List<DataTableIssue> issues)
        {
            RequireValues(data, issues, "Wave_Table.xlsx", "WaveSettings", "Setting",
                "Wave1", "Wave2", "Wave3", "Wave4", "Wave5", "WavesPerGrowthSegment",
                "EnemyIncreasePerSegment", "GrowthCurveExponent", "HpMultiplierPerWave",
                "WavesPerDamageIncrease", "DamageMultiplierPerStep", "ReferenceEnemyCount",
                "ReferenceSpawnDuration", "SpawnIntervalMultiplierPerWave", "MinimumSpawnInterval",
                "MaximumConsecutiveSameType", "UseFixedRandomSeed", "RandomSeed");
            RequireValues(data, issues, "Reward_Table.xlsx", "RewardSettings", "Setting",
                "CardCount", "MinimumNewTowerCards", "BronzeProbability", "SilverProbability",
                "GoldProbability", "PlatinumProbability");
            RequireValues(data, issues, "GameConfig_Table.xlsx", "GameSettings", "Setting",
                "InitialTowerSlotNumber", "StartingTowerId");
            RequireValues(data, issues, "GameConfig_Table.xlsx", "EconomySettings", "Setting",
                "ScorePerEnemy", "BaseCoins", "CoinsPerWave", "CoinRewardStartWave", "EarlyExitCoinsPenaltyRate",
                "SpawnIntervalMin", "SpawnIntervalMax", "MaxActiveGems", "RewardMin", "RewardMax",
                "EnemyGoldGrowthRate", "EnemyGoldGrowthStartWave");
            RequireValues(data, issues, "Gem_Table.xlsx", "GemSettings", "Setting",
                "MoveSpeed", "BounceRandomAngle", "LeftMargin", "RightMargin", "BottomMargin", "TopMargin",
                "VisualScale", "TouchHitboxScale", "LifetimeMin", "LifetimeMax", "EnableTouchHint",
                "TouchHintInterval", "TouchHintDuration", "TouchHintBlinkCount");
            RequireValues(data, issues, "GameConfig_Table.xlsx", "PlayerExp", "Level", "1", "2", "3", "4", "5");
        }

        private static void RequireValues(
            DataTableSet data,
            List<DataTableIssue> issues,
            string file,
            string sheetName,
            string column,
            params string[] requiredValues)
        {
            if (!data.TryGetSheet(file, sheetName, out DataTableSheet sheet))
                return;

            var existing = new HashSet<string>(sheet.Rows.Select(row => row.GetValue(column)), StringComparer.Ordinal);

            foreach (string required in requiredValues)
            {
                if (!existing.Contains(required))
                    AddError(issues, sheetName, required, column, $"Required {column} row is missing.");
            }
        }

        private static void ValidateSpecialParameters(
            DataTableSet data,
            List<DataTableIssue> issues,
            string file,
            string sheetName,
            HashSet<string> strictlyPositiveParameters)
        {
            if (!data.TryGetSheet(file, sheetName, out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                if (row.GetValue("Parameter") == "ChildEnemyId" ||
                    !double.TryParse(row.GetValue("Value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                {
                    continue;
                }

                bool strictlyPositive = strictlyPositiveParameters.Contains(row.GetValue("Parameter"));

                if (value < 0d || strictlyPositive && value <= 0d)
                {
                    AddError(issues, sheetName, GetBestId(row), "Value",
                        strictlyPositive ? "Value must be greater than zero." : "Value must not be negative.");
                }
            }
        }

        private static void ValidateUpgradeGrowth(
            DataTableSet data,
            List<DataTableIssue> issues,
            string file,
            string sheetName)
        {
            if (!data.TryGetSheet(file, sheetName, out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                if (double.TryParse(row.GetValue("CostGrowthValue"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double growth))
                {
                    bool valid = row.GetValue("CostGrowth") == nameof(CoreGoldUpgradeCostGrowth.Linear)
                        ? growth >= 0d
                        : growth >= 1d;

                    if (!valid)
                        AddError(issues, sheetName, GetBestId(row), "CostGrowthValue",
                            "Cost growth value is invalid for the selected growth type.");
                }

                if (bool.TryParse(row.GetValue("HasMaxLevel"), out bool hasMaxLevel) && hasMaxLevel &&
                    int.TryParse(row.GetValue("MaxLevel"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out int maxLevel) && maxLevel <= 0)
                {
                    AddError(issues, sheetName, GetBestId(row), "MaxLevel",
                        "MaxLevel must be positive when HasMaxLevel is true.");
                }
            }
        }

        private static void ValidateWaveValues(DataTableSet data, List<DataTableIssue> issues)
        {
            ValidateRangeInSheet(data, issues, "Wave_Table.xlsx", "WaveEnemies", "FirstWaveMinimumCount", 0d, int.MaxValue);
            ValidateRangeInSheet(data, issues, "Wave_Table.xlsx", "WavePatterns", "SelectionWeight", 0d, double.MaxValue);

            foreach (string column in new[] { "NormalWeight", "RangedWeight", "TankWeight", "SplitWeight", "HealerWeight" })
                ValidateRangeInSheet(data, issues, "Wave_Table.xlsx", "WavePatterns", column, 0d, double.MaxValue);

            if (data.TryGetSheet("Wave_Table.xlsx", "WaveRules", out DataTableSheet rules))
            {
                foreach (DataTableRow row in rules.Rows)
                {
                    int first = ParseInteger(row.GetValue("FirstWave"));
                    int last = ParseInteger(row.GetValue("LastWave"));
                    string type = row.GetValue("RuleType");

                    if (first < 1)
                        AddError(issues, "WaveRules", GetBestId(row), "FirstWave", "FirstWave must be positive.");
                    if (type == "ExcludedWaveRanges" && last < first ||
                        type == "MinimumCountRules" && last != 0 && last < first)
                    {
                        AddError(issues, "WaveRules", GetBestId(row), "LastWave",
                            "LastWave must be zero for an open-ended minimum rule or not less than FirstWave.");
                    }

                    if (type == "MinimumCountRules" && ParseInteger(row.GetValue("MinimumCount")) < 0)
                        AddError(issues, "WaveRules", GetBestId(row), "MinimumCount", "MinimumCount must not be negative.");
                }
            }

            if (data.TryGetSheet("Wave_Table.xlsx", "WavePatterns", out DataTableSheet patterns))
            {
                foreach (DataTableRow row in patterns.Rows)
                {
                    if (bool.TryParse(row.GetValue("RequiresEnemy"), out bool required) && required &&
                        string.IsNullOrWhiteSpace(row.GetValue("RequiredEnemyType")))
                    {
                        AddError(issues, "WavePatterns", GetBestId(row), "RequiredEnemyType",
                            "RequiredEnemyType is required when RequiresEnemy is true.");
                    }
                }
            }

            if (!data.TryGetSheet("Wave_Table.xlsx", "WaveSettings", out DataTableSheet settings))
                return;

            var minimums = new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["Wave1"] = 1d,
                ["Wave2"] = 1d,
                ["Wave3"] = 1d,
                ["Wave4"] = 1d,
                ["Wave5"] = 1d,
                ["WavesPerGrowthSegment"] = 1d,
                ["EnemyIncreasePerSegment"] = 0d,
                ["GrowthCurveExponent"] = 0.01d,
                ["HpMultiplierPerWave"] = 0.01d,
                ["WavesPerDamageIncrease"] = 1d,
                ["DamageMultiplierPerStep"] = 0.01d,
                ["ReferenceEnemyCount"] = 2d,
                ["ReferenceSpawnDuration"] = 0d,
                ["Wave1SpawnIntervalOverride"] = 0d,
                ["SpawnIntervalMultiplierPerWave"] = 0d,
                ["MinimumSpawnInterval"] = 0d,
                ["MaximumConsecutiveSameType"] = 1d,
                ["FirstCheckpoint"] = 2d,
                ["CheckpointInterval"] = 1d,
                ["CheckpointRequiredLead"] = 1d,
                ["CheckpointAdditionalCpRate"] = 0d
            };

            foreach (DataTableRow row in settings.Rows)
            {
                string setting = row.GetValue("Setting");
                string rawValue = row.GetValue("Value");

                if (string.IsNullOrWhiteSpace(rawValue))
                {
                    if (setting != "Wave1SpawnIntervalOverride")
                        AddError(issues, "WaveSettings", setting, "Value", "Value is required.");

                    continue;
                }

                if (!minimums.TryGetValue(setting, out double minimum) ||
                    !double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                {
                    continue;
                }

                double maximum = setting is "SpawnIntervalMultiplierPerWave" or "CheckpointAdditionalCpRate"
                    ? 1d : double.MaxValue;
                bool isCheckpointInteger = setting is "FirstCheckpoint" or "CheckpointInterval" or "CheckpointRequiredLead";
                if (isCheckpointInteger && (value != Math.Truncate(value) || value > int.MaxValue))
                    AddError(issues, "WaveSettings", setting, "Value", "Value must be an integer.");

                if (!double.IsFinite(value) || value < minimum || value > maximum)
                    AddError(issues, "WaveSettings", setting, "Value", $"Value must be between {minimum} and {maximum}.");
            }
        }

        private static void ValidateRewardValues(DataTableSet data, List<DataTableIssue> issues)
        {
            if (data.TryGetSheet("Reward_Table.xlsx", "Reward", out DataTableSheet rewards))
            {
                foreach (DataTableRow row in rewards.Rows)
                {
                    string effectType = row.GetValue("EffectType");
                    string rawValue = row.GetValue("Value");

                    if (!string.IsNullOrWhiteSpace(rawValue) &&
                        double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    {
                        double minimum = effectType == nameof(GoldRewardDefinition) ? 1d : 0d;

                        if (value < minimum)
                            AddError(issues, "Reward", row.GetValue("RewardId"), "Value",
                                $"Value must be at least {minimum}.");
                    }

                    string targetLevel = row.GetValue("TargetLevel");

                    if (!string.IsNullOrWhiteSpace(targetLevel) && ParseInteger(targetLevel) < 1)
                        AddError(issues, "Reward", row.GetValue("RewardId"), "TargetLevel",
                            "TargetLevel must be positive.");
                }
            }

            if (!data.TryGetSheet("Reward_Table.xlsx", "RewardSettings", out DataTableSheet settings))
                return;

            DataTableRow cardCountRow = settings.Rows.FirstOrDefault(row => row.GetValue("Setting") == "CardCount");
            DataTableRow minimumNewRow = settings.Rows.FirstOrDefault(row => row.GetValue("Setting") == "MinimumNewTowerCards");

            if (cardCountRow == null || minimumNewRow == null)
            {
                AddError(issues, "RewardSettings", "RewardSelection", "Setting",
                    "CardCount and MinimumNewTowerCards settings are required.");
                return;
            }

            int cardCount = ParseInteger(cardCountRow.GetValue("Value"));
            int minimumNew = ParseInteger(minimumNewRow.GetValue("Value"));

            if (cardCount < 1)
                AddError(issues, "RewardSettings", "CardCount", "Value", "CardCount must be positive.");
            if (minimumNew < 0 || minimumNew > cardCount)
                AddError(issues, "RewardSettings", "MinimumNewTowerCards", "Value",
                    "MinimumNewTowerCards must be between zero and CardCount.");

            foreach (DataTableRow row in settings.Rows.Where(row =>
                         row.GetValue("Setting").EndsWith("Probability", StringComparison.Ordinal)))
            {
                double value = ParseNumber(row.GetValue("Value"));

                if (value < 0d || value > 100d)
                    AddError(issues, "RewardSettings", row.GetValue("Setting"), "Value",
                        "Probability must be between 0 and 100.");
            }
        }

        private static void ValidateGameConfigValues(DataTableSet data, List<DataTableIssue> issues)
        {
            if (data.TryGetSheet("GameConfig_Table.xlsx", "GameSettings", out DataTableSheet gameSettings))
            {
                DataTableRow slots = gameSettings.Rows.FirstOrDefault(row => row.GetValue("Setting") == "InitialTowerSlotNumber");

                if (slots != null && ParseInteger(slots.GetValue("Value")) < 0)
                    AddError(issues, "GameSettings", "InitialTowerSlotNumber", "Value",
                        "InitialTowerSlotNumber must not be negative.");
            }

            if (data.TryGetSheet("GameConfig_Table.xlsx", "EconomySettings", out DataTableSheet economy))
            {
                foreach (DataTableRow row in economy.Rows)
                {
                    string setting = row.GetValue("Setting");
                    string raw = row.GetValue("Value");

                    if (string.IsNullOrWhiteSpace(raw) ||
                        !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    {
                        continue;
                    }

                    if (setting == "EarlyExitCoinsPenaltyRate" && (value < 0d || value > 1d))
                        AddError(issues, "EconomySettings", setting, "Value", "Value must be between 0 and 1.");
                    else if ((setting is "CoinRewardStartWave" or "RewardedAdCooldownSeconds") &&
                             (!double.IsFinite(value) || value < 1d || value > int.MaxValue || value != Math.Truncate(value)))
                        AddError(issues, "EconomySettings", setting, "Value", "Value must be a positive integer.");
                    else if (setting == "MaxActiveGems" && value != 1d)
                        AddError(issues, "EconomySettings", setting, "Value",
                            "Current FlyingGemService supports exactly one active gem.");
                    else if (setting != "EarlyExitCoinsPenaltyRate" && setting != "MaxActiveGems" && value < 0d)
                        AddError(issues, "EconomySettings", setting, "Value", "Value must not be negative.");
                }

                ValidateMinMaxRows(economy, issues, "EconomySettings", "SpawnIntervalMin", "SpawnIntervalMax");
                ValidateMinMaxRows(economy, issues, "EconomySettings", "RewardMin", "RewardMax");
            }

            if (!data.TryGetSheet("GameConfig_Table.xlsx", "PlayerExp", out DataTableSheet playerExp))
                return;

            foreach (DataTableRow row in playerExp.Rows)
            {
                if (ParseInteger(row.GetValue("RequiredExp")) < 1)
                    AddError(issues, "PlayerExp", row.GetValue("Level"), "RequiredExp", "RequiredExp must be positive.");

                string setting = row.GetValue("Setting");

                if (setting == "FallbackInitialRequirement" && ParseInteger(row.GetValue("Value")) < 1)
                    AddError(issues, "PlayerExp", setting, "Value", "FallbackInitialRequirement must be positive.");
                else if (setting == "RequirementIncreaseBeyondTable" && ParseInteger(row.GetValue("Value")) < 0)
                    AddError(issues, "PlayerExp", setting, "Value", "RequirementIncreaseBeyondTable must not be negative.");
            }
        }

        private static void ValidateGemValues(DataTableSet data, List<DataTableIssue> issues)
        {
            if (!data.TryGetSheet("Gem_Table.xlsx", "GemSettings", out DataTableSheet settings))
                return;

            foreach (DataTableRow row in settings.Rows)
            {
                string setting = row.GetValue("Setting");

                if (setting == "EnableTouchHint" ||
                    !double.TryParse(row.GetValue("Value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                {
                    continue;
                }

                double minimum = setting switch
                {
                    "VisualScale" or "LifetimeMin" or "LifetimeMax" or "TouchHintInterval" or "TouchHintDuration" => 0.1d,
                    "TouchHitboxScale" => 1d,
                    "TouchHintBlinkCount" => 1d,
                    _ => 0d
                };
                double maximum = setting == "BounceRandomAngle" ? 45d : double.MaxValue;

                if (value < minimum || value > maximum)
                    AddError(issues, "GemSettings", setting, "Value", $"Value must be between {minimum} and {maximum}.");
            }

            ValidateMinMaxRows(settings, issues, "GemSettings", "LifetimeMin", "LifetimeMax");
        }

        private static void ValidateMinMaxRows(
            DataTableSheet sheet,
            List<DataTableIssue> issues,
            string table,
            string minimumSetting,
            string maximumSetting)
        {
            DataTableRow minimumRow = sheet.Rows.FirstOrDefault(row => row.GetValue("Setting") == minimumSetting);
            DataTableRow maximumRow = sheet.Rows.FirstOrDefault(row => row.GetValue("Setting") == maximumSetting);

            if (minimumRow == null || maximumRow == null ||
                !double.TryParse(minimumRow.GetValue("Value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double minimum) ||
                !double.TryParse(maximumRow.GetValue("Value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double maximum))
            {
                return;
            }

            if (maximum < minimum)
                AddError(issues, table, maximumSetting, "Value", $"{maximumSetting} must not be less than {minimumSetting}.");
        }

        private static void ValidateRangeInSheet(
            DataTableSet data,
            List<DataTableIssue> issues,
            string file,
            string sheetName,
            string column,
            double minimum,
            double maximum)
        {
            if (!data.TryGetSheet(file, sheetName, out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                if (!double.TryParse(row.GetValue(column), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double value))
                {
                    continue;
                }

                if (value < minimum || value > maximum)
                    AddError(issues, sheetName, GetBestId(row), column,
                        $"Value must be between {minimum} and {maximum}.");
            }
        }

        private static void ValidateOptionalRangeInSheet(
            DataTableSet data,
            List<DataTableIssue> issues,
            string file,
            string sheetName,
            string column,
            double minimum,
            double maximum)
        {
            ValidateRangeInSheet(data, issues, file, sheetName, column, minimum, maximum);
        }

        private static void ValidateRange(
            DataTableSet data,
            List<DataTableIssue> issues,
            string sheetName,
            string column,
            double minimum,
            double maximum)
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", sheetName, out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
                ValidateCellRange(row, issues, sheetName, column, minimum, maximum);
        }

        private static void ValidateCellRange(
            DataTableRow row, List<DataTableIssue> issues, string sheetName, string column, double minimum, double maximum)
        {
            if (!double.TryParse(row.GetValue(column), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double value) ||
                double.IsNaN(value) || double.IsInfinity(value))
            {
                return;
            }

            if (value < minimum || value > maximum)
                AddError(issues, sheetName, GetBestId(row), column,
                    $"Value must be between {minimum} and {maximum}.");
        }

        private static void CheckSupportedColumn(
            DataTableSet data,
            List<DataTableIssue> issues,
            string file,
            string sheetName,
            string column,
            bool allowBlank = false)
        {
            if (!data.TryGetSheet(file, sheetName, out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string value = row.GetValue(column);

                if (allowBlank && string.IsNullOrWhiteSpace(value))
                    continue;
                if (!SupportedTypes.Contains(value))
                    AddError(issues, sheetName, GetBestId(row), column, $"Unsupported data type: {value}");
            }
        }

        private static void CheckReferences(
            DataTableSet data,
            List<DataTableIssue> issues,
            string file,
            string sheetName,
            string column,
            HashSet<string> validIds)
        {
            if (!data.TryGetSheet(file, sheetName, out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
                CheckOptionalReference(issues, sheetName, GetBestId(row), column, row.GetValue(column), validIds);
        }

        private static void CheckOptionalReference(
            List<DataTableIssue> issues,
            string table,
            string dataId,
            string property,
            string value,
            HashSet<string> validIds)
        {
            if (!string.IsNullOrWhiteSpace(value) && !validIds.Contains(value))
                AddError(issues, table, dataId, property, $"Referenced ID does not exist: {value}");
        }

        private static HashSet<string> Values(
            DataTableSet data,
            string file,
            string sheetName,
            string column,
            bool ignoreBlank = false)
        {
            if (!data.TryGetSheet(file, sheetName, out DataTableSheet sheet))
                return new HashSet<string>(StringComparer.Ordinal);

            return new HashSet<string>(
                sheet.Rows.Select(row => row.GetValue(column))
                    .Where(value => !ignoreBlank || !string.IsNullOrWhiteSpace(value)),
                StringComparer.Ordinal);
        }

        private static bool IsValidType(string rawValue, DataTableValueType valueType)
        {
            return valueType switch
            {
                DataTableValueType.String => true,
                DataTableValueType.Integer => int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                DataTableValueType.Number => TryParseFiniteNumber(rawValue),
                DataTableValueType.Boolean => bool.TryParse(rawValue, out _),
                DataTableValueType.Scalar => bool.TryParse(rawValue, out _) ||
                    TryParseFiniteNumber(rawValue) ||
                    !string.IsNullOrWhiteSpace(rawValue),
                _ => false
            };
        }

        public static string BuildKey(DataTableRow row, IReadOnlyList<string> keyColumns) =>
            string.Join("/", keyColumns.Select(row.GetValue));

        private static string GetBestId(DataTableRow row)
        {
            string[] candidates = { "RewardId", "EnemyId", "TowerId", "UpgradeId", "SlotEffectId", "PatternType", "Setting", "OwnerId" };
            return candidates.Select(row.GetValue).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? $"Row {row.RowNumber}";
        }

        private static double ParseNumber(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : 0d;

        private static int ParseInteger(string value) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

        private static bool TryParseFiniteNumber(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
            !double.IsNaN(parsed) && !double.IsInfinity(parsed);

        private static void AddError(
            List<DataTableIssue> issues,
            string table,
            string dataId,
            string property,
            string message) =>
            issues.Add(new DataTableIssue(DataTableIssueSeverity.Error, table, dataId, property, message));
    }
}
