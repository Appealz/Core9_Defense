using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Core9.DataTables.Editor
{
    internal sealed class Core9DataTableAssetContext
    {
        public Core9DataTableAssetContext(IReadOnlyDictionary<string, CoreSlotEffectDefinition> slotEffects)
        {
            SlotEffects = slotEffects;
        }

        public IReadOnlyDictionary<string, CoreSlotEffectDefinition> SlotEffects { get; }
    }

    public enum Core9ApplyTable
    {
        Tower,
        Enemy,
        Core,
        Wave,
        Reward,
        GameConfig,
        Gem
    }

    public sealed class DataTableApplyPreview
    {
        internal DataTableApplyPreview(
            DataTableReport report,
            string fingerprint,
            Core9ApplyTable[] tables,
            Core9DataTableAssetContext assetContext = null)
        {
            Report = report;
            Fingerprint = fingerprint ?? string.Empty;
            Tables = tables ?? Array.Empty<Core9ApplyTable>();
            AssetContext = assetContext;
        }

        public DataTableReport Report { get; }
        public IReadOnlyList<Core9ApplyTable> Tables { get; }
        internal string Fingerprint { get; }
        internal Core9DataTableAssetContext AssetContext { get; }
    }

    public sealed class DataTableApplyResult
    {
        internal DataTableApplyResult(bool succeeded, bool blocked, string message)
        {
            Succeeded = succeeded;
            Blocked = blocked;
            Message = message ?? string.Empty;
        }

        public bool Succeeded { get; }
        public bool Blocked { get; }
        public string Message { get; }
        public List<DataTableDiffEntry> AppliedEntries { get; } = new();
        public List<DataTableIssue> Issues { get; } = new();
        public int ChangedCount => AppliedEntries.Count;
    }

    public static class Core9DataTableApplyService
    {
        private static readonly Core9ApplyTable[] AllTables =
        {
            Core9ApplyTable.Tower,
            Core9ApplyTable.Enemy,
            Core9ApplyTable.Core,
            Core9ApplyTable.Wave,
            Core9ApplyTable.Reward,
            Core9ApplyTable.GameConfig,
            Core9ApplyTable.Gem
        };

        private static readonly IReadOnlyDictionary<Core9ApplyTable, string> WorkbookNames =
            new Dictionary<Core9ApplyTable, string>
            {
                [Core9ApplyTable.Tower] = "Tower_Table.xlsx",
                [Core9ApplyTable.Enemy] = "Enemy_Table.xlsx",
                [Core9ApplyTable.Core] = "Core_Table.xlsx",
                [Core9ApplyTable.Wave] = "Wave_Table.xlsx",
                [Core9ApplyTable.Reward] = "Reward_Table.xlsx",
                [Core9ApplyTable.GameConfig] = "GameConfig_Table.xlsx",
                [Core9ApplyTable.Gem] = "Gem_Table.xlsx"
            };

        private static readonly IReadOnlyDictionary<Core9ApplyTable, HashSet<string>> TableNames =
            new Dictionary<Core9ApplyTable, HashSet<string>>
            {
                [Core9ApplyTable.Tower] = Core9TowerTableApplyService.TowerTableNames,
                [Core9ApplyTable.Enemy] = Set("Enemy", "EnemySpecialStats"),
                [Core9ApplyTable.Core] = Set("CoreGoldUpgrade", "CoreSlotEffect"),
                [Core9ApplyTable.Wave] = Set("WaveEnemies", "WaveRules", "WavePatterns", "WaveSettings"),
                [Core9ApplyTable.Reward] = Set("Reward", "RewardSettings"),
                [Core9ApplyTable.GameConfig] = Set("GameSettings", "TowerCapacity", "EconomySettings", "PlayerExp"),
                [Core9ApplyTable.Gem] = Set("GemSettings")
            };

        private static readonly IReadOnlyDictionary<string, string> EnemyPropertyPaths =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["MaxHp"] = "_maxHp",
                ["AttackDamage"] = "_attackDamage",
                ["MoveSpeed"] = "_moveSpeed",
                ["AttackRange"] = "_attackRange",
                ["AttackCooldown"] = "_attackCooldown",
                ["GoldReward"] = "_goldReward",
                ["ExperienceReward"] = "_experienceReward"
            };

        private static readonly IReadOnlyDictionary<string, string> GoldUpgradePropertyPaths =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["IncreasePerLevel"] = "_flatIncreasePerLevel",
                ["BaseCost"] = "_baseCost",
                ["CostGrowth"] = "_costGrowth",
                ["CostGrowthValue"] = "_costGrowthValue",
                ["HasMaxLevel"] = "_hasMaxLevel",
                ["MaxLevel"] = "_maxLevel"
            };

        private static readonly IReadOnlyDictionary<string, string> EconomyPropertyPaths =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ScorePerEnemy"] = "_scorePerEnemy",
                ["BaseCoins"] = "_baseCoins",
                ["CoinsPerWave"] = "_coinsPerWave",
                ["CoinRewardStartWave"] = "_coinRewardStartWave",
                ["EarlyExitCoinsPenaltyRate"] = "_earlyExitCoinsPenaltyRate",
                ["RewardedAdCooldownSeconds"] = "_rewardedAdCooldownSeconds"
            };

        private static readonly IReadOnlyDictionary<string, string> GemPropertyPaths =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["SpawnIntervalMin"] = "_spawnIntervalMin",
                ["SpawnIntervalMax"] = "_spawnIntervalMax",
                ["MaxActiveGems"] = "_maxActiveGems",
                ["MoveSpeed"] = "_moveSpeed",
                ["BounceRandomAngle"] = "_bounceRandomAngle",
                ["LeftMargin"] = "_leftMargin",
                ["RightMargin"] = "_rightMargin",
                ["BottomMargin"] = "_bottomMargin",
                ["TopMargin"] = "_topMargin",
                ["VisualScale"] = "_visualScale",
                ["TouchHitboxScale"] = "_touchHitboxScale",
                ["LifetimeMin"] = "_lifetimeMin",
                ["LifetimeMax"] = "_lifetimeMax",
                ["RewardMin"] = "_rewardMin",
                ["RewardMax"] = "_rewardMax",
                ["EnableTouchHint"] = "_enableTouchHint",
                ["TouchHintInterval"] = "_touchHintInterval",
                ["TouchHintDuration"] = "_touchHintDuration",
                ["TouchHintBlinkCount"] = "_touchHintBlinkCount"
            };

        public static IReadOnlyList<Core9ApplyTable> SupportedTables => AllTables;

        public static DataTableApplyPreview CreateProjectPreview(params Core9ApplyTable[] tables)
        {
            Core9ApplyTable[] selection = NormalizeSelection(tables);

            try
            {
                DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
                GameStartData startData = AssetDatabase.LoadAssetAtPath<GameStartData>(
                    Core9DataTableDiffEngine.GameStartDataPath);
                return CreatePreview(data, startData, selection);
            }
            catch (Exception exception)
            {
                var report = new DataTableReport();
                report.Issues.Add(new DataTableIssue(
                    DataTableIssueSeverity.Error,
                    "Apply",
                    string.Empty,
                    string.Empty,
                    exception.ToString()));
                return new DataTableApplyPreview(report, string.Empty, selection);
            }
        }

        public static DataTableApplyPreview CreateAllProjectPreview() => CreateProjectPreview(AllTables);

        public static DataTableApplyPreview CreatePreview(
            DataTableSet data,
            GameStartData startData,
            params Core9ApplyTable[] tables)
        {
            return CreatePreview(data, startData, null, tables);
        }

        internal static DataTableApplyPreview CreatePreview(
            DataTableSet data,
            GameStartData startData,
            Core9DataTableAssetContext assetContext,
            params Core9ApplyTable[] tables)
        {
            Core9ApplyTable[] selection = NormalizeSelection(tables);
            DataTableReport report = Core9DataTableService.PreviewDiff(data, startData, assetContext?.SlotEffects);
            string fingerprint = report.HasErrors
                ? string.Empty
                : CreateFingerprint(data, startData, report, selection, assetContext);
            return new DataTableApplyPreview(report, fingerprint, selection, assetContext);
        }

        public static DataTableApplyResult ApplyProject(DataTableApplyPreview expectedPreview)
        {
            try
            {
                DataTableSet currentData = Core9XlsxReader.ReadProjectDataTables();
                GameStartData startData = AssetDatabase.LoadAssetAtPath<GameStartData>(
                    Core9DataTableDiffEngine.GameStartDataPath);
                return Apply(expectedPreview, currentData, startData, true, null);
            }
            catch (Exception exception)
            {
                return Failed("Data Table Apply could not start.", exception);
            }
        }

        public static DataTableApplyResult Apply(
            DataTableApplyPreview expectedPreview,
            DataTableSet currentData,
            GameStartData startData,
            bool persistAssets,
            Action<int> afterOperation = null)
        {
            if (expectedPreview == null || string.IsNullOrWhiteSpace(expectedPreview.Fingerprint))
                return Blocked("Run Preview Diff successfully before Apply.");
            if (expectedPreview.Report.HasErrors)
                return Blocked("Apply is blocked because the preview contains validation errors.");

            Core9ApplyTable[] selection = NormalizeSelection(expectedPreview.Tables.ToArray());
            DataTableApplyPreview currentPreview = CreatePreview(
                currentData, startData, expectedPreview.AssetContext, selection);

            if (currentPreview.Report.HasErrors)
            {
                DataTableApplyResult invalid = Blocked("Apply is blocked because validation now reports errors.");
                invalid.Issues.AddRange(currentPreview.Report.Issues);
                return invalid;
            }

            if (!string.Equals(expectedPreview.Fingerprint, currentPreview.Fingerprint, StringComparison.Ordinal))
                return Blocked("Excel or Unity SO state changed after Preview Diff. Refresh Preview before Apply.");

            var planIssues = new List<DataTableIssue>();
            List<Core9SerializedApplyOperation> operations = BuildOperations(
                currentData, startData, selection, expectedPreview.AssetContext, planIssues);

            if (planIssues.Any(issue => issue.Severity == DataTableIssueSeverity.Error))
            {
                DataTableApplyResult invalidPlan = Blocked("Apply plan contains errors.");
                invalidPlan.Issues.AddRange(planIssues);
                return invalidPlan;
            }

            string tableLabel = selection.Length == AllTables.Length
                ? "all data tables"
                : string.Join(", ", selection.Select(value => value.ToString()));
            var result = new DataTableApplyResult(
                true,
                false,
                operations.Count == 0
                    ? $"{tableLabel} are already up to date."
                    : $"Applied {tableLabel} successfully.");
            result.Issues.AddRange(planIssues);
            AddUnsupportedChangeWarnings(currentPreview.Report, selection, result.Issues);

            if (operations.Count == 0)
                return result;

            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply Core9 Data Tables");
            UnityEngine.Object[] targets = operations.Select(operation => operation.Target).Distinct().ToArray();
            Undo.RegisterCompleteObjectUndo(targets, "Apply Core9 Data Tables");

            try
            {
                VerifyOperationPreconditions(operations);

                for (int i = 0; i < operations.Count; i++)
                {
                    Core9SerializedApplyOperation operation = operations[i];
                    var serializedObject = new SerializedObject(operation.Target);
                    serializedObject.Update();
                    SerializedProperty property = serializedObject.FindProperty(operation.PropertyPath);

                    if (property == null)
                        throw new InvalidOperationException($"Serialized property disappeared: {operation.PropertyPath}");

                    operation.SetValue(property);
                    serializedObject.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(operation.Target);
                    afterOperation?.Invoke(i + 1);
                }

                DataTableReport postApplyReport = Core9DataTableService.PreviewDiff(
                    currentData, startData, expectedPreview.AssetContext?.SlotEffects);
                DataTableDiffEntry remaining = postApplyReport.Entries.FirstOrDefault(entry =>
                    entry.Changed && IsSelectedSupportedEntry(selection, entry));

                if (postApplyReport.HasErrors || remaining != null)
                {
                    string detail = remaining == null
                        ? "Post-Apply validation failed."
                        : $"Post-Apply diff remains: {remaining.Table}/{remaining.DataId}/{remaining.PropertyName}.";
                    throw new InvalidOperationException(detail);
                }

                if (persistAssets)
                    AssetDatabase.SaveAssets();

                Undo.CollapseUndoOperations(undoGroup);

                foreach (Core9SerializedApplyOperation operation in operations)
                    result.AppliedEntries.Add(operation.ToDiffEntry());

                return result;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(undoGroup);

                if (persistAssets)
                {
                    try
                    {
                        AssetDatabase.SaveAssets();
                    }
                    catch
                    {
                    }
                }

                return Failed("Data Table Apply failed and all in-memory changes were reverted.", exception);
            }
        }

        private static List<Core9SerializedApplyOperation> BuildOperations(
            DataTableSet data,
            GameStartData startData,
            IReadOnlyCollection<Core9ApplyTable> selection,
            Core9DataTableAssetContext assetContext,
            List<DataTableIssue> issues)
        {
            var operations = new List<Core9SerializedApplyOperation>();

            if (startData == null)
            {
                AddError(issues, "Apply", string.Empty, string.Empty, "GameStartData is missing.");
                return operations;
            }

            foreach (Core9ApplyTable table in selection)
            {
                switch (table)
                {
                    case Core9ApplyTable.Tower:
                        operations.AddRange(Core9TowerTableApplyService.BuildOperations(data, startData, issues));
                        break;
                    case Core9ApplyTable.Enemy:
                        BuildEnemyOperations(data, startData, operations, issues);
                        break;
                    case Core9ApplyTable.Core:
                        BuildCoreOperations(data, startData, assetContext, operations, issues);
                        break;
                    case Core9ApplyTable.Wave:
                        BuildWaveOperations(data, startData, operations, issues);
                        break;
                    case Core9ApplyTable.Reward:
                        BuildRewardOperations(data, startData, operations, issues);
                        break;
                    case Core9ApplyTable.GameConfig:
                        BuildGameConfigOperations(data, startData, operations, issues);
                        break;
                    case Core9ApplyTable.Gem:
                        BuildGemOperations(data, startData, operations, issues);
                        break;
                }
            }

            return operations;
        }

        private static void BuildEnemyOperations(
            DataTableSet data,
            GameStartData startData,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (startData.Enemies == null)
            {
                AddError(issues, "EnemyApply", string.Empty, string.Empty, "EnemyCatalog is missing.");
                return;
            }

            Dictionary<string, EnemyConfig> enemies = startData.Enemies.Entries
                .Where(entry => entry != null && entry.Config != null)
                .ToDictionary(entry => entry.Id, entry => entry.Config, StringComparer.Ordinal);

            if (data.TryGetSheet("Enemy_Table.xlsx", "Enemy", out DataTableSheet enemySheet))
            {
                foreach (DataTableRow row in enemySheet.Rows)
                {
                    string id = row.GetValue("EnemyId");

                    if (!enemies.TryGetValue(id, out EnemyConfig enemy))
                        continue;

                    foreach (KeyValuePair<string, string> mapping in EnemyPropertyPaths)
                        TryAddOperation(operations, issues, row, "Enemy", id, mapping.Key, enemy, mapping.Value);
                }
            }

            if (!data.TryGetSheet("Enemy_Table.xlsx", "EnemySpecialStats", out DataTableSheet specialSheet))
                return;

            foreach (DataTableRow row in specialSheet.Rows)
            {
                string ownerId = row.GetValue("OwnerId");
                string definitionType = row.GetValue("DefinitionType");
                string parameter = row.GetValue("Parameter");
                string id = ownerId + "/" + definitionType + "/" + parameter;

                if (parameter == "ChildEnemyId" || !enemies.TryGetValue(ownerId, out EnemyConfig enemy))
                    continue;

                string root = definitionType switch
                {
                    nameof(EnemyConfig) => string.Empty,
                    _ when enemy.MovementDefinition != null && enemy.MovementDefinition.GetType().Name == definitionType =>
                        "_movementDefinition.",
                    _ when enemy.AttackDefinition != null && enemy.AttackDefinition.GetType().Name == definitionType =>
                        "_attackDefinition.",
                    _ when enemy.AbilityDefinition != null && enemy.AbilityDefinition.GetType().Name == definitionType =>
                        "_abilityDefinition.",
                    _ when enemy.DeathBehaviorDefinition != null && enemy.DeathBehaviorDefinition.GetType().Name == definitionType =>
                        "_deathBehaviorDefinition.",
                    _ => null
                };

                if (root == null)
                    continue;

                string fieldName = "_" + char.ToLowerInvariant(parameter[0]) + parameter.Substring(1);
                TryAddOperation(operations, issues, row, "EnemySpecialStats", id, "Value", enemy, root + fieldName);
            }
        }

        private static void BuildCoreOperations(
            DataTableSet data,
            GameStartData startData,
            Core9DataTableAssetContext assetContext,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (startData.Towers == null)
            {
                AddError(issues, "CoreApply", string.Empty, string.Empty, "TowerCatalog is missing.");
                return;
            }

            if (data.TryGetSheet("Core_Table.xlsx", "CoreGoldUpgrade", out DataTableSheet goldSheet))
            {
                Dictionary<string, CoreGoldUpgradeData> upgrades = startData.Towers.CoreGoldUpgrades
                    .Where(value => value != null)
                    .ToDictionary(value => value.UpgradeId, StringComparer.Ordinal);

                foreach (DataTableRow row in goldSheet.Rows)
                {
                    string id = row.GetValue("UpgradeId");

                    if (!upgrades.TryGetValue(id, out CoreGoldUpgradeData upgrade))
                        continue;

                    foreach (KeyValuePair<string, string> mapping in GoldUpgradePropertyPaths)
                        TryAddOperation(operations, issues, row, "CoreGoldUpgrade", id, mapping.Key, upgrade, mapping.Value);
                }
            }

            if (!data.TryGetSheet("Core_Table.xlsx", "CoreSlotEffect", out DataTableSheet effectSheet))
                return;

            IReadOnlyDictionary<string, CoreSlotEffectDefinition> effects =
                assetContext?.SlotEffects ?? LoadSlotEffects(issues);

            foreach (DataTableRow row in effectSheet.Rows)
            {
                string id = row.GetValue("SlotEffectId");

                if (!effects.TryGetValue(id, out CoreSlotEffectDefinition effect))
                    continue;

                TryAddOperation(operations, issues, row, "CoreSlotEffect", id, "MaxStackCount", effect, "_maxStackCount");

                if (effect is StatCoreSlotEffectDefinition)
                {
                    TryAddOperation(operations, issues, row, "CoreSlotEffect", id, "Value", effect, "_value");
                    TryAddOperation(operations, issues, row, "CoreSlotEffect", id, "MaxTotalValue", effect, "_maxTotalValue");
                }
                else if (effect is HealthRegenerationCoreSlotEffectDefinition)
                {
                    TryAddOperation(operations, issues, row, "CoreSlotEffect", id, "FlatHealing", effect, "_flatHealing");
                    TryAddOperation(operations, issues, row, "CoreSlotEffect", id, "MaxHpPercentHealing", effect, "_maxHpPercentHealing");
                    TryAddOperation(operations, issues, row, "CoreSlotEffect", id, "Interval", effect, "_interval");
                }
            }
        }

        private static void BuildWaveOperations(
            DataTableSet data,
            GameStartData startData,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            WaveGenerationSettings settings = startData.Balance?.WaveGeneration;

            if (settings == null)
            {
                AddError(issues, "WaveApply", string.Empty, string.Empty, "WaveGenerationSettings is missing.");
                return;
            }

            Dictionary<EnemyConfig, string> enemyIds = startData.Enemies.Entries
                .Where(entry => entry != null && entry.Config != null)
                .ToDictionary(entry => entry.Config, entry => entry.Id);
            var phaseIndexes = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < settings.EnemyPhases.Count; i++)
            {
                WaveEnemyPhaseDefinition phase = settings.EnemyPhases[i];

                if (phase != null && enemyIds.TryGetValue(phase.EnemyConfig, out string enemyId))
                    phaseIndexes[enemyId] = i;
            }

            if (data.TryGetSheet("Wave_Table.xlsx", "WaveEnemies", out DataTableSheet enemySheet))
            {
                foreach (DataTableRow row in enemySheet.Rows)
                {
                    string id = row.GetValue("EnemyId");

                    if (!phaseIndexes.TryGetValue(id, out int phaseIndex))
                        continue;

                    string root = $"_enemyPhases.Array.data[{phaseIndex}].";
                    TryAddOperation(operations, issues, row, "WaveEnemies", id, "EnemyType", settings, root + "_enemyType");
                    TryAddOperation(operations, issues, row, "WaveEnemies", id, "FirstWave", settings, root + "_firstWave");
                    TryAddOperation(operations, issues, row, "WaveEnemies", id, "FirstWaveMinimumCount", settings,
                        root + "_firstWaveMinimumCount");
                    TryAddOperation(operations, issues, row, "WaveEnemies", id, "MaximumCount", settings,
                        root + "_maximumCount");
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

                    if (!phaseIndexes.TryGetValue(enemyId, out int phaseIndex))
                        continue;

                    string listField = ruleType == "ExcludedWaveRanges"
                        ? "_excludedWaveRanges"
                        : "_minimumCountRules";
                    string root = $"_enemyPhases.Array.data[{phaseIndex}].{listField}.Array.data[{ruleIndex}].";
                    TryAddOperation(operations, issues, row, "WaveRules", id, "FirstWave", settings, root + "_firstWave");
                    TryAddOperation(operations, issues, row, "WaveRules", id, "LastWave", settings, root + "_lastWave");

                    if (ruleType == "MinimumCountRules")
                        TryAddOperation(operations, issues, row, "WaveRules", id, "MinimumCount", settings,
                            root + "_minimumCount");
                }
            }

            if (data.TryGetSheet("Wave_Table.xlsx", "WavePatterns", out DataTableSheet patternSheet))
            {
                for (int patternIndex = 0; patternIndex < settings.Patterns.Count; patternIndex++)
                {
                    WavePatternDefinition pattern = settings.Patterns[patternIndex];
                    DataTableRow row = patternSheet.Rows.FirstOrDefault(value =>
                        value.GetValue("PatternType") == pattern.PatternType.ToString());

                    if (row == null)
                        continue;

                    string id = row.GetValue("PatternType");
                    string root = $"_patterns.Array.data[{patternIndex}].";
                    TryAddOperation(operations, issues, row, "WavePatterns", id, "SelectionWeight", settings,
                        root + "_selectionWeight");
                    TryAddOperation(operations, issues, row, "WavePatterns", id, "RequiresEnemy", settings,
                        root + "_requiresEnemy");
                    TryAddOperation(operations, issues, row, "WavePatterns", id, "RequiredEnemyType", settings,
                        root + "_requiredEnemyType");

                    string[] weightColumns = { "NormalWeight", "RangedWeight", "TankWeight", "SplitWeight", "HealerWeight" };
                    WaveEnemyType[] weightTypes =
                    {
                        WaveEnemyType.Normal,
                        WaveEnemyType.Ranged,
                        WaveEnemyType.Tank,
                        WaveEnemyType.Split,
                        WaveEnemyType.Healer
                    };

                    for (int weight = 0; weight < weightColumns.Length; weight++)
                    {
                        int weightIndex = FindWaveWeightIndex(pattern, weightTypes[weight]);

                        if (weightIndex < 0)
                        {
                            AddError(issues, "WavePatterns", id, weightColumns[weight],
                                "Existing SO weight entry is missing; list structure will not be changed.");
                            continue;
                        }

                        TryAddOperation(operations, issues, row, "WavePatterns", id, weightColumns[weight], settings,
                            root + $"_enemyWeights.Array.data[{weightIndex}]._weight");
                    }
                }
            }

            BuildWaveSettingOperations(data, settings, operations, issues);
        }

        private static void BuildWaveSettingOperations(
            DataTableSet data,
            WaveGenerationSettings settings,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (!data.TryGetSheet("Wave_Table.xlsx", "WaveSettings", out DataTableSheet sheet))
                return;

            var paths = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Wave1"] = "_difficulty._initialEnemyCounts.Array.data[0]",
                ["Wave2"] = "_difficulty._initialEnemyCounts.Array.data[1]",
                ["Wave3"] = "_difficulty._initialEnemyCounts.Array.data[2]",
                ["Wave4"] = "_difficulty._initialEnemyCounts.Array.data[3]",
                ["Wave5"] = "_difficulty._initialEnemyCounts.Array.data[4]",
                ["WavesPerGrowthSegment"] = "_difficulty._wavesPerGrowthSegment",
                ["EnemyIncreasePerSegment"] = "_difficulty._enemyIncreasePerSegment",
                ["GrowthCurveExponent"] = "_difficulty._growthCurveExponent",
                ["HpMultiplierPerWave"] = "_difficulty._hpMultiplierPerWave",
                ["WavesPerDamageIncrease"] = "_difficulty._wavesPerDamageIncrease",
                ["DamageMultiplierPerStep"] = "_difficulty._damageMultiplierPerStep",
                ["ReferenceEnemyCount"] = "_spawnSchedule._referenceEnemyCount",
                ["ReferenceSpawnDuration"] = "_spawnSchedule._referenceSpawnDuration",
                ["Wave1SpawnIntervalOverride"] = "_spawnSchedule._wave1SpawnIntervalOverride",
                ["SpawnIntervalMultiplierPerWave"] = "_spawnSchedule._spawnIntervalMultiplierPerWave",
                ["MinimumSpawnInterval"] = "_spawnSchedule._minimumSpawnInterval",
                ["MaximumConsecutiveSameType"] = "_spawnSchedule._maximumConsecutiveSameType",
                ["UseFixedRandomSeed"] = "_useFixedRandomSeed",
                ["RandomSeed"] = "_randomSeed",
                ["FirstCheckpoint"] = "_checkpoints._firstCheckpoint",
                ["CheckpointInterval"] = "_checkpoints._interval",
                ["CheckpointRequiredLead"] = "_checkpoints._requiredLead",
                ["CheckpointAdditionalCpRate"] = "_checkpoints._additionalCpRate"
            };

            foreach (DataTableRow row in sheet.Rows)
            {
                string setting = row.GetValue("Setting");

                if (paths.TryGetValue(setting, out string path))
                {
                    TryAddOperation(
                        operations,
                        issues,
                        row,
                        "WaveSettings",
                        setting,
                        "Value",
                        settings,
                        path,
                        setting == "Wave1SpawnIntervalOverride" ? "0" : null);
                }
            }
        }

        private static void BuildRewardOperations(
            DataTableSet data,
            GameStartData startData,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            RewardCatalog catalog = startData.Rewards;

            if (catalog == null)
            {
                AddError(issues, "RewardApply", string.Empty, string.Empty, "RewardCatalog is missing.");
                return;
            }

            Dictionary<string, RewardData> rewards = catalog.Rewards
                .Where(value => value != null)
                .ToDictionary(value => value.RewardId, StringComparer.Ordinal);

            if (data.TryGetSheet("Reward_Table.xlsx", "Reward", out DataTableSheet rewardSheet))
            {
                foreach (DataTableRow row in rewardSheet.Rows)
                {
                    string id = row.GetValue("RewardId");

                    if (!rewards.TryGetValue(id, out RewardData reward))
                        continue;

                    TryAddOperation(operations, issues, row, "Reward", id, "RewardName", reward, "_rewardName");
                    TryAddOperation(operations, issues, row, "Reward", id, "Category", reward, "_category");
                    TryAddOperation(operations, issues, row, "Reward", id, "Rarity", reward, "_rarity");
                    TryAddOperation(operations, issues, row, "Reward", id, "SelectionWeight", reward, "_selectionWeight");

                    switch (reward.RewardDefinition)
                    {
                        case GlobalStatRewardDefinition:
                            TryAddOperation(operations, issues, row, "Reward", id, "Value", reward,
                                "_rewardDefinition._value");
                            break;
                        case GoldRewardDefinition:
                            TryAddOperation(operations, issues, row, "Reward", id, "Value", reward,
                                "_rewardDefinition._amount");
                            break;
                        case TowerTypeUpgradeRewardDefinition:
                            TryAddOperation(operations, issues, row, "Reward", id, "TargetLevel", reward,
                                "_rewardDefinition._targetLevel");
                            break;
                    }
                }
            }

            if (!data.TryGetSheet("Reward_Table.xlsx", "RewardSettings", out DataTableSheet settingsSheet))
                return;

            var settingPaths = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["CardCount"] = "_selectionSettings._cardCount",
                ["MinimumNewTowerCards"] = "_selectionSettings._minimumNewTowerCards",
                ["BronzeProbability"] = "_selectionSettings._bronzeProbability",
                ["SilverProbability"] = "_selectionSettings._silverProbability",
                ["GoldProbability"] = "_selectionSettings._goldProbability",
                ["PlatinumProbability"] = "_selectionSettings._platinumProbability"
            };

            foreach (DataTableRow row in settingsSheet.Rows)
            {
                string setting = row.GetValue("Setting");

                if (settingPaths.TryGetValue(setting, out string path))
                    TryAddOperation(operations, issues, row, "RewardSettings", setting, "Value", catalog, path);
            }
        }

        private static void BuildGameConfigOperations(
            DataTableSet data,
            GameStartData startData,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (startData.Towers == null || startData.Balance == null)
            {
                AddError(issues, "GameConfigApply", string.Empty, string.Empty, "Required catalog is missing.");
                return;
            }

            if (data.TryGetSheet("GameConfig_Table.xlsx", "GameSettings", out DataTableSheet gameSheet))
            {
                DataTableRow slots = gameSheet.Rows.FirstOrDefault(row => row.GetValue("Setting") == "InitialTowerSlotNumber");

                if (slots != null)
                    TryAddOperation(operations, issues, slots, "GameSettings", "InitialTowerSlotNumber", "Value",
                        startData.Towers, "_initialTowerSlotNumber");
            }

            if (data.TryGetSheet("GameConfig_Table.xlsx", "EconomySettings", out DataTableSheet economySheet))
            {
                foreach (DataTableRow row in economySheet.Rows)
                {
                    string setting = row.GetValue("Setting");

                    if (EconomyPropertyPaths.TryGetValue(setting, out string economyPath))
                    {
                        TryAddOperation(operations, issues, row, "EconomySettings", setting, "Value",
                            startData.Balance.Economy, economyPath);
                    }
                    else if (GemPropertyPaths.TryGetValue(setting, out string gemPath))
                    {
                        TryAddOperation(operations, issues, row, "EconomySettings", setting, "Value",
                            startData.Balance.FlyingGems, gemPath);
                    }
                }
            }

            if (!data.TryGetSheet("GameConfig_Table.xlsx", "PlayerExp", out DataTableSheet playerSheet))
                return;

            var serializedPlayer = new SerializedObject(startData.Balance.PlayerLevels);
            SerializedProperty experience = serializedPlayer.FindProperty("_requiredExperienceByLevel");

            foreach (DataTableRow row in playerSheet.Rows)
            {
                int level = ParseInt(row.GetValue("Level"));
                string id = level.ToString(CultureInfo.InvariantCulture);

                if (experience == null || !experience.isArray || level < 1 || level > experience.arraySize)
                {
                    AddError(issues, "PlayerExp", id, "RequiredExp",
                        "Existing SO level entry is missing; list structure will not be changed.");
                    continue;
                }

                TryAddOperation(operations, issues, row, "PlayerExp", id, "RequiredExp",
                    startData.Balance.PlayerLevels, $"_requiredExperienceByLevel.Array.data[{level - 1}]");

                string setting = row.GetValue("Setting");

                if (setting == "FallbackInitialRequirement")
                    TryAddOperation(operations, issues, row, "PlayerExp", setting, "Value",
                        startData.Balance.PlayerLevels, "_fallbackInitialRequirement");
                else if (setting == "RequirementIncreaseBeyondTable")
                    TryAddOperation(operations, issues, row, "PlayerExp", setting, "Value",
                        startData.Balance.PlayerLevels, "_requirementIncreaseBeyondTable");
            }
        }

        private static void BuildGemOperations(
            DataTableSet data,
            GameStartData startData,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            FlyingGemSettings settings = startData.Balance?.FlyingGems;

            if (settings == null)
            {
                AddError(issues, "GemApply", string.Empty, string.Empty, "FlyingGemSettings is missing.");
                return;
            }

            if (!data.TryGetSheet("Gem_Table.xlsx", "GemSettings", out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string setting = row.GetValue("Setting");

                if (GemPropertyPaths.TryGetValue(setting, out string path))
                    TryAddOperation(operations, issues, row, "GemSettings", setting, "Value", settings, path);
            }
        }

        private static void TryAddOperation(
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues,
            DataTableRow row,
            string table,
            string id,
            string propertyName,
            UnityEngine.Object target,
            string propertyPath,
            string blankValue = null)
        {
            DataTableCell cell = row.GetCell(propertyName);

            if (cell == null || target == null)
                return;

            string rawValue = cell.IsBlank ? blankValue : cell.RawValue;

            if (string.IsNullOrWhiteSpace(rawValue))
                return;

            var serializedObject = new SerializedObject(target);
            serializedObject.Update();
            SerializedProperty property = serializedObject.FindProperty(propertyPath);

            if (property == null)
            {
                AddError(issues, table, id, propertyName, $"Serialized property is missing: {propertyPath}");
                return;
            }

            if (!Core9SerializedApplyOperation.TryCreate(
                    table,
                    id,
                    propertyName,
                    target,
                    propertyPath,
                    property,
                    rawValue,
                    out Core9SerializedApplyOperation operation,
                    out string error))
            {
                AddError(issues, table, id, propertyName, error);
                return;
            }

            if (operation != null)
                operations.Add(operation);
        }

        private static void VerifyOperationPreconditions(IReadOnlyList<Core9SerializedApplyOperation> operations)
        {
            foreach (Core9SerializedApplyOperation operation in operations)
            {
                var serializedObject = new SerializedObject(operation.Target);
                serializedObject.Update();
                SerializedProperty property = serializedObject.FindProperty(operation.PropertyPath);

                if (property == null)
                    throw new InvalidOperationException($"Serialized property is missing: {operation.PropertyPath}");

                string current = Core9SerializedApplyOperation.GetValue(property);

                if (!Core9DataTableDiffEngine.ValuesEqual(current, operation.CurrentValue))
                {
                    throw new InvalidOperationException(
                        $"SO changed before Apply: {operation.Table}/{operation.DataId}/{operation.PropertyName}.");
                }
            }
        }

        private static bool IsSelectedSupportedEntry(
            IReadOnlyCollection<Core9ApplyTable> selection,
            DataTableDiffEntry entry) =>
            selection.Any(table => TableNames[table].Contains(entry.Table) && IsSupportedEntry(table, entry));

        private static bool IsSupportedEntry(Core9ApplyTable table, DataTableDiffEntry entry)
        {
            return table switch
            {
                Core9ApplyTable.Tower => Core9TowerTableApplyService.IsSupportedEntry(entry),
                Core9ApplyTable.Enemy => entry.Table == "Enemy"
                    ? EnemyPropertyPaths.ContainsKey(entry.PropertyName)
                    : entry.Table == "EnemySpecialStats" && entry.PropertyName == "Value" &&
                      !entry.DataId.EndsWith("/ChildEnemyId", StringComparison.Ordinal),
                Core9ApplyTable.Core => entry.Table == "CoreGoldUpgrade"
                    ? GoldUpgradePropertyPaths.ContainsKey(entry.PropertyName)
                    : entry.Table == "CoreSlotEffect" && entry.PropertyName is "MaxStackCount" or "Value" or
                        "MaxTotalValue" or "FlatHealing" or "MaxHpPercentHealing" or "Interval",
                Core9ApplyTable.Wave => entry.Table switch
                {
                    "WaveEnemies" => entry.PropertyName is "EnemyType" or "FirstWave" or
                        "FirstWaveMinimumCount" or "MaximumCount",
                    "WaveRules" => entry.PropertyName is "FirstWave" or "LastWave" or "MinimumCount",
                    "WavePatterns" => entry.PropertyName is "SelectionWeight" or "RequiresEnemy" or
                        "RequiredEnemyType" or "NormalWeight" or "RangedWeight" or "TankWeight" or
                        "SplitWeight" or "HealerWeight",
                    "WaveSettings" => entry.PropertyName == "Value",
                    _ => false
                },
                Core9ApplyTable.Reward => entry.Table == "RewardSettings" && entry.PropertyName == "Value" ||
                    entry.Table == "Reward" && entry.PropertyName is "RewardName" or "Category" or "Rarity" or
                        "SelectionWeight" or "Value" or "TargetLevel",
                Core9ApplyTable.GameConfig => entry.Table switch
                {
                    "GameSettings" => entry.DataId == "InitialTowerSlotNumber" && entry.PropertyName == "Value",
                    "EconomySettings" => entry.PropertyName == "Value" &&
                        (EconomyPropertyPaths.ContainsKey(entry.DataId) || GemPropertyPaths.ContainsKey(entry.DataId)),
                    "PlayerExp" => entry.PropertyName is "RequiredExp" or "Value",
                    _ => false
                },
                Core9ApplyTable.Gem => entry.Table == "GemSettings" && entry.PropertyName == "Value",
                _ => false
            };
        }

        private static void AddUnsupportedChangeWarnings(
            DataTableReport report,
            IReadOnlyCollection<Core9ApplyTable> selection,
            List<DataTableIssue> issues)
        {
            foreach (DataTableDiffEntry entry in report.Entries.Where(entry => entry.Changed))
            {
                Core9ApplyTable? owner = selection.Cast<Core9ApplyTable?>().FirstOrDefault(table =>
                    table.HasValue && TableNames[table.Value].Contains(entry.Table));

                if (!owner.HasValue || IsSupportedEntry(owner.Value, entry))
                    continue;

                issues.Add(new DataTableIssue(
                    DataTableIssueSeverity.Warning,
                    entry.Table,
                    entry.DataId,
                    entry.PropertyName,
                    "Changed Excel value is identity-, type-, structure-, or reference-bearing and is not supported by Apply."));
            }
        }

        private static string CreateFingerprint(
            DataTableSet data,
            GameStartData startData,
            DataTableReport report,
            IReadOnlyCollection<Core9ApplyTable> selection,
            Core9DataTableAssetContext assetContext)
        {
            var builder = new StringBuilder();

            foreach (Core9ApplyTable table in selection.OrderBy(value => value))
            {
                string workbookName = WorkbookNames[table];

                if (!data.TryGetWorkbook(workbookName, out DataTableWorkbook workbook))
                    continue;

                builder.Append("Workbook|").Append(workbook.FileName).Append('\n');

                if (File.Exists(workbook.FullPath))
                    builder.Append("FileHash|").Append(HashBytes(File.ReadAllBytes(workbook.FullPath))).Append('\n');

                foreach (DataTableSheet sheet in workbook.Sheets.Values.OrderBy(value => value.Name, StringComparer.Ordinal))
                {
                    builder.Append("Sheet|").Append(sheet.Name).Append('\n');

                    foreach (DataTableRow row in sheet.Rows.OrderBy(value => value.RowNumber))
                    {
                        builder.Append("Row|").Append(row.RowNumber).Append('|');

                        foreach (string header in sheet.Headers)
                        {
                            DataTableCell cell = row.GetCell(header);
                            builder.Append(header).Append('=')
                                .Append(cell?.RawValue ?? string.Empty).Append('~')
                                .Append(cell?.Formula ?? string.Empty).Append(';');
                        }

                        builder.Append('\n');
                    }
                }
            }

            foreach (DataTableDiffEntry entry in report.Entries
                         .Where(entry => selection.Any(table => TableNames[table].Contains(entry.Table)))
                         .OrderBy(entry => entry.Table, StringComparer.Ordinal)
                         .ThenBy(entry => entry.DataId, StringComparer.Ordinal)
                         .ThenBy(entry => entry.PropertyName, StringComparer.Ordinal))
            {
                builder.Append("Diff|").Append(entry.Table).Append('|').Append(entry.DataId).Append('|')
                    .Append(entry.PropertyName).Append('|').Append(entry.CurrentValue).Append('|')
                    .Append(entry.ExcelValue).Append('\n');
            }

            foreach (UnityEngine.Object target in GetFingerprintTargets(startData, selection, assetContext))
            {
                string path = AssetDatabase.GetAssetPath(target);
                builder.Append("Object|").Append(path).Append('|').Append(target.GetType().FullName).Append('|')
                    .Append(EditorJsonUtility.ToJson(target, false)).Append('\n');
            }

            return HashBytes(Encoding.UTF8.GetBytes(builder.ToString()));
        }

        private static IEnumerable<UnityEngine.Object> GetFingerprintTargets(
            GameStartData startData,
            IReadOnlyCollection<Core9ApplyTable> selection,
            Core9DataTableAssetContext assetContext)
        {
            if (startData == null)
                return Array.Empty<UnityEngine.Object>();

            var targets = new List<UnityEngine.Object> { startData };

            if (selection.Contains(Core9ApplyTable.Tower) && startData.Towers != null)
            {
                targets.Add(startData.Towers);
                targets.AddRange(startData.Towers.TowerParts.Where(value => value != null));
                targets.AddRange(startData.Towers.TowerTypeUpgrades.Where(value => value != null));
                targets.AddRange(startData.Towers.TowerGoldUpgrades.Where(value => value != null));

                if (startData.Towers.PersistentUpgrades != null)
                    targets.Add(startData.Towers.PersistentUpgrades);
            }

            if (selection.Contains(Core9ApplyTable.Enemy) && startData.Enemies != null)
            {
                targets.Add(startData.Enemies);
                targets.AddRange(startData.Enemies.Entries.Where(value => value?.Config != null).Select(value => value.Config));
            }

            if (selection.Contains(Core9ApplyTable.Core))
            {
                if (startData.Towers != null)
                {
                    targets.Add(startData.Towers);
                    targets.AddRange(startData.Towers.CoreGoldUpgrades.Where(value => value != null));
                }

                targets.AddRange((assetContext?.SlotEffects ?? LoadSlotEffects(null)).Values);
            }

            if (selection.Contains(Core9ApplyTable.Wave) && startData.Balance?.WaveGeneration != null)
                targets.Add(startData.Balance.WaveGeneration);

            if (selection.Contains(Core9ApplyTable.Reward) && startData.Rewards != null)
            {
                targets.Add(startData.Rewards);
                targets.AddRange(startData.Rewards.Rewards.Where(value => value != null));
            }

            if (selection.Contains(Core9ApplyTable.GameConfig))
            {
                AddIfNotNull(targets, startData.Towers);
                AddIfNotNull(targets, startData.Balance?.Economy);
                AddIfNotNull(targets, startData.Balance?.PlayerLevels);
                AddIfNotNull(targets, startData.Balance?.FlyingGems);
            }

            if (selection.Contains(Core9ApplyTable.Gem))
                AddIfNotNull(targets, startData.Balance?.FlyingGems);

            return targets
                .Where(target => target != null)
                .Distinct()
                .OrderBy(target => AssetDatabase.GetAssetPath(target), StringComparer.Ordinal)
                .ThenBy(target => target.name, StringComparer.Ordinal);
        }

        private static Dictionary<string, CoreSlotEffectDefinition> LoadSlotEffects(List<DataTableIssue> issues)
        {
            var result = new Dictionary<string, CoreSlotEffectDefinition>(StringComparer.Ordinal);

            foreach (string guid in AssetDatabase.FindAssets(string.Empty,
                         new[] { "Assets/Script/Core/Enhancement" }))
            {
                CoreSlotEffectDefinition effect = AssetDatabase.LoadAssetAtPath<CoreSlotEffectDefinition>(
                    AssetDatabase.GUIDToAssetPath(guid));

                if (effect == null || string.IsNullOrWhiteSpace(effect.SlotEffectId))
                    continue;

                if (!result.TryAdd(effect.SlotEffectId, effect) && issues != null)
                    AddError(issues, "CoreSlotEffect", effect.SlotEffectId, "SlotEffectId", "Duplicate Unity SlotEffectId.");
            }

            return result;
        }

        private static int FindWaveWeightIndex(WavePatternDefinition pattern, WaveEnemyType enemyType)
        {
            for (int i = 0; i < pattern.EnemyWeights.Count; i++)
            {
                if (pattern.EnemyWeights[i].EnemyType == enemyType)
                    return i;
            }

            return -1;
        }

        private static Core9ApplyTable[] NormalizeSelection(Core9ApplyTable[] tables)
        {
            Core9ApplyTable[] selection = tables == null || tables.Length == 0 ? AllTables : tables;
            return selection.Distinct().OrderBy(value => value).ToArray();
        }

        private static HashSet<string> Set(params string[] values) =>
            new(values, StringComparer.Ordinal);

        private static void AddIfNotNull(List<UnityEngine.Object> targets, UnityEngine.Object target)
        {
            if (target != null)
                targets.Add(target);
        }

        private static string HashBytes(byte[] bytes)
        {
            using SHA256 sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
        }

        private static int ParseInt(string value) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

        private static DataTableApplyResult Blocked(string message) => new(false, true, message);

        private static DataTableApplyResult Failed(string message, Exception exception)
        {
            var result = new DataTableApplyResult(false, false, message);
            result.Issues.Add(new DataTableIssue(
                DataTableIssueSeverity.Error,
                "Apply",
                string.Empty,
                string.Empty,
                exception.ToString()));
            return result;
        }

        private static void AddError(
            List<DataTableIssue> issues,
            string table,
            string id,
            string property,
            string message) =>
            issues.Add(new DataTableIssue(DataTableIssueSeverity.Error, table, id, property, message));
    }
}
