using System;
using System.Collections.Generic;
using System.Linq;
using Core9.DataTables.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class Core9TowerTableApplyTests
{
    private readonly List<UnityEngine.Object> _clones = new();
    private GameStartData _startData;
    private TowerPartData _basicTower;
    private string _originalBasicPath;
    private string _originalBasicGuid;

    [SetUp]
    public void SetUp()
    {
        GameStartData original = AssetDatabase.LoadAssetAtPath<GameStartData>(
            Core9DataTableDiffEngine.GameStartDataPath);
        Assert.That(original, Is.Not.Null);
        TowerPartData originalBasic = original.Towers.TowerParts.Single(
            tower => tower.TowerType == TowerType.Basic);
        _originalBasicPath = AssetDatabase.GetAssetPath(originalBasic);
        _originalBasicGuid = AssetDatabase.AssetPathToGUID(_originalBasicPath);

        _startData = Clone(original);
        TowerCatalog towerCatalog = Clone(original.Towers);
        var towers = new List<TowerPartData>();

        foreach (TowerPartData source in original.Towers.TowerParts)
        {
            TowerPartData clone = Clone(source);
            towers.Add(clone);

            if (clone.TowerType == TowerType.Basic)
                _basicTower = clone;
        }

        List<TowerTypeUpgradeData> typeUpgrades = original.Towers.TowerTypeUpgrades
            .Select(Clone)
            .ToList();
        List<TowerGoldUpgradeData> goldUpgrades = original.Towers.TowerGoldUpgrades
            .Select(Clone)
            .ToList();
        PersistentUpgradeCatalog persistent = Clone(original.Towers.PersistentUpgrades);

        ConfigureTowerCatalog(
            towerCatalog,
            towers.Single(tower => tower.TowerType == original.Towers.StartingTower.TowerType),
            towers.Cast<UnityEngine.Object>().ToList(),
            typeUpgrades.Cast<UnityEngine.Object>().ToList(),
            goldUpgrades.Cast<UnityEngine.Object>().ToList(),
            persistent);
        SetObjectReference(_startData, "_towers", towerCatalog);

        Assert.That(_basicTower, Is.Not.Null);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (UnityEngine.Object clone in _clones)
        {
            if (clone != null)
                UnityEngine.Object.DestroyImmediate(clone);
        }

        _clones.Clear();
    }

    [Test]
    public void Apply_WhenExcelMatches_ChangesNothing()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);

        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);

        Assert.That(preview.Report.ErrorCount, Is.Zero, FormatIssues(preview.Report));
        Assert.That(preview.Report.ChangedCount, Is.Zero, FormatChanges(preview.Report));
        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.Zero);
    }

    [Test]
    public void Apply_BasicAttackDamage_UpdatesExistingIsolatedAsset()
    {
        DataTableSet data = WithBasicAttackDamage("6");
        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);

        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(1));
        Assert.That(_basicTower.AttackDamage, Is.EqualTo(6f));
        Assert.That(result.AppliedEntries.Single().PropertyName, Is.EqualTo("AttackDamage"));
    }

    [Test]
    public void Apply_PreservesGuidSpriteAndManagedReferenceTypeAndInstance()
    {
        DataTableSet data = WithBasicAttackDamage("6");
        Sprite spriteBefore = _basicTower.Sprite;
        TowerAttackDefinition attackBefore = _basicTower.AttackDefinition;
        Type attackTypeBefore = attackBefore.GetType();

        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(AssetDatabase.AssetPathToGUID(_originalBasicPath), Is.EqualTo(_originalBasicGuid));
        Assert.That(_basicTower.Sprite, Is.SameAs(spriteBefore));
        Assert.That(_basicTower.AttackDefinition, Is.SameAs(attackBefore));
        Assert.That(_basicTower.AttackDefinition.GetType(), Is.EqualTo(attackTypeBefore));
    }

    [Test]
    public void Apply_DuplicateId_IsBlockedWithoutChanges()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "Tower", out DataTableSheet sheet), Is.True);
        DataTableRow source = sheet.Rows[0];
        var cells = source.Cells.ToDictionary(
            pair => pair.Key,
            pair => new DataTableCell(
                pair.Value.Address,
                pair.Value.RawValue,
                pair.Value.Formula,
                pair.Value.Kind),
            StringComparer.Ordinal);
        sheet.Rows.Add(new DataTableRow(999, cells));
        float before = _basicTower.AttackDamage;

        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);

        Assert.That(preview.Report.HasErrors, Is.True);
        Assert.That(result.Blocked, Is.True);
        Assert.That(result.ChangedCount, Is.Zero);
        Assert.That(_basicTower.AttackDamage, Is.EqualTo(before));
    }

    [Test]
    public void Apply_InvalidType_IsBlockedWithoutChanges()
    {
        DataTableSet data = WithBasicAttackDamage("not-a-number");
        float before = _basicTower.AttackDamage;

        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);

        Assert.That(preview.Report.HasErrors, Is.True);
        Assert.That(result.Blocked, Is.True);
        Assert.That(result.ChangedCount, Is.Zero);
        Assert.That(_basicTower.AttackDamage, Is.EqualTo(before));
    }

    [Test]
    public void Apply_ForcedPartialFailure_RevertsEveryAppliedField()
    {
        DataTableSet data = WithBasicAttackDamage("6");
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "Tower", out DataTableSheet sheet), Is.True);
        DataTableRow basic = sheet.Rows.Single(row => row.GetValue("TowerId") == "Basic");
        basic.GetCell("AttackRange").RawValue = "11";
        float damageBefore = _basicTower.AttackDamage;
        float rangeBefore = _basicTower.AttackRange;
        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);

        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview,
            data,
            _startData,
            false,
            operationCount =>
            {
                if (operationCount == 1)
                    throw new InvalidOperationException("Forced test failure.");
            });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Blocked, Is.False);
        Assert.That(_basicTower.AttackDamage, Is.EqualTo(damageBefore));
        Assert.That(_basicTower.AttackRange, Is.EqualTo(rangeBefore));
    }

    [Test]
    public void Apply_RepeatedWithFreshPreview_IsIdempotentAndLeavesNoDiff()
    {
        DataTableSet data = WithBasicAttackDamage("6");
        TowerTableApplyPreview firstPreview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        TowerTableApplyResult first = Core9TowerTableApplyService.Apply(
            firstPreview, data, _startData, false);
        TowerTableApplyPreview secondPreview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        TowerTableApplyResult second = Core9TowerTableApplyService.Apply(
            secondPreview, data, _startData, false);
        TowerTableApplyPreview finalPreview = Core9TowerTableApplyService.CreatePreview(data, _startData);

        Assert.That(first.Succeeded, Is.True, FormatIssues(first));
        Assert.That(first.ChangedCount, Is.EqualTo(1));
        Assert.That(second.Succeeded, Is.True, FormatIssues(second));
        Assert.That(second.ChangedCount, Is.Zero);
        Assert.That(finalPreview.Report.Entries.Any(entry => entry.Changed && IsTowerTable(entry.Table)), Is.False,
            FormatChanges(finalPreview.Report));
    }

    [Test]
    public void Apply_WhenSoChangesAfterPreview_IsBlocked()
    {
        DataTableSet data = WithBasicAttackDamage("6");
        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        var serializedObject = new SerializedObject(_basicTower);
        serializedObject.FindProperty("_attackRange").floatValue += 1f;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);

        Assert.That(result.Blocked, Is.True);
        Assert.That(result.Message, Does.Contain("changed after Preview Diff"));
        Assert.That(_basicTower.AttackDamage, Is.EqualTo(5f));
    }

    [Test]
    public void Apply_WhenExcelDataChangesAfterPreview_IsBlocked()
    {
        DataTableSet data = WithBasicAttackDamage("6");
        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "Tower", out DataTableSheet sheet), Is.True);
        sheet.Rows.Single(row => row.GetValue("TowerId") == "Basic")
            .GetCell("AttackDamage").RawValue = "7";

        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);

        Assert.That(result.Blocked, Is.True);
        Assert.That(result.Message, Does.Contain("changed after Preview Diff"));
        Assert.That(_basicTower.AttackDamage, Is.EqualTo(5f));
    }

    [Test]
    public void Apply_RepresentativeFieldsFromEveryTowerSheet_UpdatesInPlace()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "TowerSpecialStats", out DataTableSheet special), Is.True);
        special.Rows.Single(row => row.GetValue("OwnerId") == "Basic" &&
                                   row.GetValue("Parameter") == "ProjectileSpeed")
            .GetCell("Value").RawValue = "21";
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "TowerTypeUpgrade", out DataTableSheet typeUpgrade), Is.True);
        typeUpgrade.Rows.Single(row => row.GetValue("TowerId") == "Basic" &&
                                       row.GetValue("Level") == "1")
            .GetCell("Value").RawValue = "3";
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "TowerGoldUpgrade", out DataTableSheet gold), Is.True);
        gold.Rows.Single(row => row.GetValue("UpgradeId") == "tower_attack_damage")
            .GetCell("BaseCost").RawValue = "51";
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgrade", out DataTableSheet persistent), Is.True);
        persistent.Rows.Single(row => row.GetValue("StatType") == "AttackDamage")
            .GetCell("FlatBaseCost").RawValue = "11";
        DataTableRow critDamage = persistent.Rows.Single(row => row.GetValue("StatType") == "CriticalDamage");
        critDamage.GetCell("FlatPrerequisite").RawValue = "BaseStats";
        critDamage.GetCell("FlatPrerequisiteLevel").RawValue = "110";
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgradeSettings", out DataTableSheet settings), Is.True);
        settings.Rows.Single(row => row.GetValue("Setting") == nameof(PersistentUpgradeCatalog.CoreCostMultiplier))
            .GetCell("Value").RawValue = "3";

        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        TowerTableApplyResult result = Core9TowerTableApplyService.Apply(
            preview, data, _startData, false);
        TowerTableApplyPreview after = Core9TowerTableApplyService.CreatePreview(data, _startData);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(7));
        Assert.That(_startData.Towers.PersistentUpgrades.CoreCostMultiplier, Is.EqualTo(3));
        Assert.That(after.Report.Entries.Any(entry => entry.Changed && IsTowerTable(entry.Table)), Is.False,
            FormatChanges(after.Report));
        Assert.That(_basicTower.AttackDefinition.GetType(), Is.EqualTo(typeof(SingleProjectileAttackDefinition)));
    }

    [Test]
    public void Preview_RejectsRateForCriticalUpgrades()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgrade", out DataTableSheet persistent), Is.True);
        persistent.Rows.Single(row => row.GetValue("StatType") == "CriticalChance")
            .GetCell("RatePerLevel").RawValue = "0.01";

        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        Assert.That(preview.Report.ErrorCount, Is.GreaterThan(0));
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("1.5")]
    public void Preview_RejectsInvalidCoreCostMultiplier(string value)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "PersistentUpgradeSettings", out DataTableSheet settings), Is.True);
        settings.Rows.Single(row => row.GetValue("Setting") == nameof(PersistentUpgradeCatalog.CoreCostMultiplier))
            .GetCell("Value").RawValue = value;

        TowerTableApplyPreview preview = Core9TowerTableApplyService.CreatePreview(data, _startData);
        Assert.That(preview.Report.ErrorCount, Is.GreaterThan(0));
    }

    private DataTableSet WithBasicAttackDamage(string value)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Tower_Table.xlsx", "Tower", out DataTableSheet sheet), Is.True);
        sheet.Rows.Single(row => row.GetValue("TowerId") == "Basic")
            .GetCell("AttackDamage").RawValue = value;
        return data;
    }

    private T Clone<T>(T source) where T : UnityEngine.Object
    {
        T clone = UnityEngine.Object.Instantiate(source);
        clone.name = source.name + "_ApplyTest";
        _clones.Add(clone);
        return clone;
    }

    private static void SetObjectReference(
        UnityEngine.Object target,
        string propertyName,
        UnityEngine.Object value)
    {
        var serializedObject = new SerializedObject(target);
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        Assert.That(property, Is.Not.Null, propertyName);
        property.objectReferenceValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureTowerCatalog(
        TowerCatalog catalog,
        TowerPartData startingTower,
        IReadOnlyList<UnityEngine.Object> towers,
        IReadOnlyList<UnityEngine.Object> typeUpgrades,
        IReadOnlyList<UnityEngine.Object> goldUpgrades,
        PersistentUpgradeCatalog persistent)
    {
        var serializedObject = new SerializedObject(catalog);
        serializedObject.FindProperty("_startingTower").objectReferenceValue = startingTower;
        SetObjectReferenceList(serializedObject.FindProperty("_towerParts"), towers);
        SetObjectReferenceList(serializedObject.FindProperty("_towerTypeUpgrades"), typeUpgrades);
        SetObjectReferenceList(serializedObject.FindProperty("_towerGoldUpgrades"), goldUpgrades);
        serializedObject.FindProperty("_persistentUpgrades").objectReferenceValue = persistent;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetObjectReferenceList(
        SerializedProperty property,
        IReadOnlyList<UnityEngine.Object> values)
    {
        property.arraySize = values.Count;

        for (int i = 0; i < values.Count; i++)
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static bool IsTowerTable(string table) =>
        table is "Tower" or "TowerSpecialStats" or "TowerTypeUpgrade" or "TowerGoldUpgrade" or
            "PersistentUpgrade" or "PersistentUpgradeSettings";

    private static string FormatIssues(DataTableReport report) => string.Join("\n", report.Issues
        .Where(issue => issue.Severity == DataTableIssueSeverity.Error)
        .Select(issue => $"{issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}"));

    private static string FormatIssues(TowerTableApplyResult result) => string.Join("\n", result.Issues
        .Select(issue => $"{issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}"));

    private static string FormatChanges(DataTableReport report) => string.Join("\n", report.Entries
        .Where(entry => entry.Changed)
        .Select(entry => $"{entry.Table}/{entry.DataId}/{entry.PropertyName}: {entry.CurrentValue} -> {entry.ExcelValue}"));
}
