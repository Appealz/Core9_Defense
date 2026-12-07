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
    public sealed class TowerTableApplyPreview
    {
        internal TowerTableApplyPreview(DataTableReport report, string fingerprint)
        {
            Report = report;
            Fingerprint = fingerprint ?? string.Empty;
        }

        public DataTableReport Report { get; }
        internal string Fingerprint { get; }
    }

    public sealed class TowerTableApplyResult
    {
        internal TowerTableApplyResult(bool succeeded, bool blocked, string message)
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

    public static class Core9TowerTableApplyService
    {
        internal static readonly HashSet<string> TowerTableNames = new(StringComparer.Ordinal)
        {
            "Tower",
            "TowerSpecialStats",
            "TowerTypeUpgrade",
            "TowerGoldUpgrade",
            "PersistentUpgrade",
            "PersistentUpgradeSettings"
        };

        private static readonly IReadOnlyDictionary<string, string> TowerPropertyPaths =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["MaxHp"] = "_maxHp",
                ["AttackDamage"] = "_attackDamage",
                ["AttackRange"] = "_attackRange",
                ["AttackRate"] = "_attackRate",
                ["CriticalChance"] = "_criticalChance",
                ["CriticalDamageMultiplier"] = "_criticalDamageMultiplier",
                ["CriticalChanceCap"] = "_criticalChanceCap",
                ["MinimumAttackInterval"] = "_minimumAttackInterval"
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

        private static readonly IReadOnlyDictionary<string, string> PersistentUpgradePropertyPaths =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FlatPerLevel"] = "_flatAmountPerLevel",
                ["RatePerLevel"] = "_rateAmountPerLevel",
                ["FlatBaseCost"] = "_flatBaseCost",
                ["FlatCostPerLevel"] = "_flatCostPerLevel",
                ["RateBaseCost"] = "_rateBaseCost",
                ["RateCostPerLevel"] = "_rateCostPerLevel",
                ["RateUnlockFlatLevel"] = "_rateUnlockFlatLevel",
                ["FlatMaxLevel"] = "_flatMaxLevel",
                ["FlatPrerequisite"] = "_flatPrerequisite",
                ["FlatPrerequisiteLevel"] = "_flatPrerequisiteLevel"
            };

        public static TowerTableApplyPreview CreateProjectPreview()
        {
            try
            {
                DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
                GameStartData startData = AssetDatabase.LoadAssetAtPath<GameStartData>(
                    Core9DataTableDiffEngine.GameStartDataPath);
                return CreatePreview(data, startData);
            }
            catch (Exception exception)
            {
                var report = new DataTableReport();
                report.Issues.Add(new DataTableIssue(
                    DataTableIssueSeverity.Error,
                    "TowerApply",
                    string.Empty,
                    string.Empty,
                    exception.ToString()));
                return new TowerTableApplyPreview(report, string.Empty);
            }
        }

        public static TowerTableApplyPreview CreatePreview(DataTableSet data, GameStartData startData)
        {
            DataTableReport report = Core9DataTableService.PreviewDiff(data, startData);
            string fingerprint = report.HasErrors ? string.Empty : CreateFingerprint(data, startData, report);
            return new TowerTableApplyPreview(report, fingerprint);
        }

        public static TowerTableApplyResult ApplyProject(TowerTableApplyPreview expectedPreview)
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
                return Failed("Tower table Apply could not start.", exception);
            }
        }

        public static TowerTableApplyResult Apply(
            TowerTableApplyPreview expectedPreview,
            DataTableSet currentData,
            GameStartData startData,
            bool persistAssets,
            Action<int> afterOperation = null)
        {
            if (expectedPreview == null || string.IsNullOrWhiteSpace(expectedPreview.Fingerprint))
                return Blocked("Run Preview Diff successfully before Apply.");
            if (expectedPreview.Report.HasErrors)
                return Blocked("Apply is blocked because the preview contains validation errors.");

            TowerTableApplyPreview currentPreview = CreatePreview(currentData, startData);

            if (currentPreview.Report.HasErrors)
            {
                TowerTableApplyResult invalid = Blocked("Apply is blocked because validation now reports errors.");
                invalid.Issues.AddRange(currentPreview.Report.Issues);
                return invalid;
            }

            if (!string.Equals(expectedPreview.Fingerprint, currentPreview.Fingerprint, StringComparison.Ordinal))
                return Blocked("Excel or Unity SO state changed after Preview Diff. Refresh Preview before Apply.");

            var planIssues = new List<DataTableIssue>();
            List<Core9SerializedApplyOperation> operations = BuildOperations(currentData, startData, planIssues);

            if (planIssues.Any(issue => issue.Severity == DataTableIssueSeverity.Error))
            {
                TowerTableApplyResult invalidPlan = Blocked("Tower Apply plan contains errors.");
                invalidPlan.Issues.AddRange(planIssues);
                return invalidPlan;
            }

            TowerTableApplyResult result = new(true, false,
                operations.Count == 0 ? "Tower Table is already up to date." : "Tower Table Apply completed.");
            result.Issues.AddRange(planIssues);
            AddUnsupportedChangeWarnings(currentPreview.Report, result.Issues);

            if (operations.Count == 0)
                return result;

            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply Core9 Tower Table");
            UnityEngine.Object[] targets = operations.Select(operation => operation.Target).Distinct().ToArray();
            Undo.RegisterCompleteObjectUndo(targets, "Apply Core9 Tower Table");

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

                DataTableReport postApplyReport = Core9DataTableService.PreviewDiff(currentData, startData);
                DataTableDiffEntry remaining = postApplyReport.Entries.FirstOrDefault(entry =>
                    entry.Changed && IsSupportedEntry(entry));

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

                return Failed("Tower Table Apply failed and all in-memory changes were reverted.", exception);
            }
        }

        internal static List<Core9SerializedApplyOperation> BuildOperations(
            DataTableSet data,
            GameStartData startData,
            List<DataTableIssue> issues)
        {
            var operations = new List<Core9SerializedApplyOperation>();

            if (startData == null || startData.Towers == null)
            {
                AddError(issues, "TowerApply", string.Empty, string.Empty, "GameStartData or TowerCatalog is missing.");
                return operations;
            }

            Dictionary<string, TowerPartData> towers = startData.Towers.TowerParts
                .Where(tower => tower != null)
                .ToDictionary(tower => Core9DataId.ToTowerId(tower.TowerType), StringComparer.Ordinal);
            Dictionary<TowerType, TowerTypeUpgradeData> typeUpgrades = startData.Towers.TowerTypeUpgrades
                .Where(upgrade => upgrade != null)
                .ToDictionary(upgrade => upgrade.TowerType);

            BuildTowerOperations(data, towers, operations, issues);
            BuildTowerSpecialOperations(data, towers, operations, issues);
            BuildTowerTypeUpgradeOperations(data, typeUpgrades, operations, issues);
            BuildGoldUpgradeOperations(data, startData.Towers.TowerGoldUpgrades, operations, issues);
            BuildPersistentUpgradeOperations(data, startData.Towers.PersistentUpgrades, operations, issues);
            BuildPersistentUpgradeSettingsOperations(data, startData.Towers.PersistentUpgrades, operations, issues);
            return operations;
        }

        private static void BuildTowerOperations(
            DataTableSet data,
            IReadOnlyDictionary<string, TowerPartData> towers,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", "Tower", out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string id = row.GetValue("TowerId");

                if (!towers.TryGetValue(id, out TowerPartData tower))
                    continue;

                foreach (KeyValuePair<string, string> mapping in TowerPropertyPaths)
                    TryAddOperation(operations, issues, row, "Tower", id, mapping.Key, tower, mapping.Value);
            }
        }

        private static void BuildTowerSpecialOperations(
            DataTableSet data,
            IReadOnlyDictionary<string, TowerPartData> towers,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", "TowerSpecialStats", out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string ownerId = row.GetValue("OwnerId");
                string definitionType = row.GetValue("DefinitionType");
                string parameter = row.GetValue("Parameter");
                string id = ownerId + "/" + definitionType + "/" + parameter;

                if (!towers.TryGetValue(ownerId, out TowerPartData tower))
                    continue;

                string root;

                if (tower.AttackDefinition != null && tower.AttackDefinition.GetType().Name == definitionType)
                    root = "_attackDefinition";
                else if (tower.FireModeDefinition != null && tower.FireModeDefinition.GetType().Name == definitionType)
                    root = "_fireModeDefinition";
                else
                    continue;

                string fieldName = "_" + char.ToLowerInvariant(parameter[0]) + parameter.Substring(1);
                TryAddOperation(operations, issues, row, "TowerSpecialStats", id, "Value", tower, root + "." + fieldName);
            }
        }

        private static void BuildTowerTypeUpgradeOperations(
            DataTableSet data,
            IReadOnlyDictionary<TowerType, TowerTypeUpgradeData> upgrades,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", "TowerTypeUpgrade", out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string towerId = row.GetValue("TowerId");
                int level = ParseInt(row.GetValue("Level"));
                int effectIndex = ParseInt(row.GetValue("EffectIndex"));
                string group = row.GetValue("EffectGroup");
                string id = towerId + "/" + level + "/" + group + "/" + effectIndex;

                if (!Core9DataId.TryParseTowerId(towerId, out TowerType towerType) ||
                    !upgrades.TryGetValue(towerType, out TowerTypeUpgradeData upgrade))
                {
                    continue;
                }

                int levelIndex = FindLevelIndex(upgrade, level);

                if (levelIndex < 0)
                    continue;

                string groupField = group switch
                {
                    "StatUpgrades" => "_statUpgrades",
                    "UniqueUpgrades" => "_uniqueUpgrades",
                    _ => null
                };

                if (groupField == null)
                    continue;

                string path = $"_levels.Array.data[{levelIndex}].{groupField}.Array.data[{effectIndex}]._value";
                TryAddOperation(operations, issues, row, "TowerTypeUpgrade", id, "Value", upgrade, path);
            }
        }

        private static void BuildGoldUpgradeOperations(
            DataTableSet data,
            IReadOnlyList<TowerGoldUpgradeData> source,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (!data.TryGetSheet("Tower_Table.xlsx", "TowerGoldUpgrade", out DataTableSheet sheet))
                return;

            Dictionary<string, TowerGoldUpgradeData> upgrades = source
                .Where(upgrade => upgrade != null)
                .ToDictionary(upgrade => upgrade.UpgradeId, StringComparer.Ordinal);

            foreach (DataTableRow row in sheet.Rows)
            {
                string id = row.GetValue("UpgradeId");

                if (!upgrades.TryGetValue(id, out TowerGoldUpgradeData upgrade))
                    continue;

                foreach (KeyValuePair<string, string> mapping in GoldUpgradePropertyPaths)
                    TryAddOperation(operations, issues, row, "TowerGoldUpgrade", id, mapping.Key, upgrade, mapping.Value);
            }
        }

        private static void BuildPersistentUpgradeOperations(
            DataTableSet data,
            PersistentUpgradeCatalog catalog,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            if (catalog == null ||
                !data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgrade", out DataTableSheet sheet))
            {
                return;
            }

            for (int rowIndex = 0; rowIndex < sheet.Rows.Count; rowIndex++)
            {
                DataTableRow row = sheet.Rows[rowIndex];
                string id = row.GetValue("StatType");
                int definitionIndex = -1;

                for (int i = 0; i < catalog.Definitions.Count; i++)
                {
                    if (catalog.Definitions[i] != null && catalog.Definitions[i].StatType.ToString() == id)
                    {
                        definitionIndex = i;
                        break;
                    }
                }

                if (definitionIndex < 0)
                    continue;

                foreach (KeyValuePair<string, string> mapping in PersistentUpgradePropertyPaths)
                {
                    string path = $"_definitions.Array.data[{definitionIndex}].{mapping.Value}";
                    TryAddOperation(operations, issues, row, "PersistentUpgrade", id, mapping.Key, catalog, path);
                }
            }
        }

        private static void BuildPersistentUpgradeSettingsOperations(
            DataTableSet data,
            PersistentUpgradeCatalog catalog,
            List<Core9SerializedApplyOperation> operations,
            List<DataTableIssue> issues)
        {
            const string table = "PersistentUpgradeSettings";
            if (catalog == null || !data.TryGetSheet("Tower_Table.xlsx", table, out DataTableSheet sheet))
                return;

            foreach (DataTableRow row in sheet.Rows)
            {
                string setting = row.GetValue("Setting");
                if (setting == nameof(PersistentUpgradeCatalog.CoreCostMultiplier))
                    TryAddOperation(operations, issues, row, table, setting, "Value", catalog, "_coreCostMultiplier");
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
            string propertyPath)
        {
            DataTableCell cell = row.GetCell(propertyName);

            if (cell == null)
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
                    cell.RawValue,
                    out Core9SerializedApplyOperation operation,
                    out string error))
            {
                AddError(issues, table, id, propertyName, error);
                return;
            }

            if (operation != null)
                operations.Add(operation);
        }

        internal static void VerifyOperationPreconditions(IReadOnlyList<Core9SerializedApplyOperation> operations)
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

        private static void AddUnsupportedChangeWarnings(
            DataTableReport report,
            List<DataTableIssue> issues)
        {
            foreach (DataTableDiffEntry entry in report.Entries.Where(entry =>
                         entry.Changed && TowerTableNames.Contains(entry.Table) && !IsSupportedEntry(entry)))
            {
                issues.Add(new DataTableIssue(
                    DataTableIssueSeverity.Warning,
                    entry.Table,
                    entry.DataId,
                    entry.PropertyName,
                    "Changed Excel value is structural or reference-bearing and is not supported by Tower Apply."));
            }
        }

        internal static bool IsSupportedEntry(DataTableDiffEntry entry)
        {
            return entry.Table switch
            {
                "Tower" => TowerPropertyPaths.ContainsKey(entry.PropertyName),
                "TowerSpecialStats" => entry.PropertyName == "Value",
                "TowerTypeUpgrade" => entry.PropertyName == "Value",
                "TowerGoldUpgrade" => GoldUpgradePropertyPaths.ContainsKey(entry.PropertyName),
                "PersistentUpgrade" => PersistentUpgradePropertyPaths.ContainsKey(entry.PropertyName),
                "PersistentUpgradeSettings" => entry.PropertyName == "Value",
                _ => false
            };
        }

        private static string CreateFingerprint(
            DataTableSet data,
            GameStartData startData,
            DataTableReport report)
        {
            var builder = new StringBuilder();

            if (data.TryGetWorkbook("Tower_Table.xlsx", out DataTableWorkbook workbook))
            {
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
                         .Where(entry => TowerTableNames.Contains(entry.Table))
                         .OrderBy(entry => entry.Table, StringComparer.Ordinal)
                         .ThenBy(entry => entry.DataId, StringComparer.Ordinal)
                         .ThenBy(entry => entry.PropertyName, StringComparer.Ordinal))
            {
                builder.Append("Diff|").Append(entry.Table).Append('|').Append(entry.DataId).Append('|')
                    .Append(entry.PropertyName).Append('|').Append(entry.CurrentValue).Append('|')
                    .Append(entry.ExcelValue).Append('\n');
            }

            foreach (UnityEngine.Object target in GetFingerprintTargets(startData))
            {
                string path = AssetDatabase.GetAssetPath(target);
                builder.Append("Object|").Append(path).Append('|').Append(target.GetType().FullName).Append('|')
                    .Append(EditorJsonUtility.ToJson(target, false)).Append('\n');
            }

            return HashBytes(Encoding.UTF8.GetBytes(builder.ToString()));
        }

        private static IEnumerable<UnityEngine.Object> GetFingerprintTargets(GameStartData startData)
        {
            if (startData == null || startData.Towers == null)
                return Array.Empty<UnityEngine.Object>();

            var targets = new List<UnityEngine.Object> { startData, startData.Towers };
            targets.AddRange(startData.Towers.TowerParts.Where(value => value != null));
            targets.AddRange(startData.Towers.TowerTypeUpgrades.Where(value => value != null));
            targets.AddRange(startData.Towers.TowerGoldUpgrades.Where(value => value != null));

            if (startData.Towers.PersistentUpgrades != null)
                targets.Add(startData.Towers.PersistentUpgrades);

            return targets
                .Distinct()
                .OrderBy(target => AssetDatabase.GetAssetPath(target), StringComparer.Ordinal)
                .ThenBy(target => target.name, StringComparer.Ordinal);
        }

        private static int FindLevelIndex(TowerTypeUpgradeData upgrade, int level)
        {
            var serializedObject = new SerializedObject(upgrade);
            SerializedProperty levels = serializedObject.FindProperty("_levels");

            if (levels == null || !levels.isArray)
                return -1;

            for (int i = 0; i < levels.arraySize; i++)
            {
                SerializedProperty levelProperty = levels.GetArrayElementAtIndex(i).FindPropertyRelative("_level");

                if (levelProperty != null && levelProperty.intValue == level)
                    return i;
            }

            return -1;
        }

        private static string HashBytes(byte[] bytes)
        {
            using SHA256 sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
        }

        private static int ParseInt(string value) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

        private static TowerTableApplyResult Blocked(string message) => new(false, true, message);

        private static TowerTableApplyResult Failed(string message, Exception exception)
        {
            var result = new TowerTableApplyResult(false, false, message);
            result.Issues.Add(new DataTableIssue(
                DataTableIssueSeverity.Error,
                "TowerApply",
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
