using System;
using System.Collections.Generic;
using System.Reflection;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using TMPro;

public sealed class RewardAutomaticSelectionTests
{
    private readonly List<UnityEngine.Object> _createdObjects = new();
    private float _originalTimeScale;

    [SetUp]
    public void SetUp()
    {
        _originalTimeScale = Time.timeScale;
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = _originalTimeScale;

        for (int i = _createdObjects.Count - 1; i >= 0; i--)
        {
            if (_createdObjects[i] != null)
                UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
        }

        _createdObjects.Clear();
    }

    [Test]
    public void RewardSelectionSettings_DefaultTimeoutIsThirtyRealTimeSeconds()
    {
        var settings = new RewardSelectionSettings();

        Assert.That(settings.SelectionTimeoutSeconds, Is.EqualTo(30f));
        Assert.That(settings.TryValidate(out string error), Is.True, error);
    }

    [Test]
    public void ProductionRewardCatalog_UsesThirtySecondTimeout()
    {
        GameStartData startData = AssetDatabase.LoadAssetAtPath<GameStartData>(
            "Assets/Script/Game/GameStartData.asset");

        Assert.That(startData, Is.Not.Null);
        Assert.That(startData.Rewards.SelectionSettings.SelectionTimeoutSeconds, Is.EqualTo(30f));
    }

    [Test]
    public void RewardSelectionView_DisplaysRemainingSeconds()
    {
        GameObject viewObject = new GameObject("Reward View");
        GameObject textObject = new GameObject("Progress", typeof(RectTransform));
        _createdObjects.Add(viewObject);
        textObject.transform.SetParent(viewObject.transform, false);
        TMP_Text progressText = textObject.AddComponent<TextMeshProUGUI>();
        RewardSelectionView view = viewObject.AddComponent<RewardSelectionView>();
        SetField(view, "_selectionProgressText", progressText);

        view.Show(Array.Empty<RewardData>(), 1, 2);
        view.SetCountdown(17);

        Assert.That(progressText.text, Does.Contain("Reward Selection 1 / 2"));
        Assert.That(progressText.text, Does.Contain("Time Left: 17s"));
    }

    [Test]
    public void Countdown_ExpiresOnceAtThirtySeconds()
    {
        var countdown = new RewardSelectionCountdown();
        countdown.Start(30f);

        Assert.That(countdown.Tick(29.99f), Is.False);
        Assert.That(countdown.RemainingSeconds, Is.EqualTo(1));
        Assert.That(countdown.Tick(0.01f), Is.True);
        Assert.That(countdown.RemainingSeconds, Is.Zero);
        Assert.That(countdown.Tick(1f), Is.False);
    }

    [Test]
    public void Countdown_CancelPreventsAutomaticExpiry()
    {
        var countdown = new RewardSelectionCountdown();
        countdown.Start(30f);
        countdown.Tick(10f);
        countdown.Cancel();

        Assert.That(countdown.IsRunning, Is.False);
        Assert.That(countdown.Tick(30f), Is.False);
    }

    [Test]
    public void Countdown_UsesSameUnscaledDurationAtOneAndTwoTimesSpeed()
    {
        var oneTimes = new RewardSelectionCountdown();
        var twoTimes = new RewardSelectionCountdown();

        Time.timeScale = 1f;
        oneTimes.Start(30f);
        bool oneTimesExpired = oneTimes.Tick(30f);

        Time.timeScale = 2f;
        twoTimes.Start(30f);
        bool twoTimesExpired = twoTimes.Tick(30f);

        Assert.That(oneTimesExpired, Is.True);
        Assert.That(twoTimesExpired, Is.True);
    }

    [Test]
    public void AutomaticChoice_SelectsLowestRarity()
    {
        RewardData gold = CreateRewardData("Gold", RewardRarity.Gold, new AutomaticRewardState());
        RewardData bronze = CreateRewardData("Bronze", RewardRarity.Bronze, new AutomaticRewardState());
        RewardData silver = CreateRewardData("Silver", RewardRarity.Silver, new AutomaticRewardState());

        RewardData selected = RewardSelectionManager.FindAutomaticChoice(
            new[] { gold, bronze, silver });

        Assert.That(selected, Is.SameAs(bronze));
    }

    [Test]
    public void AutomaticChoice_UsesLeftmostCardWhenLowestRarityTies()
    {
        RewardData gold = CreateRewardData("Gold", RewardRarity.Gold, new AutomaticRewardState());
        RewardData leftBronze = CreateRewardData("Left Bronze", RewardRarity.Bronze, new AutomaticRewardState());
        RewardData rightBronze = CreateRewardData("Right Bronze", RewardRarity.Bronze, new AutomaticRewardState());

        Assert.That(
            RewardSelectionManager.FindAutomaticChoice(new[] { gold, leftBronze, rightBronze }),
            Is.SameAs(leftBronze));
        Assert.That(
            RewardSelectionManager.FindAutomaticChoice(new[] { rightBronze, gold, leftBronze }),
            Is.SameAs(rightBronze));
    }

    [Test]
    public void AutomaticApply_UsesAutomaticRewardPath()
    {
        var state = new AutomaticRewardState();
        RewardData rewardData = CreateRewardData("Automatic", RewardRarity.Bronze, state);
        RewardSelectionManager manager = CreateManager(new[] { rewardData });
        RewardData choice = manager.CreateChoices(1)[0];

        bool applied = manager.ApplyAsync(choice, true).GetAwaiter().GetResult();

        Assert.That(applied, Is.True);
        Assert.That(state.AutomaticApplyCount, Is.EqualTo(1));
        Assert.That(state.ManualApplyCount, Is.Zero);
    }

    [Test]
    public void ConcurrentSelectionBoundary_AppliesRewardOnlyOnce()
    {
        var state = new AutomaticRewardState(blockUntilReleased: true);
        RewardData rewardData = CreateRewardData("Boundary", RewardRarity.Bronze, state);
        RewardSelectionManager manager = CreateManager(new[] { rewardData });
        RewardData choice = manager.CreateChoices(1)[0];

        UniTask<bool> first = manager.ApplyAsync(choice, true);
        bool second = manager.ApplyAsync(choice, true).GetAwaiter().GetResult();
        state.Release();

        Assert.That(second, Is.False);
        Assert.That(first.GetAwaiter().GetResult(), Is.True);
        Assert.That(state.AutomaticApplyCount, Is.EqualTo(1));
    }

    [Test]
    public void GameManager_ThirtySecondExpiryAutomaticallyAppliesAndCompletesSelection()
    {
        var state = new AutomaticRewardState();
        RewardData rewardData = CreateRewardData("Timed", RewardRarity.Bronze, state);
        using GameManagerTestContext context = CreateGameManagerContext(rewardData);
        bool committedAutomatically = false;
        context.GameManager.RewardSelectionCommitted += (_, automatically) =>
            committedAutomatically = automatically;

        InvokePrivate(context.GameManager, "ShowNextRewardSelection");
        Assert.That(context.GameStateManager.CurrentState, Is.EqualTo(GameState.RewardSelection));
        Assert.That(context.GameManager.RewardSelectionRemainingSeconds, Is.EqualTo(30));

        InvokePrivate(context.GameManager, "UpdateRewardSelection", 30f);

        Assert.That(state.AutomaticApplyCount, Is.EqualTo(1));
        Assert.That(state.ManualApplyCount, Is.Zero);
        Assert.That(committedAutomatically, Is.True);
        Assert.That(context.PlayerProgression.PendingRewardCount, Is.Zero);
        Assert.That(context.GameStateManager.CurrentState, Is.EqualTo(GameState.Rearrangement));
    }

    [Test]
    public void GameManager_ManualSelectionBeforeExpiryCancelsAutomaticSelection()
    {
        var state = new AutomaticRewardState();
        RewardData rewardData = CreateRewardData("Manual", RewardRarity.Bronze, state);
        using GameManagerTestContext context = CreateGameManagerContext(rewardData);
        InvokePrivate(context.GameManager, "ShowNextRewardSelection");
        RewardData choice = context.RewardSelectionManager.CurrentChoices[0];

        context.GameManager.SelectRewardAsync(choice).GetAwaiter().GetResult();
        InvokePrivate(context.GameManager, "UpdateRewardSelection", 30f);

        Assert.That(state.ManualApplyCount, Is.EqualTo(1));
        Assert.That(state.AutomaticApplyCount, Is.Zero);
        Assert.That(context.PlayerProgression.PendingRewardCount, Is.Zero);
        Assert.That(context.GameStateManager.CurrentState, Is.EqualTo(GameState.Rearrangement));
    }

    [Test]
    public void GameManager_FailedAutomaticPlacementWarnsAndCompletesSelection()
    {
        var state = new AutomaticRewardState(result: false);
        RewardData rewardData = CreateRewardData("Unavailable", RewardRarity.Bronze, state);
        using GameManagerTestContext context = CreateGameManagerContext(rewardData);
        InvokePrivate(context.GameManager, "ShowNextRewardSelection");
        RewardData choice = context.RewardSelectionManager.CurrentChoices[0];

        LogAssert.Expect(
            LogType.Warning,
            "Automatic reward placement failed for 'Unavailable' " +
            "(Failed to apply reward: Unavailable). " +
            "The selection is consumed without choosing another reward.");
        context.GameManager.SelectRewardAsync(choice, true).GetAwaiter().GetResult();

        Assert.That(state.AutomaticApplyCount, Is.EqualTo(1));
        Assert.That(context.PlayerProgression.PendingRewardCount, Is.Zero);
        Assert.That(context.GameStateManager.CurrentState, Is.EqualTo(GameState.Rearrangement));
    }

    [Test]
    public void TowerPlacementPriority_UsesCenterFirstSequenceAndSkipsOccupiedSlots()
    {
        var board = new CoreBoard();
        int[] expected = { 5, 6, 4, 8, 2, 1, 3, 7, 9 };

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.That(board.TryFindPlacementSlot(out CoreSlot slot), Is.True);
            Assert.That(slot.SlotNumber, Is.EqualTo(expected[i]));

            GameObject towerObject = new GameObject($"Tower {i}");
            _createdObjects.Add(towerObject);
            Assert.That(slot.TryPlaceTower(towerObject.AddComponent<Tower>()), Is.True);
        }

        Assert.That(board.TryFindPlacementSlot(out _), Is.False);
        Assert.That(typeof(IAutomaticReward).IsAssignableFrom(typeof(NewTowerReward)), Is.True);
    }

    [Test]
    public void SinglePattern_SkipsEverySlotWithExistingEnhancement()
    {
        CoreManager coreManager = CreateCoreManager();
        CoreSlotPatternData pattern = LoadPattern("SinglePattern.asset");
        CoreSlotEffect blocker = CreateEffect("blocker", 99);
        CoreSlotEffect rewardEffect = CreateEffect("reward", 99);

        Assert.That(coreManager.TryAddSlotEffects(new[] { 5 }, new[] { blocker }), Is.True);
        Assert.That(coreManager.TryAddSlotEffects(new[] { 6 }, new[] { blocker }), Is.True);
        var targets = new List<int>();

        Assert.That(
            CoreSlotAutomaticPlacement.TryApply(coreManager, pattern, new[] { rewardEffect }, targets),
            Is.True);
        CollectionAssert.AreEqual(new[] { 4 }, targets);
        Assert.That(GetEffects(coreManager, 4), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 5), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 6), Has.Count.EqualTo(1));
    }

    [TestCase("LShapePattern.asset", new[] { 5, 8, 6 })]
    [TestCase("ReverseLShapePattern.asset", new[] { 5, 6, 3 })]
    [TestCase("CrossPattern.asset", new[] { 5, 4, 6, 2, 8 })]
    [TestCase("DiagonalCrossPattern.asset", new[] { 5, 1, 3, 7, 9 })]
    public void MultiSlotPattern_UsesFixedCenterAnchorAndOriginalOffsets(
        string assetName,
        int[] expectedSlots)
    {
        CoreManager coreManager = CreateCoreManager();
        CoreSlotPatternData pattern = LoadPattern(assetName);
        var targets = new List<int>();

        Assert.That(
            CoreSlotAutomaticPlacement.TryApply(
                coreManager,
                pattern,
                new[] { CreateEffect("reward", 99) },
                targets),
            Is.True);
        CollectionAssert.AreEqual(expectedSlots, targets);
    }

    [Test]
    public void ThreeSlotPattern_InvalidTargetSkipsOnlyThatSlot()
    {
        CoreManager coreManager = CreateCoreManager();
        CoreSlotPatternData pattern = LoadPattern("LShapePattern.asset");
        CoreSlotEffect existing = CreateEffect("limited", 1);
        CoreSlotEffect rewardEffect = CreateEffect("limited", 1);
        Assert.That(coreManager.TryAddSlotEffects(new[] { 6 }, new[] { existing }), Is.True);
        var targets = new List<int>();

        Assert.That(
            CoreSlotAutomaticPlacement.TryApply(coreManager, pattern, new[] { rewardEffect }, targets),
            Is.True);
        CollectionAssert.AreEqual(new[] { 5, 8 }, targets);
        Assert.That(GetEffects(coreManager, 5), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 8), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 6), Has.Count.EqualTo(1));
    }

    [Test]
    public void FiveSlotPattern_CenterInvalidAppliesOtherFourSlots()
    {
        CoreManager coreManager = CreateCoreManager();
        CoreSlotPatternData pattern = LoadPattern("CrossPattern.asset");
        CoreSlotEffect existing = CreateEffect("limited", 1);
        CoreSlotEffect rewardEffect = CreateEffect("limited", 1);
        Assert.That(coreManager.TryAddSlotEffects(new[] { 5 }, new[] { existing }), Is.True);
        var targets = new List<int>();

        Assert.That(
            CoreSlotAutomaticPlacement.TryApply(coreManager, pattern, new[] { rewardEffect }, targets),
            Is.True);
        CollectionAssert.AreEqual(new[] { 4, 6, 2, 8 }, targets);
        Assert.That(GetEffects(coreManager, 5), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 4), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 6), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 2), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 8), Has.Count.EqualTo(1));
    }

    [Test]
    public void FiveSlotPattern_TwoInvalidSlotsApplyRemainingThreeSlots()
    {
        CoreManager coreManager = CreateCoreManager();
        CoreSlotPatternData pattern = LoadPattern("CrossPattern.asset");
        CoreSlotEffect existing = CreateEffect("limited", 1);
        CoreSlotEffect rewardEffect = CreateEffect("limited", 1);
        Assert.That(coreManager.TryAddSlotEffects(new[] { 5, 2 }, new[] { existing }), Is.True);
        var targets = new List<int>();

        Assert.That(
            CoreSlotAutomaticPlacement.TryApply(coreManager, pattern, new[] { rewardEffect }, targets),
            Is.True);
        CollectionAssert.AreEqual(new[] { 4, 6, 8 }, targets);
        Assert.That(GetEffects(coreManager, 5), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 2), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 4), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 6), Has.Count.EqualTo(1));
        Assert.That(GetEffects(coreManager, 8), Has.Count.EqualTo(1));
    }

    [Test]
    public void MultiSlotPattern_AllTargetsInvalidAppliesNothing()
    {
        CoreManager coreManager = CreateCoreManager();
        CoreSlotPatternData pattern = LoadPattern("CrossPattern.asset");
        CoreSlotEffect existing = CreateEffect("limited", 1);
        CoreSlotEffect rewardEffect = CreateEffect("limited", 1);
        int[] patternSlots = { 5, 4, 6, 2, 8 };
        Assert.That(coreManager.TryAddSlotEffects(patternSlots, new[] { existing }), Is.True);
        var targets = new List<int>();

        Assert.That(
            CoreSlotAutomaticPlacement.TryApply(coreManager, pattern, new[] { rewardEffect }, targets),
            Is.False);
        Assert.That(targets, Is.Empty);

        foreach (int slotNumber in patternSlots)
            Assert.That(GetEffects(coreManager, slotNumber), Has.Count.EqualTo(1));
    }

    [Test]
    public void ManualCorePlacement_RemainsAvailableWhenFixedCenterAutomaticPlacementIsInvalid()
    {
        CoreManager coreManager = CreateCoreManager();
        CoreSlotPatternData pattern = LoadPattern("LShapePattern.asset");
        CoreSlotEffect existing = CreateEffect("limited", 1);
        CoreSlotEffect rewardEffect = CreateEffect("limited", 1);
        Assert.That(coreManager.TryAddSlotEffects(new[] { 5, 8, 6 }, new[] { existing }), Is.True);

        GameObject controllerObject = new GameObject("Core Slot Selection Controller");
        _createdObjects.Add(controllerObject);
        CoreSlotEnhancementSelectionController controller =
            controllerObject.AddComponent<CoreSlotEnhancementSelectionController>();
        SetField(controller, "_coreManager", coreManager);

        Assert.That(controller.HasValidAutomaticPlacement(pattern, new[] { rewardEffect }), Is.False);
        Assert.That(controller.HasValidPlacement(pattern, new[] { rewardEffect }), Is.True);
    }

    private RewardSelectionManager CreateManager(IReadOnlyList<RewardData> rewards)
    {
        return new RewardSelectionManager(
            rewards,
            new RewardDependencies(null, null, null),
            new RewardSelectionSettings(),
            new System.Random(1));
    }

    private GameManagerTestContext CreateGameManagerContext(RewardData rewardData)
    {
        RewardSelectionManager rewardSelectionManager = CreateManager(new[] { rewardData });
        var gameStateManager = new GameStateManager();
        PlayerLevelData levelData = ScriptableObject.CreateInstance<PlayerLevelData>();
        WaveGenerationSettings waveSettings = ScriptableObject.CreateInstance<WaveGenerationSettings>();
        _createdObjects.Add(levelData);
        _createdObjects.Add(waveSettings);
        var playerProgression = new PlayerProgression(levelData);
        SetAutoProperty(playerProgression, "PendingRewardCount", 1);
        var wavePlanGenerator = (WavePlanGenerator)System.Runtime.Serialization.FormatterServices
            .GetUninitializedObject(typeof(WavePlanGenerator));
        var towerManager = (TowerManager)System.Runtime.Serialization.FormatterServices
            .GetUninitializedObject(typeof(TowerManager));
        var gameManager = new GameManager(
            gameStateManager,
            null,
            rewardSelectionManager,
            wavePlanGenerator,
            waveSettings,
            playerProgression,
            towerManager);
        return new GameManagerTestContext(
            gameManager,
            gameStateManager,
            rewardSelectionManager,
            playerProgression);
    }

    private RewardData CreateRewardData(
        string name,
        RewardRarity rarity,
        AutomaticRewardState state)
    {
        RewardData rewardData = ScriptableObject.CreateInstance<RewardData>();
        _createdObjects.Add(rewardData);
        SetField(rewardData, "_rewardName", name);
        SetField(rewardData, "_rarity", rarity);
        SetField(rewardData, "_selectionWeight", 1f);
        SetField(rewardData, "_rewardDefinition", new AutomaticRewardDefinition(state));
        return rewardData;
    }

    private static CoreManager CreateCoreManager()
    {
        return new CoreManager(new CoreBoard());
    }

    private static CoreSlotPatternData LoadPattern(string assetName)
    {
        CoreSlotPatternData pattern = AssetDatabase.LoadAssetAtPath<CoreSlotPatternData>(
            $"Assets/Script/Core/Enhancement/{assetName}");
        Assert.That(pattern, Is.Not.Null, assetName);
        return pattern;
    }

    private static CoreSlotEffect CreateEffect(string effectId, int maxStackCount)
    {
        return new StatCoreSlotEffect(
            effectId,
            maxStackCount,
            Color.white,
            0,
            TowerStatType.AttackDamage,
            StatModifierType.Flat,
            1f,
            100f);
    }

    private static IReadOnlyList<CoreSlotEffect> GetEffects(CoreManager coreManager, int slotNumber)
    {
        Assert.That(coreManager.TryGetSlotEffects(slotNumber, out IReadOnlyList<CoreSlotEffect> effects), Is.True);
        return effects;
    }

    private static void SetField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, fieldName);
        field.SetValue(target, value);
    }

    private static void SetAutoProperty(object target, string propertyName, object value)
    {
        SetField(target, $"<{propertyName}>k__BackingField", value);
    }

    private static void InvokePrivate(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, methodName);
        method.Invoke(target, arguments);
    }

    [Serializable]
    private sealed class AutomaticRewardDefinition : RewardDefinition
    {
        private readonly AutomaticRewardState _state;

        public AutomaticRewardDefinition(AutomaticRewardState state)
        {
            _state = state;
        }

        public override IReward CreateReward(RewardDependencies dependencies)
        {
            return new AutomaticTestReward(_state);
        }
    }

    private sealed class AutomaticRewardState
    {
        private readonly UniTaskCompletionSource<bool> _completionSource;
        private readonly bool _result;

        public int ManualApplyCount { get; set; }
        public int AutomaticApplyCount { get; set; }

        public AutomaticRewardState(bool blockUntilReleased = false, bool result = true)
        {
            _result = result;

            if (blockUntilReleased)
                _completionSource = new UniTaskCompletionSource<bool>();
        }

        public UniTask<bool> GetResult()
        {
            return _completionSource != null
                ? _completionSource.Task
                : UniTask.FromResult(_result);
        }

        public void Release()
        {
            _completionSource?.TrySetResult(true);
        }
    }

    private sealed class AutomaticTestReward : IAutomaticReward
    {
        private readonly AutomaticRewardState _state;

        public AutomaticTestReward(AutomaticRewardState state)
        {
            _state = state;
        }

        public bool CanApply() => true;

        public UniTask<bool> ApplyAsync()
        {
            _state.ManualApplyCount++;
            return _state.GetResult();
        }

        public UniTask<bool> ApplyAutomaticallyAsync()
        {
            _state.AutomaticApplyCount++;
            return _state.GetResult();
        }
    }

    private sealed class GameManagerTestContext : IDisposable
    {
        public GameManager GameManager { get; }
        public GameStateManager GameStateManager { get; }
        public RewardSelectionManager RewardSelectionManager { get; }
        public PlayerProgression PlayerProgression { get; }

        public GameManagerTestContext(
            GameManager gameManager,
            GameStateManager gameStateManager,
            RewardSelectionManager rewardSelectionManager,
            PlayerProgression playerProgression)
        {
            GameManager = gameManager;
            GameStateManager = gameStateManager;
            RewardSelectionManager = rewardSelectionManager;
            PlayerProgression = playerProgression;
        }

        public void Dispose()
        {
            GameManager.Dispose();
        }
    }
}
