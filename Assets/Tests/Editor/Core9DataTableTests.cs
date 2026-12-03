using System.Collections.Generic;
using System.IO;
using System.Linq;
using Core9.DataTables.Editor;
using NUnit.Framework;
using UnityEditor;

public sealed class Core9DataTableTests
{
    [Test]
    public void Reader_LoadsSevenWorkbooks_AndSkipsDescriptionSheets()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();

        Assert.That(data.Workbooks, Has.Count.EqualTo(7));
        Assert.That(data.Workbooks.Values.All(workbook =>
            !workbook.Sheets.ContainsKey(Core9XlsxReader.DescriptionSheetName)), Is.True);
        Assert.That(data.TryGetSheet("GameConfig_Table.xlsx", "PlayerExp", out DataTableSheet playerExp), Is.True);
        Assert.That(playerExp.Rows[0].GetCell("CumulativeExp").IsFormula, Is.True);
    }

    [Test]
    public void CurrentExcelAndScriptableObjects_HaveNoErrorsOrChanges()
    {
        DataTableReport report = Core9DataTableService.PreviewProjectDiff();

        Assert.That(report.ErrorCount, Is.Zero, FormatIssues(report));
        Assert.That(report.ChangedCount, Is.Zero, FormatChanges(report));
    }

    [Test]
    public void PreviewDiff_DetectsChangedExcelValue_InMemoryWithoutEditingWorkbook()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "Tower", out DataTableSheet towerSheet), Is.True);
        DataTableRow basicTower = towerSheet.Rows.Single(row => row.GetValue("TowerId") == "Basic");
        basicTower.GetCell("AttackDamage").RawValue = "6";

        DataTableReport report = Core9DataTableService.PreviewDiff(data);

        Assert.That(report.ErrorCount, Is.Zero, FormatIssues(report));
        Assert.That(report.Entries.Any(entry => entry.Table == "Tower" && entry.DataId == "Basic" &&
            entry.PropertyName == "AttackDamage" && entry.Changed), Is.True);
    }

    [Test]
    public void Validator_DetectsDuplicateId()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Reward_Table.xlsx", "Reward", out DataTableSheet rewardSheet), Is.True);
        DataTableRow source = rewardSheet.Rows[0];
        var cells = source.Cells.ToDictionary(
            pair => pair.Key,
            pair => new DataTableCell(
                pair.Value.Address,
                pair.Value.RawValue,
                pair.Value.Formula,
                pair.Value.Kind),
            System.StringComparer.Ordinal);
        rewardSheet.Rows.Add(new DataTableRow(999, cells));

        List<DataTableIssue> issues = Core9DataTableValidator.Validate(data);

        Assert.That(issues.Any(issue => issue.Severity == DataTableIssueSeverity.Error &&
            issue.Message.Contains("Duplicate data ID")), Is.True);
    }

    [Test]
    public void Validator_DetectsInvalidType()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Enemy_Table.xlsx", "Enemy", out DataTableSheet enemySheet), Is.True);
        enemySheet.Rows[0].GetCell("MaxHp").RawValue = "not-a-number";

        List<DataTableIssue> issues = Core9DataTableValidator.Validate(data);

        Assert.That(issues.Any(issue => issue.Severity == DataTableIssueSeverity.Error &&
            issue.PropertyName == "MaxHp"), Is.True);
    }

    [Test]
    public void Validator_DetectsMissingReference()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Reward_Table.xlsx", "Reward", out DataTableSheet rewardSheet), Is.True);
        DataTableRow reward = rewardSheet.Rows.Single(row => row.GetValue("RewardId") == "BasicTowerReward");
        reward.GetCell("TargetId").RawValue = "MissingTower";

        List<DataTableIssue> issues = Core9DataTableValidator.Validate(data);

        Assert.That(issues.Any(issue => issue.Severity == DataTableIssueSeverity.Error &&
            issue.PropertyName == "TargetId" && issue.Message.Contains("MissingTower")), Is.True);
    }

    [Test]
    public void Validator_DetectsUnsupportedDefinitionType()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Reward_Table.xlsx", "Reward", out DataTableSheet rewardSheet), Is.True);
        rewardSheet.Rows[0].GetCell("EffectType").RawValue = "UnsupportedRewardDefinition";

        List<DataTableIssue> issues = Core9DataTableValidator.Validate(data);

        Assert.That(issues.Any(issue => issue.Severity == DataTableIssueSeverity.Error &&
            issue.PropertyName == "EffectType" && issue.Message.Contains("Unsupported data type")), Is.True);
    }

    [Test]
    public void WaveOneSpawnIntervalOverride_IsOptionalForLegacyTables()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Wave_Table.xlsx", "WaveSettings", out DataTableSheet settings), Is.True);
        settings.Rows.RemoveAll(row => row.GetValue("Setting") == "Wave1SpawnIntervalOverride");

        List<DataTableIssue> issues = Core9DataTableValidator.Validate(data);

        Assert.That(issues.Any(issue => issue.Severity == DataTableIssueSeverity.Error), Is.False,
            string.Join("\n", issues.Select(issue => issue.Message)));
    }

    [Test]
    public void WaveOneSpawnIntervalOverride_AllowsBlankToDisableOverride()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Wave_Table.xlsx", "WaveSettings", out DataTableSheet settings), Is.True);
        DataTableRow row = settings.Rows.Single(item => item.GetValue("Setting") == "Wave1SpawnIntervalOverride");
        row.GetCell("Value").RawValue = string.Empty;

        List<DataTableIssue> issues = Core9DataTableValidator.Validate(data);

        Assert.That(issues.Any(issue => issue.Severity == DataTableIssueSeverity.Error), Is.False,
            string.Join("\n", issues.Select(issue => issue.Message)));
    }

    [Test]
    public void Preview_IsReadOnlyAndPreservesGuidIconAndManagedReference()
    {
        const string rewardPath = "Assets/Script/Reward/SO/GlobalStat/AttackDamageFlatReward_Bronze.asset";
        RewardData reward = AssetDatabase.LoadAssetAtPath<RewardData>(rewardPath);
        string guidBefore = AssetDatabase.AssetPathToGUID(rewardPath);
        string yamlBefore = File.ReadAllText(Path.GetFullPath(rewardPath));
        var iconBefore = reward.Icon;
        RewardDefinition definitionBefore = reward.RewardDefinition;

        DataTableReport report = Core9DataTableService.PreviewProjectDiff();

        Assert.That(report.ErrorCount, Is.Zero, FormatIssues(report));
        Assert.That(AssetDatabase.AssetPathToGUID(rewardPath), Is.EqualTo(guidBefore));
        Assert.That(File.ReadAllText(Path.GetFullPath(rewardPath)), Is.EqualTo(yamlBefore));
        Assert.That(reward.Icon, Is.SameAs(iconBefore));
        Assert.That(reward.RewardDefinition, Is.SameAs(definitionBefore));
    }

    private static string FormatIssues(DataTableReport report) => string.Join("\n", report.Issues
        .Where(issue => issue.Severity == DataTableIssueSeverity.Error)
        .Select(issue => $"{issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}"));

    private static string FormatChanges(DataTableReport report) => string.Join("\n", report.Entries
        .Where(entry => entry.Changed)
        .Select(entry => $"{entry.Table}/{entry.DataId}/{entry.PropertyName}: {entry.CurrentValue} -> {entry.ExcelValue}"));
}
