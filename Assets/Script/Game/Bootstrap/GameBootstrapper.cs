
using System;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;
using UnityEngine;

public sealed class GameBootstrapper : SceneBootstrapper
{
    [SerializeField] private GameStartData _gameStartData;
    [SerializeField] private CoreLayout _coreLayout;
    [SerializeField] private Camera _mainCamera;
    [SerializeField] private Transform _objectPoolsRoot;
    [SerializeField] private RectTransform _combatTextRoot;
    [SerializeField] private BattleSettingsView _settingsView;
    [SerializeField] private BattleExitConfirmationView _exitConfirmationView;
    [SerializeField] private BattleSettingsInput _settingsInput;
    [SerializeField] private RewardSelectionView _rewardSelectionView;
    [SerializeField] private CoreRearrangementView _rearrangementView;
    [SerializeField] private WaveHUDView _waveHUDView;
    [SerializeField] private GoldHUDView _goldHUDView;
    [SerializeField] private CoinsHUDView _coinsHUDView;
    [SerializeField] private ScoreHUDView _scoreHUDView;
    [SerializeField] private RewardHUDView _rewardHUDView;
    [SerializeField] private CoreGoldUpgradeView _coreGoldUpgradeView;
    [SerializeField] private TowerGoldUpgradeView _towerGoldUpgradeView;
    [SerializeField] private GameSpeedView _gameSpeedView;
    [SerializeField] private PreparationAutoSkipView _preparationAutoSkipView;
    [Header("Flying Gems")]
    [SerializeField] private FlyingGem _flyingGemPrefab;
    [SerializeField] private Transform _flyingGemPoolRoot;
    [SerializeField] private float _enemySpawnMargin = 1f;
    [SerializeField, Min(0f)] private float _battleStartDelay = 1f;

    private RewardSelectionPresenter _rewardSelectionPresenter;
    private CoreRearrangementPresenter _rearrangementPresenter;
    private WaveHUDPresenter _waveHUDPresenter;
    private GoldHUDPresenter _goldHUDPresenter;
    private CoinsHUDPresenter _coinsHUDPresenter;
    private ScoreHUDPresenter _scoreHUDPresenter;
    private RewardHUDPresenter _rewardHUDPresenter;
    private CoreGoldUpgradePresenter _coreGoldUpgradePresenter;
    private TowerGoldUpgradePresenter _towerGoldUpgradePresenter;
    private TowerGoldUpgradeManager _towerGoldUpgradeManager;
    private TowerSelectionManager _towerSelectionManager;
    private TowerManager _towerManager;
    private GameManager _gameManager;
    private HighestWaveProgress _highestWaveProgress;
    private Action<int> _recordWave;
    private WaveCheckpointBattle _checkpointBattle;
    private GameEndPresenter _gameEndPresenter;
    private GameEndFlowManager _gameEndFlowManager;
    private GameTimePauseService _gameTimePauseService;
    private GameSpeedPresenter _gameSpeedPresenter;
    private PreparationAutoSkipPresenter _preparationAutoSkipPresenter;
    private BattleSettingsPresenter _settingsPresenter;
    private RunScoreCounter _runScoreCounter;
    private FlyingGemService _flyingGemService;

    private GoldManager _goldManager;
    private EnemyGoldRewardService _enemyGoldRewardService;
    private EnemyExperienceRewardService _enemyExperienceRewardService;
    private EnemyDeathBehaviorService _deathBehaviorService;

    protected override async UniTask ComposeAsync()
    {
        Time.timeScale = 1f;
        int startWave = SceneTransition.Instance?.ConsumeBattleStartWave() ?? 1;

        if (_gameStartData == null)
        {
            Debug.LogError("GameStartData is missing.", this);
            return;
        }

        EnemyCatalog enemyCatalog = _gameStartData.Enemies;
        TowerCatalog towerCatalog = _gameStartData.Towers;
        RewardCatalog rewardCatalog = _gameStartData.Rewards;
        BalanceCatalog balanceCatalog = _gameStartData.Balance;

        if (enemyCatalog == null || towerCatalog == null || rewardCatalog == null ||
            balanceCatalog == null || towerCatalog.PersistentUpgrades == null)
        {
            Debug.LogError("GameStartData catalogs are incomplete.", this);
            return;
        }

        CoreBoundary coreBoundary = _coreLayout.GetComponentInChildren<CoreBoundary>();
        CoreVisual coreVisual = _coreLayout.GetComponentInChildren<CoreVisual>();
        if (coreBoundary == null || coreVisual == null)
        {
            Debug.LogError("CoreBoundary 또는 CoreVisual을 찾을 수 없습니다.", this);
            return;
        }

        if (_objectPoolsRoot == null || _combatTextRoot == null || _settingsView == null || !_settingsView.IsConfigured ||
            _exitConfirmationView == null || !_exitConfirmationView.IsConfigured ||
            _settingsInput == null || _rewardSelectionView == null || _rearrangementView == null || !_rearrangementView.IsConfigured ||
            _waveHUDView == null ||
            _goldHUDView == null || !_goldHUDView.IsConfigured ||
            _coinsHUDView == null || !_coinsHUDView.IsConfigured ||
            _scoreHUDView == null || !_scoreHUDView.IsConfigured ||
            _rewardHUDView == null || _coreGoldUpgradeView == null ||
            _towerGoldUpgradeView == null || !_coreGoldUpgradeView.IsConfigured ||
            !_towerGoldUpgradeView.IsConfigured || _gameSpeedView == null || !_gameSpeedView.IsConfigured ||
            _preparationAutoSkipView == null || !_preparationAutoSkipView.IsConfigured ||
            _flyingGemPrefab == null || !_flyingGemPrefab.IsConfigured ||
            _flyingGemPoolRoot == null || balanceCatalog.FlyingGems == null ||
            balanceCatalog.PlayerLevels == null || balanceCatalog.Economy == null)
        {
            Debug.LogError("게임 UI 참조가 설정되지 않았습니다.", this);
            return;
        }

        if (balanceCatalog.WaveGeneration == null)
        {
            Debug.LogError("WaveGenerationSettings가 설정되지 않았습니다.", this);
            return;
        }

        WavePlanGenerator wavePlanGenerator;

        try
        {
            wavePlanGenerator = new WavePlanGenerator(balanceCatalog.WaveGeneration, enemyCatalog);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, balanceCatalog.WaveGeneration);
            return;
        }

        Canvas.ForceUpdateCanvases();
        var combatBoundsProvider = new CombatBoundsProvider(
            _mainCamera,
            _coreGoldUpgradeView.LayoutRect);
        var combatLayoutCoordinator = new CombatLayoutCoordinator(
            combatBoundsProvider,
            _coreLayout);
        combatLayoutCoordinator.RefreshNow();

        var gameStateManager = new GameStateManager();

        var coreBoard = new CoreBoard();
        var coreManager = new CoreManager(coreBoard);

        coreBoundary.Initialize(coreManager);
        coreVisual.Initialize(coreManager);

        var addressableProvider = new AddressableProvider();
        var objectPoolManager = new ObjectPoolManager(
            addressableProvider,
            _objectPoolsRoot,
            _combatTextRoot);

        await objectPoolManager.InitializeAsync();

        var combatTextManager = new CombatTextManager(
            objectPoolManager.GetPool<FloatingCombatText>(),
            _combatTextRoot,
            _mainCamera);
        var gemsWallet = new GemsWallet();
        _flyingGemService = new FlyingGemService(
            _flyingGemPrefab,
            _flyingGemPoolRoot,
            balanceCatalog.FlyingGems,
            gameStateManager,
            _mainCamera,
            combatBoundsProvider,
            combatTextManager,
            gemsWallet);
        await _flyingGemService.InitializeAsync();
        var projectileManager = new ProjectileManager(objectPoolManager.GetPool<Projectile>());
        var explosionEffectManager = new ExplosionEffectManager(objectPoolManager.GetPool<ExplosionEffect>());
        var laserManager = new LaserManager(
            objectPoolManager.GetPool<Laser>(),
            combatBoundsProvider);

        var cameraBoundsProvider = new CameraBoundsProvider(_mainCamera);
        var enemyFactory = new EnemyFactory(
            objectPoolManager.GetPool<Enemy>(),
            projectileManager,
            coreBoundary,
            cameraBoundsProvider,
            combatTextManager);
        var enemyManager = new EnemyManager(enemyFactory);
        var enemyQuery = new EnemyQuery(enemyManager);

        _goldManager = new GoldManager();
        _enemyGoldRewardService = new EnemyGoldRewardService(enemyManager, _goldManager);
        var playerProgression = new PlayerProgression(balanceCatalog.PlayerLevels);
        _enemyExperienceRewardService = new EnemyExperienceRewardService(enemyManager, playerProgression);

        var towerTargetSelector = new TowerTargetSelector(enemyQuery, combatBoundsProvider);
        var attackDependencies = new TowerAttackDependencies(projectileManager, explosionEffectManager, laserManager);
        var persistentCurrencyWallet = new PersistentCurrencyWallet();
        var persistentUpgradeService = new PersistentUpgradeService(
            towerCatalog.PersistentUpgrades,
            persistentCurrencyWallet,
            towerCatalog: towerCatalog);
        var globalStatModifiers = new TowerStatModifiers();
        var coreGoldStatModifiers = new TowerStatModifiers();
        var towerTypeUpgradeState = new TowerTypeUpgradeState(
            towerCatalog.TowerTypeUpgrades,
            towerCatalog.TowerParts);

        if (!persistentUpgradeService.TryLoadModifiers(
                PermanentUpgradeTarget.Core,
                TowerType.Basic,
                globalStatModifiers))
        {
            Debug.LogError("Failed to load CORE persistent upgrade modifiers.", _gameStartData);
            return;
        }

        for (int i = 0; i < towerCatalog.TowerParts.Count; i++)
        {
            TowerPartData towerPart = towerCatalog.TowerParts[i];

            if (towerPart == null)
                continue;

            TowerType towerType = towerPart.TowerType;

            if (persistentUpgradeService.TryLoadModifiers(
                    PermanentUpgradeTarget.Tower,
                    towerType,
                    towerTypeUpgradeState.GetStatModifiers(towerType)))
            {
                continue;
            }

            Debug.LogError(
                $"Failed to load persistent upgrade modifiers for {towerType}.",
                _gameStartData);
            return;
        }

        var towerFactory = new TowerFactory(
            towerTargetSelector,
            attackDependencies,
            globalStatModifiers,
            coreGoldStatModifiers,
            towerTypeUpgradeState);
        _towerManager = new TowerManager(
            towerFactory,
            coreManager,
            _coreLayout,
            globalStatModifiers,
            coreGoldStatModifiers,
            towerTypeUpgradeState);
        TowerManager towerManager = _towerManager;

        var coreGoldUpgradeManager = new CoreGoldUpgradeManager(
            _goldManager,
            gameStateManager,
            towerManager,
            towerCatalog.CoreGoldUpgrades);

        for (int i = 0; i < coreGoldUpgradeManager.ConfigurationErrors.Count; i++)
            Debug.LogWarning(coreGoldUpgradeManager.ConfigurationErrors[i], _gameStartData);

        _towerGoldUpgradeManager = new TowerGoldUpgradeManager(
            _goldManager,
            gameStateManager,
            towerManager,
            towerCatalog.TowerGoldUpgrades);
        _towerSelectionManager = new TowerSelectionManager(gameStateManager, towerManager);

        for (int i = 0; i < _towerGoldUpgradeManager.ConfigurationErrors.Count; i++)
            Debug.LogWarning(_towerGoldUpgradeManager.ConfigurationErrors[i], _gameStartData);

        CoreSlotEnhancementSelectionController slotEnhancementSelection =
            GetComponent<CoreSlotEnhancementSelectionController>();

        if (slotEnhancementSelection == null)
            slotEnhancementSelection = gameObject.AddComponent<CoreSlotEnhancementSelectionController>();

        slotEnhancementSelection.Initialize(gameStateManager, coreManager, coreVisual, _mainCamera);

        var rewardDependencies = new RewardDependencies(
            towerManager,
            _goldManager,
            slotEnhancementSelection
        );

        if (!rewardCatalog.TryValidate(out string rewardSettingsError))
        {
            Debug.LogError(rewardSettingsError, _gameStartData);
            return;
        }

        var rewardSelectionManager = new RewardSelectionManager(
            rewardCatalog.Rewards,
            rewardDependencies,
            rewardCatalog.SelectionSettings
        );

        var spawnPositionCalculator = new SpawnPositionCalculator();
        var enemySpawnPositionProvider = new EnemySpawnPositionProvider(
            _coreLayout,
            combatBoundsProvider,
            spawnPositionCalculator,
            _enemySpawnMargin);

        var spawnManager = new SpawnManager(enemyFactory, enemyManager, enemySpawnPositionProvider, _coreLayout.transform);

        _deathBehaviorService = new EnemyDeathBehaviorService(enemyManager, spawnManager);

        var waveManager = new WaveManager(spawnManager, enemyManager);
        var preparationAutoSkipSetting = new PreparationAutoSkipSetting();
        _highestWaveProgress = new HighestWaveProgress(new PlayerPrefsHighestWaveStore());
        WaveCheckpointRules rules = balanceCatalog.WaveGeneration.Checkpoints;
        var checkpointCatalog = new WaveCheckpointCatalog(_gameStartData);
        var checkpointStore = WaveCheckpointFileStore.ForAccount();
        var combatPower = new CombatPowerService(towerCatalog, persistentUpgradeService);
        double CurrentCp() => combatPower.TryGetRawAccountCombatPower(out double value) ? value : 0d;
        var selection = new WaveCheckpointSelection(rules, _highestWaveProgress, checkpointStore, checkpointCatalog, CurrentCp);
        WaveCheckpointSnapshot snapshot = null;
        if (startWave > 1 && !selection.TryGetSnapshot(startWave, out snapshot))
        {
            await ReturnFromInvalidCheckpointAsync(startWave);
            return;
        }

        var runState = new GameEndRunState();
        _checkpointBattle = new WaveCheckpointBattle(checkpointCatalog, coreManager, coreBoundary,
            towerManager, towerTypeUpgradeState, coreGoldUpgradeManager, _towerGoldUpgradeManager,
            coreGoldStatModifiers, _goldManager, playerProgression, rewardSelectionManager, enemyManager,
            projectileManager, laserManager, explosionEffectManager, runState);
        var journal = new WaveCheckpointJournal(rules, checkpointStore, checkpointCatalog, CurrentCp);
        towerManager.SetCurrentWaveNumber(startWave);
        _gameManager = new GameManager(
            gameStateManager,
            waveManager,
            rewardSelectionManager,
            wavePlanGenerator,
            balanceCatalog.WaveGeneration,
            playerProgression,
            towerManager,
            preparationAutoSkipSetting,
            startWave);
        GameManager gameManager = _gameManager;
        _recordWave = wave =>
        {
            try
            {
                journal.Record(wave, _highestWaveProgress.HighestReachedWave, _checkpointBattle.Capture);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Wave {wave} checkpoint was not recorded: {exception.Message}", this);
            }

            _highestWaveProgress.RecordReachedWave(wave);
        };
        gameManager.WaveNumberChanged += _recordWave;

        var gameEndRewardPolicy = new GameEndRewardPolicy(balanceCatalog.Economy);
        _runScoreCounter = new RunScoreCounter(enemyManager, gameEndRewardPolicy);
        var gameSpeedAccess = new GameSpeedAccess(hasRemoveAdsEntitlement: false);
        _gameTimePauseService = new GameTimePauseService(gameStateManager, gameSpeedAccess);
        var combatCleanupService = new GameCombatCleanupService(
            enemyManager,
            projectileManager,
            laserManager,
            explosionEffectManager);
        _gameEndFlowManager = new GameEndFlowManager(
            gameStateManager,
            gameManager,
            towerManager,
            _runScoreCounter,
            gameEndRewardPolicy,
            persistentCurrencyWallet,
            new CooldownRewardedAdService(new MockRewardedAdService(),
                RewardedAdCooldown.Shared, balanceCatalog.Economy.RewardedAdCooldownSeconds),
            combatCleanupService,
            _gameTimePauseService,
            balanceCatalog.Economy.EarlyExitCoinsPenaltyRate,
            runState);

        GameEndView gameEndView = GetComponent<GameEndView>();

        if (gameEndView == null)
            gameEndView = gameObject.AddComponent<GameEndView>();

        _gameEndPresenter = new GameEndPresenter(
            gameEndView,
            _gameEndFlowManager,
            gameStateManager);
        _settingsPresenter = new BattleSettingsPresenter(
            _settingsView,
            _exitConfirmationView,
            _settingsInput,
            gameStateManager,
            _gameEndFlowManager);
        _gameSpeedPresenter = new GameSpeedPresenter(
            _gameSpeedView,
            _gameTimePauseService,
            gameStateManager);
        _preparationAutoSkipPresenter = new PreparationAutoSkipPresenter(
            _preparationAutoSkipView,
            preparationAutoSkipSetting,
            gameStateManager);

        towerManager.AllTowersDestroyed += gameManager.GameOver;
        if (snapshot == null)
        {
            bool isPlaced = await towerManager.TryPlaceTowerAsync(towerCatalog.InitialTowerSlotNumber, towerCatalog.StartingTower);
            if (!isPlaced)
            {
                Debug.LogError("초기 타워 배치에 실패했습니다.", this);
                return;
            }
        }
        else
        {
            try
            {
                await _checkpointBattle.RestoreAsync(snapshot);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Checkpoint restore failed: {exception.Message}", this);
                await ReturnFromInvalidCheckpointAsync(startWave);
                return;
            }
        }

        _rewardSelectionPresenter = new RewardSelectionPresenter(_rewardSelectionView, gameStateManager, gameManager, rewardSelectionManager);
        _rearrangementPresenter = new CoreRearrangementPresenter(_rearrangementView, gameStateManager, gameManager);
        _waveHUDPresenter = new WaveHUDPresenter(_waveHUDView, gameManager, gameStateManager, playerProgression);
        _goldHUDPresenter = new GoldHUDPresenter(_goldHUDView, _goldManager);
        _coinsHUDPresenter = new CoinsHUDPresenter(_coinsHUDView, gameManager, gameEndRewardPolicy);
        _scoreHUDPresenter = new ScoreHUDPresenter(_scoreHUDView, _runScoreCounter);
        _rewardHUDPresenter = new RewardHUDPresenter(_rewardHUDView, playerProgression);
        _coreGoldUpgradePresenter = new CoreGoldUpgradePresenter(
            _coreGoldUpgradeView,
            coreGoldUpgradeManager,
            _goldManager,
            gameStateManager);
        _towerGoldUpgradePresenter = new TowerGoldUpgradePresenter(
            _towerGoldUpgradeView,
            _towerGoldUpgradeManager,
            _towerSelectionManager,
            towerManager,
            _goldManager,
            gameStateManager);

        TowerGoldUpgradeInput towerGoldUpgradeInput = GetComponent<TowerGoldUpgradeInput>();

        if (towerGoldUpgradeInput == null)
            towerGoldUpgradeInput = gameObject.AddComponent<TowerGoldUpgradeInput>();

        towerGoldUpgradeInput.Initialize(
            gameStateManager,
            coreManager,
            coreVisual,
            _towerSelectionManager,
            _mainCamera,
            _flyingGemService);

        CoreRearrangementInput rearrangementInput = GetComponent<CoreRearrangementInput>();

        if (rearrangementInput == null)
            rearrangementInput = gameObject.AddComponent<CoreRearrangementInput>();

        rearrangementInput.Initialize(gameStateManager, coreManager, towerManager, coreVisual, _mainCamera);

#if UNITY_EDITOR
        TowerCombatDebugPanel combatDebugPanel = GetComponent<TowerCombatDebugPanel>();

        if (combatDebugPanel == null)
            combatDebugPanel = gameObject.AddComponent<TowerCombatDebugPanel>();

        combatDebugPanel.Initialize(
            coreManager,
            globalStatModifiers,
            rewardSelectionManager,
            rewardCatalog.Rewards
        );
#endif

        Register(projectileManager);
        Register(explosionEffectManager);
        Register(laserManager);
        Register(combatTextManager);
        Register(combatLayoutCoordinator);
        Register(_flyingGemService);
        Register(gameManager);
        Register(_gameEndPresenter);

        Canvas.ForceUpdateCanvases();

        SceneTransition sceneTransition = SceneTransition.Instance;

        if (sceneTransition != null && sceneTransition.IsTransitioning)
            await sceneTransition.FadeInAsync();

        await WaitForBattleStartDelayAsync();
        if (snapshot != null)
            _checkpointBattle.ResumeRestoredCombat();
        gameManager.StartGame();
        _gameSpeedPresenter.Synchronize();
        _preparationAutoSkipPresenter.Synchronize();
        Canvas.ForceUpdateCanvases();
    }

    private static async UniTask ReturnFromInvalidCheckpointAsync(int startWave)
    {
        Debug.LogWarning($"Checkpoint for Wave {startWave} is unavailable.");
        await SceneManager.LoadSceneAsync(GameEndFlowManager.MainMenuSceneName);
        if (SceneTransition.Instance != null)
            await SceneTransition.Instance.FadeInAsync();
    }

    private UniTask WaitForBattleStartDelayAsync()
    {
        if (_battleStartDelay <= 0f)
            return UniTask.CompletedTask;

        return UniTask.Delay(
            System.TimeSpan.FromSeconds(_battleStartDelay),
            DelayType.UnscaledDeltaTime,
            cancellationToken: this.GetCancellationTokenOnDestroy());
    }

    protected override void OnDestroy()
    {
        if (_towerManager != null && _gameManager != null)
            _towerManager.AllTowersDestroyed -= _gameManager.GameOver;
        if (_gameManager != null && _recordWave != null)
            _gameManager.WaveNumberChanged -= _recordWave;

        _settingsPresenter?.Dispose();
        _gameSpeedPresenter?.Dispose();
        _preparationAutoSkipPresenter?.Dispose();
        _gameEndPresenter?.Dispose();
        _gameEndFlowManager?.Dispose();
        _gameTimePauseService?.Dispose();
        _runScoreCounter?.Dispose();
        _flyingGemService?.Dispose();
        _towerGoldUpgradePresenter?.Dispose();
        _coreGoldUpgradePresenter?.Dispose();
        _rewardHUDPresenter?.Dispose();
        _scoreHUDPresenter?.Dispose();
        _coinsHUDPresenter?.Dispose();
        _goldHUDPresenter?.Dispose();
        _waveHUDPresenter?.Dispose();
        _rearrangementPresenter?.Dispose();
        _rewardSelectionPresenter?.Dispose();

        _deathBehaviorService?.Dispose();
        _gameManager?.Dispose();
        _enemyGoldRewardService?.Dispose();
        _enemyExperienceRewardService?.Dispose();
        _towerSelectionManager?.Dispose();
        _towerGoldUpgradeManager?.Dispose();
        _towerManager?.Dispose();

        base.OnDestroy();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        _enemySpawnMargin = Mathf.Max(0f, _enemySpawnMargin);
        _battleStartDelay = Mathf.Max(0f, _battleStartDelay);
    }
#endif
}
