using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class CombatPowerTests
{
    private readonly List<UnityEngine.Object> _createdObjects = new();
    private PersistentUpgradeCatalog _upgradeCatalog;
    private TowerCatalog _towerCatalog;
    private MemoryStore _store;
    private PersistentUpgradeService _upgradeService;
    private CombatPowerService _combatPowerService;

    [SetUp]
    public void SetUp()
    {
        _upgradeCatalog = CreateUpgradeCatalog();
        _towerCatalog = CreateTowerCatalog(CreateBasicTower());
        _store = new MemoryStore();
        _upgradeService = new PersistentUpgradeService(
            _upgradeCatalog,
            new MemoryWallet(100_000),
            _store,
            _towerCatalog);
        _combatPowerService = new CombatPowerService(_towerCatalog, _upgradeService);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = _createdObjects.Count - 1; i >= 0; i--)
        {
            if (_createdObjects[i] != null)
                UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
        }

        _createdObjects.Clear();
    }

    [Test]
    public void NoUpgrades_ProducesRawAndDisplayPowerOf100()
    {
        Assert.That(
            _combatPowerService.TryGetStartingTowerCombatPower(out CombatPowerResult result),
            Is.True);

        Assert.That(result.RawValue, Is.EqualTo(100d).Within(0.0001d));
        Assert.That(result.DisplayValue, Is.EqualTo(100));
        Assert.That(result.ExpectedDpsRatio, Is.EqualTo(1d).Within(0.0001d));
        Assert.That(result.MaxHpRatio, Is.EqualTo(1d).Within(0.0001d));
    }

    [Test]
    public void ProductionTowers_StartAt100AndApplyBothCriticalStatsFromCoreAndMatchingTower()
    {
        GameStartData startData = AssetDatabase.LoadAssetAtPath<GameStartData>(
            "Assets/Script/Game/GameStartData.asset");
        Assert.That(startData, Is.Not.Null);
        TowerCatalog towerCatalog = startData.Towers;
        Assert.That(towerCatalog.TowerParts, Has.Count.EqualTo(6));
        var store = new MemoryStore();
        var upgrades = new PersistentUpgradeService(towerCatalog.PersistentUpgrades,
            new MemoryWallet(0), store, towerCatalog);
        var combatPower = new CombatPowerService(towerCatalog, upgrades);

        foreach (TowerPartData part in towerCatalog.TowerParts)
        {
            Assert.That(combatPower.TryGetTowerCombatPower(part.TowerType, out CombatPowerResult baseline), Is.True);
            Assert.That(baseline.DisplayValue, Is.EqualTo(100), part.TowerType.ToString());
            Assert.That(baseline.CriticalChance, Is.Zero);
            Assert.That(baseline.CriticalDamageMultiplier, Is.EqualTo(1.2f));
        }

        store.SetLevel("Core9.PersistentUpgrade.Core.CriticalChance.Flat", 1000);
        store.SetLevel("Core9.PersistentUpgrade.Core.CriticalDamage.Flat", 800);
        store.SetLevel("Core9.PersistentUpgrade.Tower.Basic.CriticalChance.Flat", 1000);
        store.SetLevel("Core9.PersistentUpgrade.Tower.Basic.CriticalDamage.Flat", 800);

        foreach (TowerPartData part in towerCatalog.TowerParts)
        {
            var core = new TowerStatModifiers();
            var tower = new TowerStatModifiers();
            Assert.That(upgrades.TryLoadModifiers(PermanentUpgradeTarget.Core, part.TowerType, core), Is.True);
            Assert.That(upgrades.TryLoadModifiers(PermanentUpgradeTarget.Tower, part.TowerType, tower), Is.True);
            var stats = new TowerStats(part, core, tower);
            float expectedChance = part.TowerType == TowerType.Basic ? 1f : 0.5f;
            float expectedDamageMultiplier = part.TowerType == TowerType.Basic ? 2f : 1.6f;
            Assert.That(stats.CriticalChance, Is.EqualTo(expectedChance).Within(1e-6f));
            Assert.That(stats.CriticalDamageMultiplier, Is.EqualTo(expectedDamageMultiplier).Within(1e-6f));
            if (part.TowerType == TowerType.Basic)
            {
                Assert.That(stats.CalculateAttackDamage(1f, out bool critical),
                    Is.EqualTo(stats.AttackDamage * 2f));
                Assert.That(critical, Is.True);
            }

            double expectedRatio = 1d + expectedChance * (expectedDamageMultiplier - 1d);
            Assert.That(combatPower.TryGetTowerCombatPower(part.TowerType, out CombatPowerResult result), Is.True);
            Assert.That(result.CriticalChance, Is.EqualTo(expectedChance).Within(1e-6f));
            Assert.That(result.CriticalDamageMultiplier, Is.EqualTo(expectedDamageMultiplier).Within(1e-6f));
            Assert.That(result.ExpectedDpsRatio, Is.EqualTo(expectedRatio).Within(1e-6d));
            Assert.That(result.RawValue, Is.EqualTo(100d * Math.Pow(expectedRatio, 0.75d)).Within(1e-6d));
        }
    }

    [TestCase(0.2f, 0.5f, 0.3f)]
    [TestCase(1f, 0.5f, 1f)]
    public void CriticalChancePercentModifier_ChangesExpectedDpsOnlyBelowTheRuntimeCap(
        float accumulatedFlat, float accumulatedPercent, float expectedChance)
    {
        var modifiers = new TowerStatModifiers();
        modifiers.TryAdd(TowerStatType.CriticalChance, StatModifierType.Flat, accumulatedFlat);
        modifiers.TryAdd(TowerStatType.CriticalChance, StatModifierType.Percent, accumulatedPercent);
        TowerPartData tower = _towerCatalog.StartingTower;
        var stats = new TowerStats(tower, modifiers);
        Assert.That(stats.CriticalChance, Is.EqualTo(expectedChance).Within(1e-6f));

        var calculator = new CombatPowerCalculator();
        CombatPowerResult result = calculator.Calculate(tower, modifiers, null);
        Assert.That(result.ExpectedDpsRatio, Is.EqualTo(1d + expectedChance).Within(1e-6d));
    }

    [Test]
    public void ExpectedDps_UsesTheSameCriticalDamageMultiplierAsAnActualHit()
    {
        TowerPartData tower = _towerCatalog.StartingTower;
        var towerData = new SerializedObject(tower);
        towerData.FindProperty("_criticalChance").floatValue = 0.4f;
        towerData.FindProperty("_criticalDamageMultiplier").floatValue = 1.2f;
        towerData.ApplyModifiedPropertiesWithoutUndo();

        var permanentModifiers = new TowerStatModifiers();
        permanentModifiers.TryAdd(TowerStatType.CriticalDamage, StatModifierType.Flat, 0.3f);
        var stats = new TowerStats(tower, permanentModifiers);
        Assert.That(stats.CalculateAttackDamage(0f), Is.EqualTo(7.5f).Within(1e-6f));

        var calculator = new CombatPowerCalculator();
        CombatPowerResult result = calculator.Calculate(tower, permanentModifiers, null);
        Assert.That(result.BaseExpectedDps, Is.EqualTo(10.8d).Within(1e-6d));
        Assert.That(result.UpgradedExpectedDps, Is.EqualTo(12d).Within(1e-6d));
    }

    [TestCase(GameLocalization.English)]
    [TestCase(GameLocalization.Korean)]
    public void LobbyTowerTab_ShowsPricesAndPurchaseStatesAndRefreshesInBothLanguages(string language)
    {
        Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Lobby.unity");
        FieldInfo languageField = typeof(GameLocalization).GetField("_language", BindingFlags.NonPublic | BindingFlags.Static);
        object originalLanguage = languageField.GetValue(null);
        bool korean = language == GameLocalization.Korean;
        try
        {
            languageField.SetValue(null, language);
            UpgradeView view = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                view = root.GetComponentInChildren<UpgradeView>(true);
                if (view != null)
                    break;
            }

            Assert.That(view, Is.Not.Null);
            var startData = AssetDatabase.LoadAssetAtPath<GameStartData>("Assets/Script/Game/GameStartData.asset");
            TowerCatalog towerCatalog = startData.Towers;
            var wallet = new MemoryWallet(0);
            var store = new MemoryStore();
            var upgrades = new PersistentUpgradeService(towerCatalog.PersistentUpgrades, wallet, store, towerCatalog);
            using var presenter = new UpgradePresenter(view, towerCatalog.PersistentUpgrades, towerCatalog, upgrades, wallet);
            presenter.Show();

            var serializedView = new SerializedObject(view);
            var coreTab = (Button)serializedView.FindProperty("_coreTabButton").objectReferenceValue;
            var towerTab = (Button)serializedView.FindProperty("_towerTabButton").objectReferenceValue;
            towerTab.onClick.Invoke();
            var targetName = (TMP_Text)serializedView.FindProperty("_targetNameText").objectReferenceValue;
            string cpLabel = korean ? "전투력 " : "CP ";
            Assert.That(targetName.text, Does.Contain(cpLabel + "100"));
            Assert.That(targetName.text, Does.Contain(korean ? "치명타 0%" : "CRIT 0%"));
            Assert.That(targetName.text, Does.Contain(korean ? "치명타 피해 120%" : "CRIT DMG 120%"));

            var screen = (GameObject)serializedView.FindProperty("_root").objectReferenceValue;
            var scroll = screen.GetComponentInChildren<ScrollRect>(true);
            Assert.That(scroll, Is.Not.Null);
            var rows = scroll.content.GetComponentsInChildren<UpgradeRowView>();
            Assert.That(rows, Has.Length.EqualTo(8));
            var attack = new SerializedObject(rows.Single(row =>
                row.StatType == TowerStatType.AttackDamage && row.Kind == PermanentUpgradeKind.Flat));
            var attackButton = (Button)attack.FindProperty("_purchaseButton").objectReferenceValue;
            var attackPrice = (TMP_Text)attack.FindProperty("_purchaseButtonText").objectReferenceValue;
            var balanceText = (TMP_Text)serializedView.FindProperty("_currencyText").objectReferenceValue;
            string lowCoin = korean ? "코인 부족" : "LOW COIN";
            Assert.That(attackPrice.text, Is.EqualTo("50\n" + lowCoin));
            Assert.That(attackButton.interactable, Is.False);

            coreTab.onClick.Invoke();
            Assert.That(attackPrice.text, Is.EqualTo("100\n" + lowCoin));
            wallet.Add(200);
            PurchaseAndCheckDisplayedCost(100);

            towerTab.onClick.Invoke();
            string cpAfterCore = targetName.text;
            Assert.That(cpAfterCore, Does.Contain(cpLabel + "107"));
            PurchaseAndCheckDisplayedCost(50);
            Assert.That(targetName.text, Does.Contain(cpLabel + "115"));
            Assert.That(attackPrice.text, Is.EqualTo("75\n" + lowCoin));

            foreach (UpgradeRowView row in rows)
            {
                if (row.StatType != TowerStatType.CriticalChance && row.StatType != TowerStatType.CriticalDamage)
                    continue;

                var serializedRow = new SerializedObject(row);
                var purchase = (Button)serializedRow.FindProperty("_purchaseButton").objectReferenceValue;
                var requirement = (TMP_Text)serializedRow.FindProperty("_unlockRequirementText").objectReferenceValue;
                var amount = (TMP_Text)serializedRow.FindProperty("_amountText").objectReferenceValue;
                var price = (TMP_Text)serializedRow.FindProperty("_purchaseButtonText").objectReferenceValue;
                Assert.That(row.Kind, Is.EqualTo(PermanentUpgradeKind.Flat));
                Assert.That(purchase.interactable, Is.False);
                Assert.That(price.text, Is.EqualTo(korean ? "잠김" : "LOCKED"));
                Assert.That(requirement.text, Does.Contain(row.StatType == TowerStatType.CriticalChance ? "Lv.50" : "Lv.100"));
                Assert.That(amount.text, Does.Contain(korean ? "+0.05%p/레벨" : "+0.05%p / Lv"));
            }

            const string basic = "Core9.PersistentUpgrade.Tower.Basic";
            store.SetLevel($"{basic}.AttackDamage.Flat", 50);
            store.SetLevel($"{basic}.AttackSpeed.Flat", 50);
            store.SetLevel($"{basic}.MaxHp.Flat", 50);
            store.SetLevel($"{basic}.CriticalChance.Flat", 1000);
            store.SetLevel($"{basic}.CriticalDamage.Flat", 1);
            store.SetLevel($"{basic}.AttackSpeed.Flat", 1000);
            presenter.Show();

            foreach (UpgradeRowView row in rows.Where(row => row.StatType == TowerStatType.AttackSpeed))
            {
                var serializedRow = new SerializedObject(row);
                var price = (TMP_Text)serializedRow.FindProperty("_purchaseButtonText").objectReferenceValue;
                var purchase = (Button)serializedRow.FindProperty("_purchaseButton").objectReferenceValue;
                Assert.That(price.text, Is.EqualTo(korean ? "공속 상한" : "SPD CAP"));
                Assert.That(purchase.interactable, Is.False);
            }

            foreach (UpgradeRowView row in rows.Where(row => row.StatType is TowerStatType.CriticalChance or TowerStatType.CriticalDamage))
            {
                var serializedRow = new SerializedObject(row);
                var level = (TMP_Text)serializedRow.FindProperty("_levelText").objectReferenceValue;
                var price = (TMP_Text)serializedRow.FindProperty("_purchaseButtonText").objectReferenceValue;
                bool isChance = row.StatType == TowerStatType.CriticalChance;
                Assert.That(level.text, Is.EqualTo(isChance ? "Lv.1000/1000" : "Lv.1/800"));
                Assert.That(price.text, Is.EqualTo(isChance ? (korean ? "최대" : "MAX") : "55\n" + lowCoin));
            }

            void PurchaseAndCheckDisplayedCost(int amount)
            {
                int before = wallet.Balance;
                Assert.That(attackPrice.text, Is.EqualTo(amount.ToString("N0")));
                Assert.That(attackButton.interactable, Is.True);
                attackButton.onClick.Invoke();
                Assert.That(before - wallet.Balance, Is.EqualTo(amount));
                Assert.That(balanceText.text, Is.EqualTo(wallet.Balance.ToString("N0")));
            }
        }
        finally
        {
            languageField.SetValue(null, originalLanguage);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void OneAttackDamageUpgrade_UsesExpectedDpsWeight()
    {
        PurchaseCoreFlat(TowerStatType.AttackDamage);

        Assert.That(
            _combatPowerService.TryGetStartingTowerCombatPower(out CombatPowerResult result),
            Is.True);
        double expected = 100d * Math.Pow(5.5d / 5d, 0.75d);

        Assert.That(result.ExpectedDpsRatio, Is.EqualTo(1.1d).Within(0.0001d));
        Assert.That(result.RawValue, Is.EqualTo(expected).Within(0.0001d));
        Assert.That(result.DisplayValue, Is.EqualTo(CombatPowerCalculator.RoundForDisplay(expected)));
    }

    [Test]
    public void OneAttackSpeedUpgrade_UsesRuntimeAttacksPerSecond()
    {
        PurchaseCoreFlat(TowerStatType.AttackSpeed);

        Assert.That(
            _combatPowerService.TryGetStartingTowerCombatPower(out CombatPowerResult result),
            Is.True);
        double expected = 100d * Math.Pow(2.05d / 2d, 0.75d);

        Assert.That(result.ExpectedDpsRatio, Is.EqualTo(1.025d).Within(0.0001d));
        Assert.That(result.RawValue, Is.EqualTo(expected).Within(0.0001d));
    }

    [Test]
    public void OneMaxHpUpgrade_UsesMaxHpWeight()
    {
        PurchaseCoreFlat(TowerStatType.MaxHp);

        Assert.That(
            _combatPowerService.TryGetStartingTowerCombatPower(out CombatPowerResult result),
            Is.True);
        double expected = 100d * Math.Pow(9d / 8d, 0.25d);

        Assert.That(result.MaxHpRatio, Is.EqualTo(1.125d).Within(0.0001d));
        Assert.That(result.RawValue, Is.EqualTo(expected).Within(0.0001d));
    }

    [Test]
    public void CombinedUpgrades_ComposeDpsAndHpRatios()
    {
        PurchaseCoreFlat(TowerStatType.AttackDamage);
        PurchaseCoreFlat(TowerStatType.AttackSpeed);
        PurchaseCoreFlat(TowerStatType.MaxHp);

        Assert.That(
            _combatPowerService.TryGetStartingTowerCombatPower(out CombatPowerResult result),
            Is.True);
        double dpsRatio = (5.5d * 2.05d) / (5d * 2d);
        double hpRatio = 9d / 8d;
        double expected = 100d * Math.Pow(dpsRatio, 0.75d) * Math.Pow(hpRatio, 0.25d);

        Assert.That(result.ExpectedDpsRatio, Is.EqualTo(dpsRatio).Within(0.0001d));
        Assert.That(result.MaxHpRatio, Is.EqualTo(hpRatio).Within(0.0001d));
        Assert.That(result.RawValue, Is.EqualTo(expected).Within(0.0001d));
    }

    [Test]
    public void CoreAndMatchingTowerUpgrades_AreBothIncluded()
    {
        PurchaseCoreFlat(TowerStatType.AttackDamage);
        Assert.That(_upgradeService.TryPurchase(
            PermanentUpgradeTarget.Tower,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Flat), Is.True);

        Assert.That(
            _combatPowerService.TryGetStartingTowerCombatPower(out CombatPowerResult result),
            Is.True);

        Assert.That(result.ExpectedDpsRatio, Is.EqualTo(1.2d).Within(0.0001d));
    }

    [Test]
    public void RateUpgrade_UsesExistingFlatThenPercentStatFormula()
    {
        for (int i = 0; i < 5; i++)
            PurchaseCoreFlat(TowerStatType.AttackDamage);

        Assert.That(_upgradeService.TryPurchase(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Rate), Is.True);
        Assert.That(
            _combatPowerService.TryGetStartingTowerCombatPower(out CombatPowerResult result),
            Is.True);

        double expectedDamage = (5d + 2.5d) * 1.01d;
        Assert.That(
            result.ExpectedDpsRatio,
            Is.EqualTo(expectedDamage / 5d).Within(0.0001d));
    }

    [Test]
    public void CustomWeights_AreIndependentFromRawResultAndDisplayRounding()
    {
        var coreModifiers = new TowerStatModifiers();
        coreModifiers.TryAdd(TowerStatType.AttackDamage, StatModifierType.Flat, 0.5f);
        var settings = new CombatPowerSettings(200f, 1f, 0f);
        var calculator = new CombatPowerCalculator(settings);

        CombatPowerResult result = calculator.Calculate(
            _towerCatalog.StartingTower,
            coreModifiers,
            new TowerStatModifiers());

        Assert.That(result.RawValue, Is.EqualTo(220d).Within(0.0001d));
        Assert.That(result.DisplayValue, Is.EqualTo(220));
        Assert.That(CombatPowerCalculator.RoundForDisplay(100.5d), Is.EqualTo(101));
    }

    private void PurchaseCoreFlat(TowerStatType statType)
    {
        Assert.That(_upgradeService.TryPurchase(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            statType,
            PermanentUpgradeKind.Flat), Is.True);
    }

    private PersistentUpgradeCatalog CreateUpgradeCatalog()
    {
        PersistentUpgradeCatalog catalog =
            ScriptableObject.CreateInstance<PersistentUpgradeCatalog>();
        _createdObjects.Add(catalog);

        var attackDamage = new PersistentUpgradeDefinition();
        attackDamage.Configure(
            TowerStatType.AttackDamage,
            "Attack Damage",
            0.5f,
            0.01f,
            50,
            300,
            5);
        var attackSpeed = new PersistentUpgradeDefinition();
        attackSpeed.Configure(
            TowerStatType.AttackSpeed,
            "Attack Speed",
            0.05f,
            0.01f,
            75,
            450,
            5);
        var maxHp = new PersistentUpgradeDefinition();
        maxHp.Configure(
            TowerStatType.MaxHp,
            "Max HP",
            1f,
            0.01f,
            50,
            300,
            5);
        catalog.Configure(new List<PersistentUpgradeDefinition>
        {
            attackDamage,
            attackSpeed,
            maxHp
        });
        return catalog;
    }

    private TowerPartData CreateBasicTower()
    {
        TowerPartData data = ScriptableObject.CreateInstance<TowerPartData>();
        data.name = "CombatPowerBasicTower";
        _createdObjects.Add(data);
        var serializedData = new SerializedObject(data);
        serializedData.FindProperty("_towerType").enumValueIndex = (int)TowerType.Basic;
        serializedData.FindProperty("_towerName").stringValue = "Basic";
        serializedData.FindProperty("_maxHp").intValue = 8;
        serializedData.FindProperty("_attackDamage").floatValue = 5f;
        serializedData.FindProperty("_attackRange").floatValue = 10f;
        serializedData.FindProperty("_attackRate").floatValue = 0.5f;
        serializedData.FindProperty("_criticalChance").floatValue = 0f;
        serializedData.FindProperty("_criticalDamageMultiplier").floatValue = 2f;
        serializedData.FindProperty("_criticalChanceCap").floatValue = 1f;
        serializedData.FindProperty("_minimumAttackInterval").floatValue = 0.05f;
        serializedData.ApplyModifiedPropertiesWithoutUndo();
        return data;
    }

    private TowerCatalog CreateTowerCatalog(TowerPartData startingTower)
    {
        TowerCatalog catalog = ScriptableObject.CreateInstance<TowerCatalog>();
        _createdObjects.Add(catalog);
        catalog.SetTowerParts(new List<TowerPartData> { startingTower });
        var serializedCatalog = new SerializedObject(catalog);
        serializedCatalog.FindProperty("_startingTower").objectReferenceValue = startingTower;
        serializedCatalog.FindProperty("_persistentUpgrades").objectReferenceValue =
            _upgradeCatalog;
        serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
        return catalog;
    }

    private sealed class MemoryStore : IPersistentUpgradeStore
    {
        private readonly Dictionary<string, int> _levels = new();

        public int GetLevel(string key) =>
            _levels.TryGetValue(key, out int level) ? level : 0;

        public void SetLevel(string key, int level) => _levels[key] = level;
        public void DeleteLevel(string key) => _levels.Remove(key);
        public void Save()
        {
        }
    }

    private sealed class MemoryWallet : IPersistentCurrencyWallet, IPersistentCurrencySpender
    {
        public int Balance { get; private set; }
        public event Action<int> BalanceChanged;

        public MemoryWallet(int balance)
        {
            Balance = balance;
        }

        public bool Add(int amount)
        {
            if (amount <= 0)
                return false;

            Balance += amount;
            BalanceChanged?.Invoke(Balance);
            return true;
        }

        public bool TrySpend(int amount)
        {
            if (amount <= 0 || Balance < amount)
                return false;

            Balance -= amount;
            BalanceChanged?.Invoke(Balance);
            return true;
        }
    }
}
