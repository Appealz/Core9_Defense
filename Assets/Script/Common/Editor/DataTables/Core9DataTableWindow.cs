using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Core9.DataTables.Editor
{
    public sealed class Core9DataTableWindow : EditorWindow
    {
        private DataTableReport _report;
        private DataTableApplyPreview _applyPreview;
        private DataTableApplyPreview _allApplyPreview;
        private DataTableApplyResult _applyResult;
        private Core9ApplyTable _selectedApplyTable = Core9ApplyTable.Tower;
        private Vector2 _diffScroll;
        private Vector2 _issueScroll;
        private Vector2 _applyScroll;
        private string _filter = string.Empty;
        private bool _showOnlyChanges;
        private int _selectedTab;

        [MenuItem("Tools/Core9/Data Tables/Validate")]
        public static void ValidateFromMenu()
        {
            DataTableReport report = Core9DataTableService.ValidateProjectDataTables();
            LogReport("Validate", report);
            EditorUtility.DisplayDialog(
                "Core9 Data Tables - Validate",
                $"Errors: {report.ErrorCount}\nWarnings: {report.WarningCount}",
                "OK");
        }

        [MenuItem("Tools/Core9/Data Tables/Preview Diff")]
        public static void PreviewFromMenu()
        {
            Core9DataTableWindow window = GetWindow<Core9DataTableWindow>("Core9 Data Tables");
            window.minSize = new Vector2(1000f, 420f);
            window.Refresh();
            window.Show();
        }

        [MenuItem("Tools/Core9/Data Tables/Apply Tower Table")]
        public static void ApplyTowerTableFromMenu()
        {
            OpenApply(Core9ApplyTable.Tower);
        }

        [MenuItem("Tools/Core9/Data Tables/Apply Enemy Table")]
        public static void ApplyEnemyTableFromMenu() => OpenApply(Core9ApplyTable.Enemy);

        [MenuItem("Tools/Core9/Data Tables/Apply Core Table")]
        public static void ApplyCoreTableFromMenu() => OpenApply(Core9ApplyTable.Core);

        [MenuItem("Tools/Core9/Data Tables/Apply Wave Table")]
        public static void ApplyWaveTableFromMenu() => OpenApply(Core9ApplyTable.Wave);

        [MenuItem("Tools/Core9/Data Tables/Apply Reward Table")]
        public static void ApplyRewardTableFromMenu() => OpenApply(Core9ApplyTable.Reward);

        [MenuItem("Tools/Core9/Data Tables/Apply GameConfig Table")]
        public static void ApplyGameConfigTableFromMenu() => OpenApply(Core9ApplyTable.GameConfig);

        [MenuItem("Tools/Core9/Data Tables/Apply Gem Table")]
        public static void ApplyGemTableFromMenu() => OpenApply(Core9ApplyTable.Gem);

        [MenuItem("Tools/Core9/Data Tables/Apply All Tables")]
        public static void ApplyAllTablesFromMenu()
        {
            Core9DataTableWindow window = GetWindow<Core9DataTableWindow>("Core9 Data Tables");
            window.minSize = new Vector2(1000f, 420f);
            window.Refresh();
            window.Show();
            EditorUtility.DisplayDialog(
                "Core9 Data Tables Apply",
                "A fresh full Preview Diff was created. Review every table, then click Apply All Tables in this window.",
                "OK");
        }

        private static void OpenApply(Core9ApplyTable table)
        {
            Core9DataTableWindow window = GetWindow<Core9DataTableWindow>("Core9 Data Tables");
            window.minSize = new Vector2(1000f, 420f);
            window._selectedApplyTable = table;
            window.Refresh();
            window.Show();
            EditorUtility.DisplayDialog(
                $"Core9 {table} Table Apply",
                $"A fresh Preview Diff was created. Review the changes, then click Apply {table} in this window.",
                "OK");
        }

        private void OnEnable()
        {
            if (_report == null)
                Refresh();
        }

        private void OnGUI()
        {
            DrawToolbar();

            if (_report == null)
            {
                EditorGUILayout.HelpBox("No report is available.", MessageType.Info);
                return;
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(
                $"Errors {_report.ErrorCount}   Warnings {_report.WarningCount}   Changed {_report.ChangedCount}   Compared {_report.Entries.Count}",
                EditorStyles.boldLabel);

            _selectedTab = GUILayout.Toolbar(_selectedTab, new[]
            {
                $"Diff ({_report.Entries.Count})",
                $"Errors / Warnings ({_report.Issues.Count})",
                $"Last Apply ({_applyResult?.ChangedCount ?? 0})"
            });

            if (_selectedTab == 0)
                DrawDiff();
            else if (_selectedTab == 1)
                DrawIssues();
            else
                DrawApplyResult();
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                    Refresh();

                EditorGUI.BeginChangeCheck();
                _selectedApplyTable = (Core9ApplyTable)EditorGUILayout.EnumPopup(
                    _selectedApplyTable,
                    EditorStyles.toolbarPopup,
                    GUILayout.Width(95f));

                if (EditorGUI.EndChangeCheck())
                    Refresh();

                using (new EditorGUI.DisabledScope(_applyPreview == null || _report == null || _report.HasErrors))
                {
                    if (GUILayout.Button($"Apply {_selectedApplyTable}", EditorStyles.toolbarButton, GUILayout.Width(105f)))
                        ApplySelectedTable();
                }

                using (new EditorGUI.DisabledScope(_allApplyPreview == null || _report == null || _report.HasErrors))
                {
                    if (GUILayout.Button("Apply All Tables", EditorStyles.toolbarButton, GUILayout.Width(105f)))
                        ApplyAllTables();
                }

                _showOnlyChanges = GUILayout.Toggle(
                    _showOnlyChanges,
                    "Changes only",
                    EditorStyles.toolbarButton,
                    GUILayout.Width(100f));
                GUILayout.Space(8f);
                GUILayout.Label("Filter", GUILayout.Width(35f));
                _filter = GUILayout.TextField(_filter ?? string.Empty, EditorStyles.toolbarSearchField);
            }
        }

        private void DrawDiff()
        {
            DrawDiffHeader();
            _diffScroll = EditorGUILayout.BeginScrollView(_diffScroll);

            foreach (DataTableDiffEntry entry in _report.Entries.Where(MatchesDiffFilter))
            {
                Color previousColor = GUI.backgroundColor;

                if (entry.Changed)
                    GUI.backgroundColor = new Color(1f, 0.75f, 0.45f);

                using (new EditorGUILayout.HorizontalScope("box"))
                {
                    GUILayout.Label(entry.Table, GUILayout.Width(140f));
                    GUILayout.Label(entry.DataId, GUILayout.Width(210f));
                    GUILayout.Label(entry.PropertyName, GUILayout.Width(150f));
                    GUILayout.Label(entry.CurrentValue, GUILayout.Width(180f));
                    GUILayout.Label(entry.ExcelValue, GUILayout.Width(180f));
                    GUILayout.Label(entry.Changed ? "Changed" : "Same", GUILayout.Width(65f));
                    GUILayout.Label(entry.Message, GUILayout.ExpandWidth(true));
                }

                GUI.backgroundColor = previousColor;
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawDiffHeader()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Table", EditorStyles.boldLabel, GUILayout.Width(140f));
                GUILayout.Label("Data ID", EditorStyles.boldLabel, GUILayout.Width(210f));
                GUILayout.Label("Property", EditorStyles.boldLabel, GUILayout.Width(150f));
                GUILayout.Label("Current SO", EditorStyles.boldLabel, GUILayout.Width(180f));
                GUILayout.Label("Excel", EditorStyles.boldLabel, GUILayout.Width(180f));
                GUILayout.Label("Status", EditorStyles.boldLabel, GUILayout.Width(65f));
                GUILayout.Label("Error / Warning", EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
            }
        }

        private void DrawIssues()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Severity", EditorStyles.boldLabel, GUILayout.Width(70f));
                GUILayout.Label("Table", EditorStyles.boldLabel, GUILayout.Width(150f));
                GUILayout.Label("Data ID", EditorStyles.boldLabel, GUILayout.Width(210f));
                GUILayout.Label("Property", EditorStyles.boldLabel, GUILayout.Width(150f));
                GUILayout.Label("Message", EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
            }

            _issueScroll = EditorGUILayout.BeginScrollView(_issueScroll);

            foreach (DataTableIssue issue in _report.Issues.Where(MatchesIssueFilter))
            {
                using (new EditorGUILayout.HorizontalScope("box"))
                {
                    GUILayout.Label(issue.Severity.ToString(), GUILayout.Width(70f));
                    GUILayout.Label(issue.Table, GUILayout.Width(150f));
                    GUILayout.Label(issue.DataId, GUILayout.Width(210f));
                    GUILayout.Label(issue.PropertyName, GUILayout.Width(150f));
                    GUILayout.Label(issue.Message, GUILayout.ExpandWidth(true));
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawApplyResult()
        {
            if (_applyResult == null)
            {
                EditorGUILayout.HelpBox("Data Table Apply has not been executed in this window.", MessageType.Info);
                return;
            }

            MessageType messageType = _applyResult.Succeeded
                ? MessageType.Info
                : _applyResult.Blocked ? MessageType.Warning : MessageType.Error;
            EditorGUILayout.HelpBox(_applyResult.Message, messageType);

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Table", EditorStyles.boldLabel, GUILayout.Width(140f));
                GUILayout.Label("Data ID", EditorStyles.boldLabel, GUILayout.Width(210f));
                GUILayout.Label("Property", EditorStyles.boldLabel, GUILayout.Width(150f));
                GUILayout.Label("Previous", EditorStyles.boldLabel, GUILayout.Width(150f));
                GUILayout.Label("Applied", EditorStyles.boldLabel, GUILayout.Width(150f));
                GUILayout.Label("SO Asset", EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
            }

            _applyScroll = EditorGUILayout.BeginScrollView(_applyScroll);

            foreach (DataTableDiffEntry entry in _applyResult.AppliedEntries)
            {
                using (new EditorGUILayout.HorizontalScope("box"))
                {
                    GUILayout.Label(entry.Table, GUILayout.Width(140f));
                    GUILayout.Label(entry.DataId, GUILayout.Width(210f));
                    GUILayout.Label(entry.PropertyName, GUILayout.Width(150f));
                    GUILayout.Label(entry.CurrentValue, GUILayout.Width(150f));
                    GUILayout.Label(entry.ExcelValue, GUILayout.Width(150f));
                    GUILayout.Label(entry.Message, GUILayout.ExpandWidth(true));
                }
            }

            foreach (DataTableIssue issue in _applyResult.Issues)
                EditorGUILayout.HelpBox($"{issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}",
                    issue.Severity == DataTableIssueSeverity.Error ? MessageType.Error : MessageType.Warning);

            EditorGUILayout.EndScrollView();
        }

        private bool MatchesDiffFilter(DataTableDiffEntry entry)
        {
            if (_showOnlyChanges && !entry.Changed)
                return false;
            if (string.IsNullOrWhiteSpace(_filter))
                return true;

            return Contains(entry.Table, _filter) || Contains(entry.DataId, _filter) ||
                Contains(entry.PropertyName, _filter) || Contains(entry.CurrentValue, _filter) ||
                Contains(entry.ExcelValue, _filter) || Contains(entry.Message, _filter);
        }

        private bool MatchesIssueFilter(DataTableIssue issue)
        {
            if (string.IsNullOrWhiteSpace(_filter))
                return true;

            return Contains(issue.Severity.ToString(), _filter) || Contains(issue.Table, _filter) ||
                Contains(issue.DataId, _filter) || Contains(issue.PropertyName, _filter) ||
                Contains(issue.Message, _filter);
        }

        private void Refresh()
        {
            _applyPreview = Core9DataTableApplyService.CreateProjectPreview(_selectedApplyTable);
            _allApplyPreview = Core9DataTableApplyService.CreateAllProjectPreview();
            _report = _allApplyPreview.Report;
            Repaint();
        }

        private void ApplySelectedTable()
        {
            int changes = CountChanges(_selectedApplyTable);

            if (!EditorUtility.DisplayDialog(
                    $"Apply {_selectedApplyTable} Table",
                    $"Apply supported {_selectedApplyTable} changes?\n\nDetected changes: {changes}\n" +
                    "Existing assets and references will be preserved.",
                    "Apply",
                    "Cancel"))
            {
                return;
            }

            _applyResult = Core9DataTableApplyService.ApplyProject(_applyPreview);
            LogApplyResult(_applyResult);

            if (_applyResult.Succeeded)
                Refresh();

            _selectedTab = 2;
            Repaint();
        }

        private void ApplyAllTables()
        {
            int changes = _report.Entries.Count(entry => entry.Changed);

            if (!EditorUtility.DisplayDialog(
                    "Apply All Data Tables",
                    $"Apply all supported changes atomically?\n\nDetected changes: {changes}\n" +
                    "All seven plans must validate. Existing assets and references will be preserved.",
                    "Apply All",
                    "Cancel"))
            {
                return;
            }

            _applyResult = Core9DataTableApplyService.ApplyProject(_allApplyPreview);
            LogApplyResult(_applyResult);

            if (_applyResult.Succeeded)
                Refresh();

            _selectedTab = 2;
            Repaint();
        }

        private int CountChanges(Core9ApplyTable table)
        {
            string[] names = table switch
            {
                Core9ApplyTable.Tower => new[] { "Tower", "TowerSpecialStats", "TowerTypeUpgrade", "TowerGoldUpgrade", "PersistentUpgrade", "PersistentUpgradeSettings" },
                Core9ApplyTable.Enemy => new[] { "Enemy", "EnemySpecialStats" },
                Core9ApplyTable.Core => new[] { "CoreGoldUpgrade", "CoreSlotEffect" },
                Core9ApplyTable.Wave => new[] { "WaveEnemies", "WaveRules", "WavePatterns", "WaveSettings" },
                Core9ApplyTable.Reward => new[] { "Reward", "RewardSettings" },
                Core9ApplyTable.GameConfig => new[] { "GameSettings", "TowerCapacity", "EconomySettings", "PlayerExp" },
                Core9ApplyTable.Gem => new[] { "GemSettings" },
                _ => Array.Empty<string>()
            };
            return _report.Entries.Count(entry => entry.Changed && names.Contains(entry.Table));
        }

        private static void LogApplyResult(DataTableApplyResult result)
        {
            string summary = $"Core9 Data Table Apply: succeeded={result.Succeeded}, " +
                $"blocked={result.Blocked}, changed={result.ChangedCount}. {result.Message}";

            if (result.Succeeded)
                Debug.Log(summary);
            else if (result.Blocked)
                Debug.LogWarning(summary);
            else
                Debug.LogError(summary);

            foreach (DataTableDiffEntry entry in result.AppliedEntries)
            {
                Debug.Log($"[Applied] {entry.Table}/{entry.DataId}/{entry.PropertyName}: " +
                    $"{entry.CurrentValue} -> {entry.ExcelValue} ({entry.Message})");
            }

            foreach (DataTableIssue issue in result.Issues)
            {
                string message = $"[{issue.Severity}] {issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}";

                if (issue.Severity == DataTableIssueSeverity.Error)
                    Debug.LogError(message);
                else
                    Debug.LogWarning(message);
            }
        }

        private static bool Contains(string value, string filter) =>
            !string.IsNullOrEmpty(value) && value.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        private static void LogReport(string action, DataTableReport report)
        {
            string summary = $"Core9 Data Tables {action}: " +
                $"errors={report.ErrorCount}, warnings={report.WarningCount}, changed={report.ChangedCount}.";

            if (report.HasErrors)
                Debug.LogError(summary);
            else if (report.WarningCount > 0)
                Debug.LogWarning(summary);
            else
                Debug.Log(summary);

            foreach (DataTableIssue issue in report.Issues)
            {
                string message = $"[{issue.Severity}] {issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}";

                if (issue.Severity == DataTableIssueSeverity.Error)
                    Debug.LogError(message);
                else if (issue.Severity == DataTableIssueSeverity.Warning)
                    Debug.LogWarning(message);
                else
                    Debug.Log(message);
            }
        }
    }
}
