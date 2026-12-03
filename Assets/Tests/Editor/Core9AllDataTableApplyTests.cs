using System;
using System.Collections.Generic;
using System.Linq;
using Core9.DataTables.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class Core9AllDataTableApplyTests
{
    private static readonly Core9ApplyTable[] RemainingTables =
    {
        Core9ApplyTable.Enemy,
        Core9ApplyTable.Core,
        Core9ApplyTable.Wave,
        Core9ApplyTable.Reward,
        Core9ApplyTable.GameConfig,
        Core9ApplyTable.Gem
    };

    private readonly List<UnityEngine.Object> _clones = new();
    private GameStartData _startData;
    private EnemyConfig _normalEnemy;
    private CoreGoldUpgradeData _coreAttackDamage;
    private TowerCatalog _towerCatalog;
    private WaveGenerationSettings _waveSettings;
    private RewardData _globalReward;
    private RewardData _goldReward;
    private RewardCatalog _rewardCatalog;
    private PlayerLevelData _playerLevels;
    private EconomyBalanceData _economy;
    private FlyingGemSettings _gems;
    private Core9DataTableAssetContext _assetContext;
    private CoreSlotEffectDefinition _slotAttackDamageEffect;

    [SetUp]
    public void SetUp()
    {
        GameStartData original = AssetDatabase.LoadAssetAtPath<GameStartData>(
            Core9DataTableDiffEngine.GameStartDataPath);
        Assert.That(original, Is.Not.Null);

        _startData = Clone(original);

        EnemyCatalog enemyCatalog = Clone(original.Enemies);
        var enemyEntries = new List<EnemyCatalogEntry>();
        var enemyClones = new Dictionary<UnityEngine.Object, UnityEngine.Object>();

        foreach (EnemyCatalogEntry entry in original.Enemies.Entries)
        {
            EnemyConfig config = Clone(entry.Config);
            enemyEntries.Add(new EnemyCatalogEntry(entry.Id, config));
            enemyClones.Add(entry.Config, config);

            if (entry.Id == "normal")
                _normalEnemy = config;
        }

        enemyCatalog.SetEntries(enemyEntries);
        SetObjectReference(_startData, "_enemies", enemyCatalog);

        TowerCatalog towerCatalog = Clone(original.Towers);
        _towerCatalog = towerCatalog;
        var coreUpgrades = new List<UnityEngine.Object>();

        foreach (CoreGoldUpgradeData source in original.Towers.CoreGoldUpgrades)
        {
            CoreGoldUpgradeData clone = Clone(source);
            coreUpgrades.Add(clone);

            if (clone.UpgradeId == "attack_damage")
                _coreAttackDamage = clone;
        }

        SetObjectReferenceList(towerCatalog, "_coreGoldUpgrades", coreUpgrades);
        SetObjectReference(_startData, "_towers", towerCatalog);

        BalanceCatalog balance = Clone(original.Balance);
        _waveSettings = Clone(original.Balance.WaveGeneration);
        foreach (EnemyCatalogEntry entry in enemyEntries)
            RemapObjectReferences(entry.Config, enemyClones);
        RemapObjectReferences(_waveSettings, enemyClones);
        PlayerLevelData playerLevels = Clone(original.Balance.PlayerLevels);
        _playerLevels = playerLevels;
        _economy = Clone(original.Balance.Economy);
        _gems = Clone(original.Balance.FlyingGems);
        SetObjectReference(balance, "_waveGeneration", _waveSettings);
        SetObjectReference(balance, "_playerLevels", playerLevels);
        SetObjectReference(balance, "_economy", _economy);
        SetObjectReference(balance, "_flyingGems", _gems);
        SetObjectReference(_startData, "_balance", balance);

        RewardCatalog rewardCatalog = Clone(original.Rewards);
        _rewardCatalog = rewardCatalog;
        var rewards = new List<RewardData>();

        foreach (RewardData source in original.Rewards.Rewards)
        {
            RewardData clone = Clone(source);
            rewards.Add(clone);

            if (clone.RewardId == "AttackDamageFlatReward_Bronze")
                _globalReward = clone;
            else if (clone.RewardId == "GoldData")
                _goldReward = clone;
        }

        rewardCatalog.SetRewards(rewards);
        SetObjectReference(_startData, "_rewards", rewardCatalog);

        var slotEffects = new Dictionary<string, CoreSlotEffectDefinition>(StringComparer.Ordinal);

        foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { "Assets/Script/Core/Enhancement" }))
        {
            CoreSlotEffectDefinition source = AssetDatabase.LoadAssetAtPath<CoreSlotEffectDefinition>(
                AssetDatabase.GUIDToAssetPath(guid));

            if (source == null)
                continue;

            CoreSlotEffectDefinition clone = Clone(source);
            slotEffects.Add(clone.SlotEffectId, clone);

            if (clone.SlotEffectId == "SlotAttackDamageFlatEffect")
                _slotAttackDamageEffect = clone;
        }

        _assetContext = new Core9DataTableAssetContext(slotEffects);

        Assert.That(_normalEnemy, Is.Not.Null);
        Assert.That(_coreAttackDamage, Is.Not.Null);
        Assert.That(_globalReward, Is.Not.Null);
        Assert.That(_goldReward, Is.Not.Null);
        Assert.That(_slotAttackDamageEffect, Is.Not.Null);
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

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_CurrentData_ChangesNothing(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(data, _startData, table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(preview.Report.ErrorCount, Is.Zero, FormatIssues(preview.Report));
        Assert.That(preview.Report.ChangedCount, Is.Zero, FormatChanges(preview.Report));
        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.Zero);
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_RepresentativeValue_UpdatesExistingObject(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        SetRepresentativeChange(data, table);
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(data, _startData, table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(1), FormatApplied(result));
        AssertRepresentativeValue(table);
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_InvalidValue_IsBlockedWithoutChanges(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        object before = GetRepresentativeValue(table);
        SetInvalidChange(data, table);
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(data, _startData, table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(preview.Report.HasErrors, Is.True);
        Assert.That(result.Blocked, Is.True);
        Assert.That(result.ChangedCount, Is.Zero);
        Assert.That(GetRepresentativeValue(table), Is.EqualTo(before));
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_DuplicateId_IsBlocked(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        DataTableSheet sheet = GetPrimarySheet(data, table);
        sheet.Rows.Add(CloneRow(sheet.Rows[0], 999));
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(data, _startData, table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(preview.Report.HasErrors, Is.True);
        Assert.That(result.Blocked, Is.True);
        Assert.That(result.ChangedCount, Is.Zero);
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_StateChangedAfterPreview_IsBlocked(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        SetRepresentativeChange(data, table);
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(data, _startData, table);
        ChangeFingerprintOnlyField(table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Blocked, Is.True);
        Assert.That(result.Message, Does.Contain("changed after Preview Diff"));
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_ExcelChangedAfterPreview_IsBlocked(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        SetRepresentativeChange(data, table);
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(data, _startData, table);
        SetSecondRepresentativeChange(data, table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Blocked, Is.True);
        Assert.That(result.Message, Does.Contain("changed after Preview Diff"));
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_ForcedPartialFailure_RollsBackEveryChange(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        SetTwoChanges(data, table);
        object[] before = GetRollbackValues(table);
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(data, _startData, table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(
            preview,
            data,
            _startData,
            false,
            count =>
            {
                if (count == 1)
                    throw new InvalidOperationException("Forced test failure.");
            });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Blocked, Is.False);
        Assert.That(GetRollbackValues(table), Is.EqualTo(before));
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_RepeatedWithFreshPreview_IsIdempotentAndLeavesNoSupportedDiff(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        SetRepresentativeChange(data, table);
        DataTableApplyResult first = Core9DataTableApplyService.Apply(
            Core9DataTableApplyService.CreatePreview(data, _startData, table), data, _startData, false);
        DataTableApplyResult second = Core9DataTableApplyService.Apply(
            Core9DataTableApplyService.CreatePreview(data, _startData, table), data, _startData, false);
        DataTableApplyPreview finalPreview = Core9DataTableApplyService.CreatePreview(data, _startData, table);

        Assert.That(first.Succeeded, Is.True, FormatIssues(first));
        Assert.That(first.ChangedCount, Is.EqualTo(1));
        Assert.That(second.Succeeded, Is.True, FormatIssues(second));
        Assert.That(second.ChangedCount, Is.Zero);
        Assert.That(finalPreview.Report.Entries.Any(entry => entry.Changed && OwnsTable(table, entry.Table)), Is.False,
            FormatChanges(finalPreview.Report));
    }

    [TestCaseSource(nameof(RemainingTables))]
    public void Apply_PreservesManagedReferencesAndUnityObjectReferences(Core9ApplyTable table)
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        ReferenceSnapshot snapshot = CaptureReferences(table);
        SetRepresentativeChange(data, table);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(
            Core9DataTableApplyService.CreatePreview(data, _startData, table), data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        snapshot.AssertUnchanged();
    }

    [Test]
    public void ApplyAll_CurrentData_ChangesNothing()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9DataTableApplyService.SupportedTables.ToArray());
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(preview.Report.ErrorCount, Is.Zero, FormatIssues(preview.Report));
        Assert.That(preview.Report.ChangedCount, Is.Zero, FormatChanges(preview.Report));
        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.Zero);
    }

    [Test]
    public void ApplyAll_FailureAcrossTables_RollsBackEveryTable()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        SetRepresentativeChange(data, Core9ApplyTable.Enemy);
        SetRepresentativeChange(data, Core9ApplyTable.Reward);
        float enemyBefore = _normalEnemy.AttackDamage;
        float rewardBefore = _globalReward.SelectionWeight;
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9DataTableApplyService.SupportedTables.ToArray());
        DataTableApplyResult result = Core9DataTableApplyService.Apply(
            preview,
            data,
            _startData,
            false,
            count =>
            {
                if (count == 1)
                    throw new InvalidOperationException("Forced all-table failure.");
            });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(_normalEnemy.AttackDamage, Is.EqualTo(enemyBefore));
        Assert.That(_globalReward.SelectionWeight, Is.EqualTo(rewardBefore));
    }

    [Test]
    public void Apply_UnsupportedStartingTowerReference_IsReportedAndPreserved()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Row(data, "GameConfig_Table.xlsx", "GameSettings", "Setting", "StartingTowerId")
            .GetCell("Value").RawValue = "Rapid";
        TowerPartData before = _startData.Towers.StartingTower;
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9ApplyTable.GameConfig);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.Zero);
        Assert.That(result.Issues.Any(issue => issue.Table == "GameSettings" &&
            issue.DataId == "StartingTowerId" && issue.Severity == DataTableIssueSeverity.Warning), Is.True);
        Assert.That(_startData.Towers.StartingTower, Is.SameAs(before));
    }

    [Test]
    public void ApplyAll_IsolatedChanges_PreserveOriginalAssetGuids()
    {
        GameStartData original = AssetDatabase.LoadAssetAtPath<GameStartData>(
            Core9DataTableDiffEngine.GameStartDataPath);
        UnityEngine.Object[] originalAssets =
        {
            original.Enemies.Entries.First(entry => entry.Id == "normal").Config,
            original.Towers.CoreGoldUpgrades.First(value => value.UpgradeId == "attack_damage"),
            original.Balance.WaveGeneration,
            original.Rewards.Rewards.First(value => value.RewardId == "AttackDamageFlatReward_Bronze"),
            original.Balance.Economy,
            original.Balance.FlyingGems
        };
        Dictionary<string, string> guids = originalAssets.ToDictionary(
            AssetDatabase.GetAssetPath,
            asset => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)),
            StringComparer.Ordinal);
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();

        foreach (Core9ApplyTable table in RemainingTables)
            SetRepresentativeChange(data, table);

        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9DataTableApplyService.SupportedTables.ToArray());
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));

        foreach (KeyValuePair<string, string> pair in guids)
            Assert.That(AssetDatabase.AssetPathToGUID(pair.Key), Is.EqualTo(pair.Value));
    }

    [Test]
    public void Apply_CoreSlotEffectValue_UpdatesIsolatedExistingEffectWithoutChangingOriginal()
    {
        const string originalPath = "Assets/Script/Core/Enhancement/SlotAttackDamageFlatEffect.asset";
        string originalGuid = AssetDatabase.AssetPathToGUID(originalPath);
        CoreSlotEffectDefinition original = AssetDatabase.LoadAssetAtPath<CoreSlotEffectDefinition>(originalPath);
        float originalValue = GetSerializedFloat(original, "_value");
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Row(data, "Core_Table.xlsx", "CoreSlotEffect", "SlotEffectId", "SlotAttackDamageFlatEffect")
            .GetCell("Value").RawValue = "4";
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, _assetContext, Core9ApplyTable.Core);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.AppliedEntries.Any(entry => entry.Table == "CoreSlotEffect" &&
            entry.DataId == "SlotAttackDamageFlatEffect" && entry.PropertyName == "Value"), Is.True);
        Assert.That(GetSerializedFloat(_slotAttackDamageEffect, "_value"), Is.EqualTo(4f));
        Assert.That(GetSerializedFloat(original, "_value"), Is.EqualTo(originalValue));
        Assert.That(AssetDatabase.AssetPathToGUID(originalPath), Is.EqualTo(originalGuid));
    }

    [Test]
    public void Apply_EnemySpecialStats_UpdatesManagedReferenceFieldInPlace()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Assert.That(data.TryGetSheet("Enemy_Table.xlsx", "EnemySpecialStats", out DataTableSheet specialStats), Is.True);
        specialStats.Rows.Single(row => row.GetValue("OwnerId") == "normal" &&
                                        row.GetValue("Parameter") == "RetreatDelay")
            .GetCell("Value").RawValue = "6";
        EnemyMovementDefinition movement = _normalEnemy.MovementDefinition;
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9ApplyTable.Enemy);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(1));
        Assert.That(GetSerializedFloat(_normalEnemy, "_retreatDelay"), Is.EqualTo(6f));
        Assert.That(_normalEnemy.MovementDefinition, Is.SameAs(movement));
    }

    [Test]
    public void Apply_WaveCompositeSheets_UpdatesExistingEntriesWithoutResizingLists()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Row(data, "Wave_Table.xlsx", "WaveEnemies", "EnemyId", "normal")
            .GetCell("FirstWaveMinimumCount").RawValue = "2";
        Assert.That(data.TryGetSheet("Wave_Table.xlsx", "WaveRules", out DataTableSheet waveRules), Is.True);
        DataTableRow rule = waveRules.Rows.Single(row => row.GetValue("EnemyId") == "healer" &&
                                                        row.GetValue("RuleType") == "ExcludedWaveRanges");
        rule.GetCell("FirstWave").RawValue = "6";
        Row(data, "Wave_Table.xlsx", "WavePatterns", "PatternType", "Balanced")
            .GetCell("SelectionWeight").RawValue = "3";
        Row(data, "Wave_Table.xlsx", "WaveSettings", "Setting", "RandomSeed")
            .GetCell("Value").RawValue = "9710";
        int phaseCount = _waveSettings.EnemyPhases.Count;
        int patternCount = _waveSettings.Patterns.Count;
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9ApplyTable.Wave);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(4), FormatApplied(result));
        Assert.That(_waveSettings.EnemyPhases.Count, Is.EqualTo(phaseCount));
        Assert.That(_waveSettings.Patterns.Count, Is.EqualTo(patternCount));
        Assert.That(_waveSettings.RandomSeed, Is.EqualTo(9710));
    }

    [Test]
    public void Apply_WaveOneSpawnIntervalOverride_ImportsConfiguredValue()
    {
        var serializedSettings = new SerializedObject(_waveSettings);
        serializedSettings.FindProperty("_spawnSchedule._wave1SpawnIntervalOverride").floatValue = 0f;
        serializedSettings.ApplyModifiedPropertiesWithoutUndo();
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();

        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9ApplyTable.Wave);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(1), FormatApplied(result));
        Assert.That(
            GetSerializedFloat(_waveSettings, "_spawnSchedule._wave1SpawnIntervalOverride"),
            Is.EqualTo(1.15f).Within(0.0001f));
    }

    [Test]
    public void Apply_WaveOneSpawnIntervalOverride_BlankDisablesOverride()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Row(data, "Wave_Table.xlsx", "WaveSettings", "Setting", "Wave1SpawnIntervalOverride")
            .GetCell("Value").RawValue = string.Empty;

        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9ApplyTable.Wave);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(1), FormatApplied(result));
        Assert.That(
            GetSerializedFloat(_waveSettings, "_spawnSchedule._wave1SpawnIntervalOverride"),
            Is.Zero.Within(0.0001f));
    }

    [Test]
    public void Apply_RewardValuesAndSelectionSettings_PreserveDefinitionInstances()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Row(data, "Reward_Table.xlsx", "Reward", "RewardId", "AttackDamageFlatReward_Bronze")
            .GetCell("Value").RawValue = "6";
        Row(data, "Reward_Table.xlsx", "Reward", "RewardId", "GoldData")
            .GetCell("Value").RawValue = "101";
        Row(data, "Reward_Table.xlsx", "RewardSettings", "Setting", "CardCount")
            .GetCell("Value").RawValue = "4";
        RewardDefinition globalDefinition = _globalReward.RewardDefinition;
        RewardDefinition goldDefinition = _goldReward.RewardDefinition;
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9ApplyTable.Reward);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(3), FormatApplied(result));
        Assert.That(GetSerializedFloat(_globalReward, "_rewardDefinition._value"), Is.EqualTo(6f));
        Assert.That(GetSerializedInt(_goldReward, "_rewardDefinition._amount"), Is.EqualTo(101));
        Assert.That(_rewardCatalog.SelectionSettings.CardCount, Is.EqualTo(4));
        Assert.That(_globalReward.RewardDefinition, Is.SameAs(globalDefinition));
        Assert.That(_goldReward.RewardDefinition, Is.SameAs(goldDefinition));
    }

    [Test]
    public void Apply_GameConfigMappedSheets_UpdatesExistingFieldsOnly()
    {
        DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
        Row(data, "GameConfig_Table.xlsx", "GameSettings", "Setting", "InitialTowerSlotNumber")
            .GetCell("Value").RawValue = "6";
        Row(data, "GameConfig_Table.xlsx", "EconomySettings", "Setting", "BaseCoins")
            .GetCell("Value").RawValue = "1";
        Row(data, "GameConfig_Table.xlsx", "EconomySettings", "Setting", "SpawnIntervalMin")
            .GetCell("Value").RawValue = "6";
        Row(data, "GameConfig_Table.xlsx", "PlayerExp", "Level", "1")
            .GetCell("RequiredExp").RawValue = "26";
        TowerPartData startingTower = _towerCatalog.StartingTower;
        DataTableApplyPreview preview = Core9DataTableApplyService.CreatePreview(
            data, _startData, Core9ApplyTable.GameConfig);
        DataTableApplyResult result = Core9DataTableApplyService.Apply(preview, data, _startData, false);

        Assert.That(result.Succeeded, Is.True, FormatIssues(result));
        Assert.That(result.ChangedCount, Is.EqualTo(4), FormatApplied(result));
        Assert.That(_towerCatalog.InitialTowerSlotNumber, Is.EqualTo(6));
        Assert.That(_economy.BaseCoins, Is.EqualTo(1));
        Assert.That(_gems.SpawnIntervalMin, Is.EqualTo(6f));
        Assert.That(_playerLevels.GetRequiredExperience(1), Is.EqualTo(26));
        Assert.That(_towerCatalog.StartingTower, Is.SameAs(startingTower));
    }

    private void SetRepresentativeChange(DataTableSet data, Core9ApplyTable table)
    {
        switch (table)
        {
            case Core9ApplyTable.Enemy:
                Row(data, "Enemy_Table.xlsx", "Enemy", "EnemyId", "normal").GetCell("AttackDamage").RawValue = "2";
                break;
            case Core9ApplyTable.Core:
                Row(data, "Core_Table.xlsx", "CoreGoldUpgrade", "UpgradeId", "attack_damage")
                    .GetCell("IncreasePerLevel").RawValue = "2";
                break;
            case Core9ApplyTable.Wave:
                Row(data, "Wave_Table.xlsx", "WaveSettings", "Setting", "Wave1").GetCell("Value").RawValue = "31";
                break;
            case Core9ApplyTable.Reward:
                Row(data, "Reward_Table.xlsx", "Reward", "RewardId", "AttackDamageFlatReward_Bronze")
                    .GetCell("SelectionWeight").RawValue = "2";
                break;
            case Core9ApplyTable.GameConfig:
                Row(data, "GameConfig_Table.xlsx", "EconomySettings", "Setting", "BaseCoins")
                    .GetCell("Value").RawValue = "1";
                break;
            case Core9ApplyTable.Gem:
                Row(data, "Gem_Table.xlsx", "GemSettings", "Setting", "MoveSpeed").GetCell("Value").RawValue = "4";
                break;
        }
    }

    private void SetInvalidChange(DataTableSet data, Core9ApplyTable table)
    {
        switch (table)
        {
            case Core9ApplyTable.Enemy:
                Row(data, "Enemy_Table.xlsx", "Enemy", "EnemyId", "normal").GetCell("MaxHp").RawValue = "-1";
                break;
            case Core9ApplyTable.Core:
                Row(data, "Core_Table.xlsx", "CoreSlotEffect", "SlotEffectId", "SlotAttackDamageFlatEffect")
                    .GetCell("MaxStackCount").RawValue = "0";
                break;
            case Core9ApplyTable.Wave:
                Row(data, "Wave_Table.xlsx", "WaveSettings", "Setting", "Wave1").GetCell("Value").RawValue = "0";
                break;
            case Core9ApplyTable.Reward:
                Row(data, "Reward_Table.xlsx", "RewardSettings", "Setting", "CardCount")
                    .GetCell("Value").RawValue = "0";
                break;
            case Core9ApplyTable.GameConfig:
                Row(data, "GameConfig_Table.xlsx", "EconomySettings", "Setting", "MaxActiveGems")
                    .GetCell("Value").RawValue = "2";
                break;
            case Core9ApplyTable.Gem:
                Row(data, "Gem_Table.xlsx", "GemSettings", "Setting", "BounceRandomAngle")
                    .GetCell("Value").RawValue = "50";
                break;
        }
    }

    private void SetSecondRepresentativeChange(DataTableSet data, Core9ApplyTable table)
    {
        SetRepresentativeChange(data, table);

        switch (table)
        {
            case Core9ApplyTable.Enemy:
                Row(data, "Enemy_Table.xlsx", "Enemy", "EnemyId", "normal").GetCell("AttackDamage").RawValue = "3";
                break;
            case Core9ApplyTable.Core:
                Row(data, "Core_Table.xlsx", "CoreGoldUpgrade", "UpgradeId", "attack_damage")
                    .GetCell("IncreasePerLevel").RawValue = "3";
                break;
            case Core9ApplyTable.Wave:
                Row(data, "Wave_Table.xlsx", "WaveSettings", "Setting", "Wave1").GetCell("Value").RawValue = "32";
                break;
            case Core9ApplyTable.Reward:
                Row(data, "Reward_Table.xlsx", "Reward", "RewardId", "AttackDamageFlatReward_Bronze")
                    .GetCell("SelectionWeight").RawValue = "3";
                break;
            case Core9ApplyTable.GameConfig:
                Row(data, "GameConfig_Table.xlsx", "EconomySettings", "Setting", "BaseCoins")
                    .GetCell("Value").RawValue = "2";
                break;
            case Core9ApplyTable.Gem:
                Row(data, "Gem_Table.xlsx", "GemSettings", "Setting", "MoveSpeed").GetCell("Value").RawValue = "5";
                break;
        }
    }

    private void SetTwoChanges(DataTableSet data, Core9ApplyTable table)
    {
        SetRepresentativeChange(data, table);

        switch (table)
        {
            case Core9ApplyTable.Enemy:
                Row(data, "Enemy_Table.xlsx", "Enemy", "EnemyId", "normal").GetCell("AttackRange").RawValue = "2";
                break;
            case Core9ApplyTable.Core:
                Row(data, "Core_Table.xlsx", "CoreGoldUpgrade", "UpgradeId", "attack_damage")
                    .GetCell("BaseCost").RawValue = "51";
                break;
            case Core9ApplyTable.Wave:
                Row(data, "Wave_Table.xlsx", "WaveSettings", "Setting", "Wave2").GetCell("Value").RawValue = "33";
                break;
            case Core9ApplyTable.Reward:
                Row(data, "Reward_Table.xlsx", "Reward", "RewardId", "AttackDamageFlatReward_Bronze")
                    .GetCell("RewardName").RawValue = "Changed Name";
                break;
            case Core9ApplyTable.GameConfig:
                Row(data, "GameConfig_Table.xlsx", "EconomySettings", "Setting", "CoinsPerWave")
                    .GetCell("Value").RawValue = "11";
                break;
            case Core9ApplyTable.Gem:
                Row(data, "Gem_Table.xlsx", "GemSettings", "Setting", "LeftMargin").GetCell("Value").RawValue = "2";
                break;
        }
    }

    private object[] GetRollbackValues(Core9ApplyTable table)
    {
        return table switch
        {
            Core9ApplyTable.Enemy => new object[] { _normalEnemy.AttackDamage, _normalEnemy.AttackRange },
            Core9ApplyTable.Core => new object[] { _coreAttackDamage.FlatIncreasePerLevel, _coreAttackDamage.BaseCost },
            Core9ApplyTable.Wave => new object[]
            {
                _waveSettings.Difficulty.InitialEnemyCounts[0], _waveSettings.Difficulty.InitialEnemyCounts[1]
            },
            Core9ApplyTable.Reward => new object[] { _globalReward.SelectionWeight, _globalReward.RewardName },
            Core9ApplyTable.GameConfig => new object[] { _economy.BaseCoins, _economy.CoinsPerWave },
            Core9ApplyTable.Gem => new object[] { _gems.MoveSpeed, _gems.LeftMargin },
            _ => Array.Empty<object>()
        };
    }

    private void ChangeFingerprintOnlyField(Core9ApplyTable table)
    {
        switch (table)
        {
            case Core9ApplyTable.Enemy:
                AddToSerializedNumber(_normalEnemy, "_attackRange", 1f);
                break;
            case Core9ApplyTable.Core:
                AddToSerializedNumber(_coreAttackDamage, "_baseCost", 1f);
                break;
            case Core9ApplyTable.Wave:
                AddToSerializedNumber(_waveSettings, "_randomSeed", 1f);
                break;
            case Core9ApplyTable.Reward:
                AddToSerializedNumber(_globalReward, "_selectionWeight", 0.1f);
                break;
            case Core9ApplyTable.GameConfig:
                AddToSerializedNumber(_economy, "_coinsPerWave", 1f);
                break;
            case Core9ApplyTable.Gem:
                AddToSerializedNumber(_gems, "_leftMargin", 1f);
                break;
        }
    }

    private object GetRepresentativeValue(Core9ApplyTable table)
    {
        return table switch
        {
            Core9ApplyTable.Enemy => _normalEnemy.AttackDamage,
            Core9ApplyTable.Core => _coreAttackDamage.FlatIncreasePerLevel,
            Core9ApplyTable.Wave => _waveSettings.Difficulty.InitialEnemyCounts[0],
            Core9ApplyTable.Reward => _globalReward.SelectionWeight,
            Core9ApplyTable.GameConfig => _economy.BaseCoins,
            Core9ApplyTable.Gem => _gems.MoveSpeed,
            _ => null
        };
    }

    private void AssertRepresentativeValue(Core9ApplyTable table)
    {
        object expected = table switch
        {
            Core9ApplyTable.Enemy => 2f,
            Core9ApplyTable.Core => 2f,
            Core9ApplyTable.Wave => 31,
            Core9ApplyTable.Reward => 2f,
            Core9ApplyTable.GameConfig => 1,
            Core9ApplyTable.Gem => 4f,
            _ => null
        };
        Assert.That(GetRepresentativeValue(table), Is.EqualTo(expected));
    }

    private ReferenceSnapshot CaptureReferences(Core9ApplyTable table)
    {
        return table switch
        {
            Core9ApplyTable.Enemy => new ReferenceSnapshot(
                () => _normalEnemy.Sprite,
                () => _normalEnemy.MovementDefinition,
                _normalEnemy.Sprite,
                _normalEnemy.MovementDefinition,
                _normalEnemy.MovementDefinition?.GetType()),
            Core9ApplyTable.Reward => new ReferenceSnapshot(
                () => _globalReward.Icon,
                () => _globalReward.RewardDefinition,
                _globalReward.Icon,
                _globalReward.RewardDefinition,
                _globalReward.RewardDefinition?.GetType()),
            Core9ApplyTable.Wave => new ReferenceSnapshot(
                () => _waveSettings.EnemyPhases[0].EnemyConfig,
                () => _startData.Balance.WaveGeneration,
                _waveSettings.EnemyPhases[0].EnemyConfig,
                _startData.Balance.WaveGeneration,
                null),
            Core9ApplyTable.Core => new ReferenceSnapshot(
                () => _startData.Towers.StartingTower,
                () => _startData.Towers,
                _startData.Towers.StartingTower,
                _startData.Towers,
                null),
            Core9ApplyTable.GameConfig => new ReferenceSnapshot(
                () => _startData.Towers.StartingTower,
                () => _startData.Balance.Economy,
                _startData.Towers.StartingTower,
                _startData.Balance.Economy,
                null),
            Core9ApplyTable.Gem => new ReferenceSnapshot(
                () => _startData.Balance,
                () => _startData.Balance.FlyingGems,
                _startData.Balance,
                _startData.Balance.FlyingGems,
                null),
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, null)
        };
    }

    private static DataTableRow Row(
        DataTableSet data,
        string workbook,
        string sheetName,
        string key,
        string value)
    {
        Assert.That(data.TryGetSheet(workbook, sheetName, out DataTableSheet sheet), Is.True);
        return sheet.Rows.Single(row => row.GetValue(key) == value);
    }

    private static DataTableSheet GetPrimarySheet(DataTableSet data, Core9ApplyTable table)
    {
        (string file, string sheet) = table switch
        {
            Core9ApplyTable.Enemy => ("Enemy_Table.xlsx", "Enemy"),
            Core9ApplyTable.Core => ("Core_Table.xlsx", "CoreGoldUpgrade"),
            Core9ApplyTable.Wave => ("Wave_Table.xlsx", "WaveEnemies"),
            Core9ApplyTable.Reward => ("Reward_Table.xlsx", "Reward"),
            Core9ApplyTable.GameConfig => ("GameConfig_Table.xlsx", "GameSettings"),
            Core9ApplyTable.Gem => ("Gem_Table.xlsx", "GemSettings"),
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, null)
        };
        Assert.That(data.TryGetSheet(file, sheet, out DataTableSheet result), Is.True);
        return result;
    }

    private static DataTableRow CloneRow(DataTableRow source, int rowNumber)
    {
        var cells = source.Cells.ToDictionary(
            pair => pair.Key,
            pair => new DataTableCell(
                pair.Value.Address,
                pair.Value.RawValue,
                pair.Value.Formula,
                pair.Value.Kind),
            StringComparer.Ordinal);
        return new DataTableRow(rowNumber, cells);
    }

    private static bool OwnsTable(Core9ApplyTable table, string tableName)
    {
        return table switch
        {
            Core9ApplyTable.Enemy => tableName is "Enemy" or "EnemySpecialStats",
            Core9ApplyTable.Core => tableName is "CoreGoldUpgrade" or "CoreSlotEffect",
            Core9ApplyTable.Wave => tableName is "WaveEnemies" or "WaveRules" or "WavePatterns" or "WaveSettings",
            Core9ApplyTable.Reward => tableName is "Reward" or "RewardSettings",
            Core9ApplyTable.GameConfig => tableName is "GameSettings" or "TowerCapacity" or "EconomySettings" or "PlayerExp",
            Core9ApplyTable.Gem => tableName == "GemSettings",
            _ => false
        };
    }

    private T Clone<T>(T source) where T : UnityEngine.Object
    {
        T clone = UnityEngine.Object.Instantiate(source);
        clone.hideFlags = HideFlags.HideAndDontSave;
        _clones.Add(clone);
        return clone;
    }

    private static void SetObjectReference(UnityEngine.Object target, string propertyPath, UnityEngine.Object value)
    {
        var serializedObject = new SerializedObject(target);
        serializedObject.FindProperty(propertyPath).objectReferenceValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetObjectReferenceList(
        UnityEngine.Object target,
        string propertyPath,
        IReadOnlyList<UnityEngine.Object> values)
    {
        var serializedObject = new SerializedObject(target);
        SerializedProperty property = serializedObject.FindProperty(propertyPath);
        property.arraySize = values.Count;

        for (int i = 0; i < values.Count; i++)
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];

        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void RemapObjectReferences(
        UnityEngine.Object target,
        IReadOnlyDictionary<UnityEngine.Object, UnityEngine.Object> replacements)
    {
        var serializedObject = new SerializedObject(target);
        SerializedProperty property = serializedObject.GetIterator();

        while (property.Next(true))
        {
            if (property.propertyType == SerializedPropertyType.ObjectReference &&
                property.objectReferenceValue != null &&
                replacements.TryGetValue(property.objectReferenceValue, out UnityEngine.Object replacement))
            {
                property.objectReferenceValue = replacement;
            }
        }

        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AddToSerializedNumber(UnityEngine.Object target, string propertyPath, float amount)
    {
        var serializedObject = new SerializedObject(target);
        SerializedProperty property = serializedObject.FindProperty(propertyPath);

        if (property.propertyType == SerializedPropertyType.Integer)
            property.intValue += Mathf.RoundToInt(amount);
        else
            property.floatValue += amount;

        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static float GetSerializedFloat(UnityEngine.Object target, string propertyPath)
    {
        var serializedObject = new SerializedObject(target);
        serializedObject.Update();
        return serializedObject.FindProperty(propertyPath).floatValue;
    }

    private static int GetSerializedInt(UnityEngine.Object target, string propertyPath)
    {
        var serializedObject = new SerializedObject(target);
        serializedObject.Update();
        return serializedObject.FindProperty(propertyPath).intValue;
    }

    private static string FormatIssues(DataTableReport report) => string.Join("\n", report.Issues
        .Where(issue => issue.Severity == DataTableIssueSeverity.Error)
        .Select(issue => $"{issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}"));

    private static string FormatIssues(DataTableApplyResult result) => string.Join("\n", result.Issues
        .Where(issue => issue.Severity == DataTableIssueSeverity.Error)
        .Select(issue => $"{issue.Table}/{issue.DataId}/{issue.PropertyName}: {issue.Message}"));

    private static string FormatChanges(DataTableReport report) => string.Join("\n", report.Entries
        .Where(entry => entry.Changed)
        .Select(entry => $"{entry.Table}/{entry.DataId}/{entry.PropertyName}: {entry.CurrentValue} -> {entry.ExcelValue}"));

    private static string FormatApplied(DataTableApplyResult result) => string.Join("\n", result.AppliedEntries
        .Select(entry => $"{entry.Table}/{entry.DataId}/{entry.PropertyName}: {entry.CurrentValue} -> {entry.ExcelValue}"));

    private sealed class ReferenceSnapshot
    {
        private readonly Func<UnityEngine.Object> _firstGetter;
        private readonly Func<object> _secondGetter;
        private readonly UnityEngine.Object _first;
        private readonly object _second;
        private readonly Type _secondType;

        public ReferenceSnapshot(
            Func<UnityEngine.Object> firstGetter,
            Func<object> secondGetter,
            UnityEngine.Object first,
            object second,
            Type secondType)
        {
            _firstGetter = firstGetter;
            _secondGetter = secondGetter;
            _first = first;
            _second = second;
            _secondType = secondType;
        }

        public void AssertUnchanged()
        {
            Assert.That(_firstGetter(), Is.SameAs(_first));
            Assert.That(_secondGetter(), Is.SameAs(_second));

            if (_secondType != null)
                Assert.That(_secondGetter()?.GetType(), Is.EqualTo(_secondType));
        }
    }
}
