using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PersistentUpgradeServiceTests
{
    private PersistentUpgradeCatalog _catalog;
    private MemoryWallet _wallet;
    private MemoryStore _store;
    private PersistentUpgradeService _service;

    [SetUp]
    public void SetUp()
    {
        _catalog = ScriptableObject.CreateInstance<PersistentUpgradeCatalog>();
        var attackDamage = new PersistentUpgradeDefinition();
        attackDamage.Configure(TowerStatType.AttackDamage, "Attack Damage", 1f, 0.01f, 10, 200, 10);
        var attackSpeed = new PersistentUpgradeDefinition();
        attackSpeed.Configure(TowerStatType.AttackSpeed, "Attack Speed", 0.05f, 0.01f, 10, 200, 10);
        var maxHp = new PersistentUpgradeDefinition();
        maxHp.Configure(TowerStatType.MaxHp, "Max HP", 2f, 0.01f, 10, 200, 10);
        _catalog.Configure(
            new List<PersistentUpgradeDefinition> { attackDamage, attackSpeed, maxHp });
        _wallet = new MemoryWallet(5_000);
        _store = new MemoryStore();
        _service = new PersistentUpgradeService(_catalog, _wallet, _store);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(_catalog);
    }

    [Test]
    public void RateUnlock_IsIndependentForEachStat()
    {
        for (int i = 0; i < 10; i++)
        {
            Assert.IsTrue(_service.TryPurchase(
                PermanentUpgradeTarget.Core,
                TowerType.Basic,
                TowerStatType.AttackDamage,
                PermanentUpgradeKind.Flat));
        }

        Assert.IsTrue(_service.IsUnlocked(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Rate));
        Assert.IsFalse(_service.IsUnlocked(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.AttackSpeed,
            PermanentUpgradeKind.Rate));
    }

    [Test]
    public void CriticalUnlocks_UseOnlyFlatLevelsForTheSelectedTarget()
    {
        UseProductionDefinitions();
        const string core = "Core9.PersistentUpgrade.Core";
        const string basic = "Core9.PersistentUpgrade.Tower.Basic";
        const string rapid = "Core9.PersistentUpgrade.Tower.Rapid";
        _store.SetLevel($"{core}.AttackDamage.Flat", 50);
        _store.SetLevel($"{basic}.AttackSpeed.Flat", 50);
        _store.SetLevel($"{rapid}.MaxHp.Flat", 50);
        _store.SetLevel($"{basic}.AttackDamage.Rate", 50);

        Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, TowerType.Basic, TowerStatType.CriticalChance), Is.False);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Basic, TowerStatType.CriticalChance), Is.False);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Rapid, TowerStatType.CriticalChance), Is.False);

        _store.SetLevel($"{basic}.AttackDamage.Flat", 50);
        _store.SetLevel($"{basic}.MaxHp.Flat", 49);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Basic, TowerStatType.CriticalChance), Is.False);

        _store.SetLevel($"{basic}.MaxHp.Flat", 50);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Basic, TowerStatType.CriticalChance), Is.True);
        _store.SetLevel($"{basic}.CriticalChance.Flat", 10);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Basic, TowerStatType.CriticalChance, PermanentUpgradeKind.Rate), Is.False);
        _store.SetLevel($"{basic}.CriticalChance.Flat", 99);
        _store.SetLevel($"{basic}.CriticalChance.Rate", 1);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Basic, TowerStatType.CriticalDamage), Is.False);

        _store.SetLevel($"{basic}.CriticalChance.Flat", 100);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Basic, TowerStatType.CriticalDamage), Is.True);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, TowerType.Rapid, TowerStatType.CriticalDamage), Is.False);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, TowerType.Rapid, TowerStatType.CriticalDamage), Is.False);
    }

    [Test]
    public void EveryTowerAndCore_HaveIndependentCriticalPrerequisites()
    {
        UseProductionDefinitions();
        foreach (TowerType tower in Enum.GetValues(typeof(TowerType)))
        {
            string key = $"Core9.PersistentUpgrade.Tower.{tower}";
            Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, tower, TowerStatType.CriticalChance), Is.False);
            Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, tower, TowerStatType.CriticalDamage), Is.False);
            _store.SetLevel($"{key}.AttackDamage.Flat", 50);
            _store.SetLevel($"{key}.AttackSpeed.Flat", 50);
            _store.SetLevel($"{key}.MaxHp.Flat", 50);
            _store.SetLevel($"{key}.CriticalChance.Flat", 100);
            Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, tower, TowerStatType.CriticalChance), Is.True);
            Assert.That(IsUnlocked(PermanentUpgradeTarget.Tower, tower, TowerStatType.CriticalDamage), Is.True);
            Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, tower, TowerStatType.CriticalChance), Is.False);
            Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, tower, TowerStatType.CriticalDamage), Is.False);
        }
    }

    [TestCase(TowerStatType.CriticalChance)]
    [TestCase(TowerStatType.CriticalDamage)]
    public void CriticalRate_IsUnsupportedEvenWithPriceOrStoredLevels(TowerStatType stat)
    {
        var definition = new PersistentUpgradeDefinition();
        definition.Configure(stat, stat.ToString(), 0.0005f, 0.5f, 1, 1, 10);
        _catalog.Configure(new List<PersistentUpgradeDefinition> { definition });
        string key = $"Core9.PersistentUpgrade.Core.{stat}";
        _store.SetLevel($"{key}.Flat", 100);
        _store.SetLevel($"{key}.Rate", 5);

        Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, TowerType.Basic, stat, PermanentUpgradeKind.Rate), Is.False);
        Assert.That(_service.TryPurchase(PermanentUpgradeTarget.Core, TowerType.Basic, stat, PermanentUpgradeKind.Rate), Is.False);
        Assert.That(_wallet.Balance, Is.EqualTo(5000));
        var modifiers = new TowerStatModifiers();
        Assert.That(_service.TryLoadModifiers(PermanentUpgradeTarget.Core, TowerType.Basic, modifiers), Is.True);
        Assert.That(modifiers.GetPercent(stat), Is.Zero);
        Assert.That(modifiers.GetFlat(stat), Is.EqualTo(0.05f).Within(1e-6f));
        Assert.That(_store.GetLevel($"{key}.Rate"), Is.EqualTo(5));
    }

    [Test]
    public void UnconfiguredCriticalPurchases_DoNotSpendCurrencyOrAdvanceLevels()
    {
        UseProductionDefinitions();
        const string core = "Core9.PersistentUpgrade.Core";
        _store.SetLevel($"{core}.AttackDamage.Flat", 50);
        _store.SetLevel($"{core}.AttackSpeed.Flat", 50);
        _store.SetLevel($"{core}.MaxHp.Flat", 50);
        _store.SetLevel($"{core}.CriticalChance.Flat", 100);
        int startingBalance = _wallet.Balance;

        Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, TowerType.Rapid, TowerStatType.CriticalChance), Is.True);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, TowerType.Rapid, TowerStatType.CriticalDamage), Is.True);
        Assert.That(_service.TryPurchase(PermanentUpgradeTarget.Core, TowerType.Rapid, TowerStatType.CriticalChance, PermanentUpgradeKind.Flat), Is.False);
        Assert.That(_service.TryPurchase(PermanentUpgradeTarget.Core, TowerType.Rapid, TowerStatType.CriticalChance, PermanentUpgradeKind.Rate), Is.False);
        Assert.That(_service.TryPurchase(PermanentUpgradeTarget.Core, TowerType.Rapid, TowerStatType.CriticalDamage, PermanentUpgradeKind.Flat), Is.False);
        Assert.That(_store.GetLevel($"{core}.CriticalChance.Flat"), Is.EqualTo(100));
        Assert.That(_wallet.Balance, Is.EqualTo(startingBalance));
    }

    [TestCase(PermanentUpgradeTarget.Core, TowerStatType.CriticalChance, 1000, 0.5f)]
    [TestCase(PermanentUpgradeTarget.Tower, TowerStatType.CriticalChance, 1000, 0.5f)]
    [TestCase(PermanentUpgradeTarget.Core, TowerStatType.CriticalDamage, 800, 0.4f)]
    [TestCase(PermanentUpgradeTarget.Tower, TowerStatType.CriticalDamage, 800, 0.4f)]
    public void CriticalFlatPurchase_EnforcesTheCapAndPreservesStoredLevels(
        PermanentUpgradeTarget target, TowerStatType stat, int cap, float maxBonus)
    {
        UseProductionDefinitions();
        Assert.That(_catalog.TryGetDefinition(stat, out PersistentUpgradeDefinition production), Is.True);
        Assert.That(production.FlatMaxLevel, Is.EqualTo(cap));
        var definition = new PersistentUpgradeDefinition();
        definition.Configure(stat, production.DisplayName, production.FlatAmountPerLevel, 0f, 10, 0, 0,
            production.FlatMaxLevel, production.FlatPrerequisite, production.FlatPrerequisiteLevel);
        _catalog.Configure(new List<PersistentUpgradeDefinition> { definition });
        const TowerType tower = TowerType.Rapid;
        string key = target == PermanentUpgradeTarget.Core
            ? "Core9.PersistentUpgrade.Core"
            : "Core9.PersistentUpgrade.Tower.Rapid";
        bool Purchase() => _service.TryPurchase(target, tower, stat, PermanentUpgradeKind.Flat);

        Assert.That(Purchase(), Is.False);
        Assert.That(_wallet.Balance, Is.EqualTo(5000));
        _store.SetLevel($"{key}.AttackDamage.Flat", 50);
        _store.SetLevel($"{key}.AttackSpeed.Flat", 50);
        _store.SetLevel($"{key}.MaxHp.Flat", 50);
        _store.SetLevel($"{key}.CriticalChance.Flat", 100);
        _store.SetLevel($"{key}.{stat}.Flat", cap - 1);

        _wallet.BalanceChanged += _ => Assert.That(Purchase(), Is.False);
        Assert.That(Purchase(), Is.True);
        Assert.That(Purchase(), Is.False);
        Assert.That(_store.GetLevel($"{key}.{stat}.Flat"), Is.EqualTo(cap));
        Assert.That(_wallet.Balance, Is.EqualTo(4990));
        Assert.That(definition.GetAccumulatedAmount(PermanentUpgradeKind.Flat, 1), Is.EqualTo(0.0005f));

        _store.SetLevel($"{key}.{stat}.Flat", cap + 1);
        var modifiers = new TowerStatModifiers();
        Assert.That(_service.TryLoadModifiers(target, tower, modifiers), Is.True);
        Assert.That(modifiers.GetFlat(stat), Is.EqualTo(maxBonus).Within(1e-6f));
        Assert.That(_store.GetLevel($"{key}.{stat}.Flat"), Is.EqualTo(cap + 1));
    }

    [TestCase(TowerStatType.AttackDamage)]
    [TestCase(TowerStatType.AttackSpeed)]
    [TestCase(TowerStatType.MaxHp)]
    public void ProductionRateGate_RequiresFlat10AndStillLoadsExistingRateLevels(TowerStatType stat)
    {
        UseProductionDefinitions();
        const string core = "Core9.PersistentUpgrade.Core";
        _store.SetLevel($"{core}.{stat}.Flat", 9);
        _store.SetLevel($"{core}.{stat}.Rate", 1);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, TowerType.Basic, stat, PermanentUpgradeKind.Rate), Is.False);

        var modifiers = new TowerStatModifiers();
        Assert.That(_service.TryLoadModifiers(PermanentUpgradeTarget.Core, TowerType.Basic, modifiers), Is.True);
        Assert.That(modifiers.GetPercent(stat), Is.EqualTo(0.01f));

        _store.SetLevel($"{core}.{stat}.Flat", 10);
        Assert.That(IsUnlocked(PermanentUpgradeTarget.Core, TowerType.Basic, stat, PermanentUpgradeKind.Rate), Is.True);
        Assert.That(_service.TryPurchase(PermanentUpgradeTarget.Core, TowerType.Basic, stat, PermanentUpgradeKind.Rate), Is.True);
        Assert.That(_store.GetLevel($"{core}.{stat}.Rate"), Is.EqualTo(2));
    }

    [Test]
    public void Purchase_SpendsPersistentCurrencyAndIncrementsLevel()
    {
        Assert.IsTrue(_service.TryPurchase(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.MaxHp,
            PermanentUpgradeKind.Flat));

        Assert.AreEqual(4_990, _wallet.Balance);
        Assert.AreEqual(1, _service.GetLevel(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.MaxHp,
            PermanentUpgradeKind.Flat));
    }

    [Test]
    public void TowerProgress_IsStoredPerTowerType()
    {
        Assert.IsTrue(_service.TryPurchase(
            PermanentUpgradeTarget.Tower,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Flat));

        Assert.AreEqual(1, _service.GetLevel(
            PermanentUpgradeTarget.Tower,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Flat));
        Assert.AreEqual(0, _service.GetLevel(
            PermanentUpgradeTarget.Tower,
            TowerType.Rapid,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Flat));
    }

    [Test]
    public void LoadModifiers_CombinesCoreAndMatchingTowerWithExistingStatFormula()
    {
        PurchaseLevels(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Flat,
            10);
        PurchaseLevels(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Rate,
            1);
        PurchaseLevels(
            PermanentUpgradeTarget.Tower,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Flat,
            5);

        var coreModifiers = new TowerStatModifiers();
        var basicModifiers = new TowerStatModifiers();
        var rapidModifiers = new TowerStatModifiers();

        Assert.IsTrue(_service.TryLoadModifiers(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            coreModifiers));
        Assert.IsTrue(_service.TryLoadModifiers(
            PermanentUpgradeTarget.Tower,
            TowerType.Basic,
            basicModifiers));
        Assert.IsTrue(_service.TryLoadModifiers(
            PermanentUpgradeTarget.Tower,
            TowerType.Rapid,
            rapidModifiers));

        Assert.That(
            coreModifiers.Calculate(TowerStatType.AttackDamage, 100f, basicModifiers),
            Is.EqualTo(116.15f).Within(0.0001f));
        Assert.That(
            coreModifiers.Calculate(TowerStatType.AttackDamage, 100f, rapidModifiers),
            Is.EqualTo(111.1f).Within(0.0001f));
    }

    [Test]
    public void LoadModifiers_ReplacesSnapshotAndDoesNotReadStoreDuringStatCalculation()
    {
        PurchaseLevels(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.MaxHp,
            PermanentUpgradeKind.Flat,
            2);
        var modifiers = new TowerStatModifiers();
        int readsBeforeLoad = _store.ReadCount;

        Assert.IsTrue(_service.TryLoadModifiers(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            modifiers));
        int readsAfterLoad = _store.ReadCount;
        Assert.That(readsAfterLoad - readsBeforeLoad, Is.EqualTo(6));
        Assert.That(modifiers.GetFlat(TowerStatType.MaxHp), Is.EqualTo(4f));

        Assert.IsTrue(_service.TryLoadModifiers(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            modifiers));
        Assert.That(modifiers.GetFlat(TowerStatType.MaxHp), Is.EqualTo(4f));

        int readsBeforeCalculation = _store.ReadCount;
        for (int i = 0; i < 100; i++)
            modifiers.Calculate(TowerStatType.MaxHp, 100f);

        Assert.That(_store.ReadCount, Is.EqualTo(readsBeforeCalculation));
    }

    [Test]
    public void ResetAllLevels_DeletesOnlyKnownUpgradeKeysAndRaisesRefreshEvent()
    {
        PurchaseLevels(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Flat,
            10);
        PurchaseLevels(
            PermanentUpgradeTarget.Core,
            TowerType.Basic,
            TowerStatType.AttackDamage,
            PermanentUpgradeKind.Rate,
            1);
        PurchaseLevels(
            PermanentUpgradeTarget.Tower,
            TowerType.Rapid,
            TowerStatType.MaxHp,
            PermanentUpgradeKind.Flat,
            1);
        _store.SetLevel("Unrelated.Save.Key", 37);
        int progressChangedCount = 0;
        _service.ProgressChanged += () => progressChangedCount++;

        _service.ResetAllLevels();

        foreach (PersistentUpgradeDefinition definition in _catalog.Definitions)
        {
            foreach (PermanentUpgradeKind kind in Enum.GetValues(typeof(PermanentUpgradeKind)))
            {
                Assert.That(_service.GetLevel(
                    PermanentUpgradeTarget.Core,
                    TowerType.Basic,
                    definition.StatType,
                    kind), Is.Zero);

                foreach (TowerType towerType in Enum.GetValues(typeof(TowerType)))
                {
                    Assert.That(_service.GetLevel(
                        PermanentUpgradeTarget.Tower,
                        towerType,
                        definition.StatType,
                        kind), Is.Zero);
                }
            }
        }

        Assert.That(_store.GetLevel("Unrelated.Save.Key"), Is.EqualTo(37));
        Assert.That(_store.SaveCount, Is.EqualTo(1));
        Assert.That(progressChangedCount, Is.EqualTo(1));
    }

    [Test]
    public void CurrencyWallet_AddAndReset_PreservesUnrelatedPlayerPrefsData()
    {
        string suffix = Guid.NewGuid().ToString("N");
        string currencyKey = $"Core9.Tests.Currency.{suffix}";
        string unrelatedKey = $"Core9.Tests.Unrelated.{suffix}";

        try
        {
            PlayerPrefs.SetInt(unrelatedKey, 73);
            var wallet = new PersistentCurrencyWallet(currencyKey);
            int changedCount = 0;
            int latestBalance = -1;
            wallet.BalanceChanged += balance =>
            {
                changedCount++;
                latestBalance = balance;
            };

            Assert.That(wallet.Add(5_000), Is.True);
            Assert.That(wallet.Add(5_000), Is.True);
            Assert.That(wallet.Balance, Is.EqualTo(10_000));

            wallet.Reset();

            Assert.That(wallet.Balance, Is.Zero);
            Assert.That(latestBalance, Is.Zero);
            Assert.That(changedCount, Is.EqualTo(3));
            Assert.That(PlayerPrefs.GetInt(unrelatedKey), Is.EqualTo(73));
        }
        finally
        {
            PlayerPrefs.DeleteKey(currencyKey);
            PlayerPrefs.DeleteKey(unrelatedKey);
            PlayerPrefs.Save();
        }
    }

    private void UseProductionDefinitions()
    {
        var productionCatalog = AssetDatabase.LoadAssetAtPath<PersistentUpgradeCatalog>(
            "Assets/Data/PermanentUpgrades/PersistentUpgradeCatalog.asset");
        Assert.That(productionCatalog, Is.Not.Null);
        _catalog.Configure(new List<PersistentUpgradeDefinition>(productionCatalog.Definitions));
    }

    private bool IsUnlocked(PermanentUpgradeTarget target, TowerType tower, TowerStatType stat,
        PermanentUpgradeKind kind = PermanentUpgradeKind.Flat) => _service.IsUnlocked(target, tower, stat, kind);

    private void PurchaseLevels(
        PermanentUpgradeTarget target,
        TowerType towerType,
        TowerStatType statType,
        PermanentUpgradeKind kind,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            Assert.IsTrue(_service.TryPurchase(target, towerType, statType, kind));
        }
    }

    private sealed class MemoryStore : IPersistentUpgradeStore
    {
        private readonly Dictionary<string, int> _levels = new();
        public int ReadCount { get; private set; }
        public int SaveCount { get; private set; }

        public int GetLevel(string key)
        {
            ReadCount++;
            return _levels.TryGetValue(key, out int level) ? level : 0;
        }

        public void SetLevel(string key, int level) => _levels[key] = level;
        public void DeleteLevel(string key) => _levels.Remove(key);
        public void Save() => SaveCount++;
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
