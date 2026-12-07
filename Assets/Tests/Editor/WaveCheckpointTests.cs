using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.UI;

public sealed class WaveCheckpointTests
{
    private GameStartData _data;
    private WaveCheckpointCatalog _catalog;
    private WaveCheckpointRules _rules;

    [SetUp]
    public void SetUp()
    {
        _data = AssetDatabase.LoadAssetAtPath<GameStartData>("Assets/Script/Game/GameStartData.asset");
        _catalog = new WaveCheckpointCatalog(_data);
        _rules = _data.Balance.WaveGeneration.Checkpoints;
    }

    [TestCase(19, new[] { 1 })]
    [TestCase(20, new[] { 1, 10 })]
    [TestCase(29, new[] { 1, 10 })]
    [TestCase(30, new[] { 1, 10, 20 })]
    [TestCase(36, new[] { 1, 10, 20 })]
    [TestCase(39, new[] { 1, 10, 20 })]
    [TestCase(40, new[] { 1, 10, 20, 30 })]
    public void BaseCheckpoints_FollowHighestReachedWave(int highest, int[] unlocked)
    {
        Assert.That(_rules.GetUnlockedWaves(highest), Is.EqualTo(unlocked));
        Assert.That(_rules.TryGetNextLocked(highest, out int next, out int required), Is.True);
        Assert.That(_rules.IsUnlocked(next, required - 1), Is.False);
        Assert.That(_rules.IsUnlocked(next, required), Is.True);
        Assert.That(_rules.IsUnlocked(900, 910), Is.True);
    }

    [TestCase(200d, 39, 20)]
    [TestCase(229.999999d, 39, 22)]
    [TestCase(230d, 39, 23)]
    [TestCase(250d, 39, 25)]
    [TestCase(290d, 39, 29)]
    [TestCase(500d, 39, 29)]
    [TestCase(500d, 36, 26)]
    public void ExtraCheckpoints_UseLinearRawCpAndHighestWaveLimit(double cp, int highest, int last)
    {
        var store = new MemoryStore();
        for (int wave = 10; wave <= 29; wave++)
            store.Save(wave, Entry(wave, wave == 20 ? 200d : null));

        var selection = WaveCheckpointSelection.ForTesting(_rules, Highest(highest), store, _catalog, () => cp);
        Assert.That(selection.GetOptions().Where(option => option.Status == WaveStartStatus.Available).Max(option => option.Wave),
            Is.EqualTo(last));
        Assert.That(selection.CanStart(1), Is.True);
        Assert.That(selection.CanStart(10), Is.True);
        Assert.That(selection.CanStart(30), Is.False);
        for (int wave = 21; wave <= 29; wave++)
            Assert.That(_rules.GetRequiredCombatPower(200d, wave), Is.EqualTo(200 + (wave - 20) * 10));
    }

    [Test]
    public void Checkpoints_RequireValidSavesAndBaseHasNoCpRestriction()
    {
        var store = new MemoryStore();
        var selection = WaveCheckpointSelection.ForTesting(_rules, Highest(39), store, _catalog, () => 1d);
        Assert.That(selection.CanStart(20), Is.False);

        store.Save(20, Entry(20));
        store.Save(21, Entry(21));
        Assert.That(selection.CanStart(20), Is.True);
        Assert.That(selection.CanStart(21), Is.False);
        store.Load(20).Snapshot.Towers[0].Id = "MissingTower";
        Assert.That(selection.CanStart(20), Is.False);

        store.Save(20, Entry(20, 200d));
        double cp = 209.999d;
        var next = WaveCheckpointSelection.ForTesting(_rules, Highest(39), store, _catalog, () => cp);
        Assert.That(next.CanStart(21), Is.False);
        cp = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(210d) - 1);
        Assert.That(next.CanStart(21), Is.False);
        cp = 210d;
        Assert.That(next.CanStart(21), Is.True);
    }

    [Test]
    public void Journal_MaturesEachWaveOnlyWithinTheSameRunAndKeepsTheBaseline()
    {
        var store = new MemoryStore();
        double cp = 200d;
        var journal = new WaveCheckpointJournal(_rules, store, _catalog, () => cp);
        for (int wave = 10; wave <= 30; wave++)
            journal.Record(wave, wave - 1, w => Snapshot(w, 33));
        Assert.That(store.Load(20).Snapshot.Gold, Is.EqualTo(33));
        Assert.That(store.Load(20).BaselineCp, Is.EqualTo(200d));
        Assert.That(store.Load(21), Is.Null);
        Assert.That(journal.PendingCount, Is.EqualTo(10));

        cp = 500d;
        journal.Record(31, 30, w => Snapshot(w, 33));
        Assert.That(store.Load(21).Snapshot.Gold, Is.EqualTo(33));

        var otherRun = new WaveCheckpointJournal(_rules, store, _catalog, () => cp);
        for (int wave = 20; wave <= 29; wave++)
            otherRun.Record(wave, 39, w => Snapshot(w, 66));
        Assert.That(store.Load(20).Snapshot.Gold, Is.EqualTo(33));
        otherRun.Record(30, 39, w => Snapshot(w, 66));
        Assert.That(store.Load(20).Snapshot.Gold, Is.EqualTo(66));
        Assert.That(store.Load(20).BaselineCp, Is.EqualTo(200d));
    }

    [Test]
    public void Journal_MigratesAnExistingRecordAtFirstVerifiedBaseSnapshot()
    {
        var store = new MemoryStore();
        var journal = new WaveCheckpointJournal(_rules, store, _catalog, () => 233.125d);
        journal.Record(30, 80, w => Snapshot(w));
        Assert.That(store.Load(20), Is.Null);

        journal = new WaveCheckpointJournal(_rules, store, _catalog, () => 233.125d);
        for (int wave = 20; wave <= 30; wave++)
            journal.Record(wave, 80, w => Snapshot(w));
        Assert.That(store.Load(20).BaselineCp, Is.EqualTo(233.125d));
        Assert.That(store.Load(20).Snapshot.Wave, Is.EqualTo(20));
    }

    [Test]
    public void FileCheckpoint_ReloadsGrowthAndRejectsCorruptionOrMissingFields()
    {
        string directory = Path.Combine(Path.GetTempPath(), "Core9-Checkpoint-" + Guid.NewGuid());
        try
        {
            var files = new WaveCheckpointFileStore(directory);
            Assert.That(files.Save(20, Entry(20, 201.12345)), Is.True);
            var reloaded = new WaveCheckpointFileStore(directory);
            Assert.That(reloaded.Load(20).BaselineCp, Is.EqualTo(201.12345d));
            Assert.That(_catalog.IsValid(20, reloaded.Load(20).Snapshot, out _), Is.True);
            Assert.That(files.Save(20, Entry(20, 299)), Is.True);
            Assert.That(reloaded.Load(20).BaselineCp, Is.EqualTo(299d));
            var invalid = Entry(20);
            invalid.Snapshot.Towers = null;
            Assert.That(files.Save(20, invalid), Is.False);
            Assert.That(reloaded.Load(20).BaselineCp, Is.EqualTo(299d));

            string path = Path.Combine(directory, "20.json");
            string original = File.ReadAllText(path);
            var incomplete = JObject.Parse(original.Substring(original.IndexOf('\n') + 1));
            ((JObject)incomplete["Snapshot"]).Remove("Towers");
            string json = incomplete.ToString(Formatting.None);
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-", "");
            File.WriteAllText(path, hash + "\n" + json);
            Assert.That(reloaded.Load(20), Is.Null);
            File.WriteAllText(path, "{cutOff");
            Assert.That(reloaded.Load(20), Is.Null);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public void RunWaves_DoNotCountSkippedWavesOrDuplicateClears()
    {
        var run = new WaveRunProgress(20);
        Assert.That(run.PlayedWaveCount, Is.Zero);
        run.Begin();
        run.RecordClear();
        run.RecordClear();
        run.Advance();
        Assert.That((run.ReachedWave, run.PlayedWaveCount, run.ClearedWaveCount), Is.EqualTo((21, 2, 1)));
    }

    [TestCase(1, 4, 0)]
    [TestCase(1, 30, 150)]
    [TestCase(20, 20, 0)]
    [TestCase(20, 23, 0)]
    [TestCase(20, 24, 25)]
    [TestCase(20, 30, 55)]
    [TestCase(30, 50, 105)]
    public void Currency_UsesWavesEnteredAndKeepsEarlyExitPenalty(int start, int reached, int coins)
    {
        var policy = new GameEndRewardPolicy(_data.Balance.Economy);
        Assert.That(policy.CalculateRunCurrencyReward(start, reached), Is.EqualTo(coins));
        Assert.That(policy.CalculateEarlyExitRunReward(start, reached, _data.Balance.Economy.EarlyExitCoinsPenaltyRate)
            .ReceivedCoins, Is.EqualTo(coins * 4 / 5));
        Assert.That(policy.CalculateScore(0), Is.Zero);
    }

    [Test]
    public void LobbyPopup_UsesTheSameStartCatalogAsBattleAndStartsClosed()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Lobby.unity");
        try
        {
            var controller = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<LobbySceneController>(true)).Single();
            var serialized = new SerializedObject(controller);
            var view = (WaveStartView)serialized.FindProperty("_waveStartView").objectReferenceValue;

            Assert.That(serialized.FindProperty("_gameStartData").objectReferenceValue, Is.SameAs(_data));
            Assert.That(view.IsConfigured, Is.True);
            Assert.That(view.IsVisible, Is.False);
            Assert.That(view.GetComponentInChildren<TMP_Dropdown>(true).template.GetComponent<ScrollRect>(), Is.Not.Null);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static HighestWaveProgress Highest(int wave)
    {
        var result = new HighestWaveProgress(new AccountProgressionTests.MemoryHighestWaveStore());
        result.RecordReachedWave(wave);
        return result;
    }

    private static WaveCheckpointEntry Entry(int wave, double? baseline = null) =>
        new() { BaselineCp = baseline, Snapshot = Snapshot(wave) };

    private static WaveCheckpointSnapshot Snapshot(int wave, int gold = 0) => new()
    {
        Wave = wave, Gold = gold, PlayerLevel = 1, RewardRandomState = 1,
        Towers = new[] { new WaveCheckpointTower { Id = "Basic", Slot = 1, HpRatio = 0.5f,
            GoldLevels = Array.Empty<WaveCheckpointLevel>(), GoldModifiers = Array.Empty<WaveCheckpointModifier>(),
            SlotTimers = Array.Empty<float>() } },
        Slots = Array.Empty<WaveCheckpointSlot>(), CoreGold = Array.Empty<WaveCheckpointLevel>(),
        CoreGoldModifiers = Array.Empty<WaveCheckpointModifier>(), TowerTypes = Array.Empty<WaveCheckpointLevel>(),
        GlobalRewards = Array.Empty<WaveCheckpointModifier>(), Rewards = Array.Empty<WaveCheckpointLevel>(),
        Projectiles = Array.Empty<WaveCheckpointProjectile>(), Lasers = Array.Empty<WaveCheckpointLaser>()
    };

    private sealed class MemoryStore : IWaveCheckpointStore
    {
        private readonly Dictionary<int, WaveCheckpointEntry> _entries = new();
        public WaveCheckpointEntry Load(int wave) => _entries.TryGetValue(wave, out var entry) ? entry : null;
        public bool Save(int wave, WaveCheckpointEntry entry)
        {
            _entries[wave] = entry;
            return true;
        }
    }
}
