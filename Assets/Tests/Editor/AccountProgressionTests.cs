using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

public sealed class AccountProgressionTests
{
    private TowerCatalog _towers;
    private MemoryUpgradeStore _levels;
    private CombatPowerService _power;

    [SetUp]
    public void SetUp()
    {
        _towers = AssetDatabase.LoadAssetAtPath<TowerCatalog>("Assets/Data/Catalogs/TowerCatalog.asset");
        _levels = new MemoryUpgradeStore();
        var upgrades = new PersistentUpgradeService(_towers.PersistentUpgrades, new MemoryWallet(0), _levels, _towers);
        _power = new CombatPowerService(_towers, upgrades);
    }

    [Test]
    public void NewAccount_Has100CombatPower()
    {
        Assert.That(_towers.TowerParts.Count, Is.EqualTo(6));
        Assert.That(AccountPower(), Is.EqualTo(100));
    }

    [TestCase("Core")]
    [TestCase("Tower.Basic")]
    public void PermanentAttackDamage_RaisesAccountCombatPower(string target)
    {
        _levels.SetLevel($"Core9.PersistentUpgrade.{target}.AttackDamage.Flat", 1);
        Assert.That(AccountPower(), Is.GreaterThan(100));
    }

    [TestCase("Core")]
    [TestCase("Tower.Basic")]
    public void PermanentCriticalStats_RaiseAccountCombatPower(string target)
    {
        string key = $"Core9.PersistentUpgrade.{target}";
        _levels.SetLevel($"{key}.CriticalChance.Flat", 1000);
        int withChance = AccountPower();
        _levels.SetLevel($"{key}.CriticalDamage.Flat", 800);
        Assert.That(withChance, Is.GreaterThan(100));
        Assert.That(AccountPower(), Is.GreaterThan(withChance));
    }

    [Test]
    public void AccountCombatPower_RoundsOnlyAfterAveragingAllTowers()
    {
        _levels.SetLevel("Core9.PersistentUpgrade.Tower.Basic.MaxHp.Flat", 1);
        Assert.That(_power.TryGetTowerCombatPower(TowerType.Basic, out CombatPowerResult basic), Is.True);
        Assert.That(basic.DisplayValue, Is.EqualTo(103));
        Assert.That(basic.RawValue, Is.LessThan(103d));
        Assert.That(CombatPowerCalculator.RoundForDisplay((basic.DisplayValue + 500) / 6d), Is.EqualTo(101));
        Assert.That(AccountPower(), Is.EqualTo(100));
    }

    [Test]
    public void HighestWave_RecordsOnlyNewRecordsAndRestoresFromStorage()
    {
        var store = new MemoryHighestWaveStore();
        var progress = new HighestWaveProgress(store);
        Assert.That(progress.HighestReachedWave, Is.Zero);
        progress.RecordReachedWave(0);
        progress.RecordReachedWave(-1);
        Assert.That(store.SaveCount, Is.Zero);

        progress.RecordReachedWave(1);
        progress.RecordReachedWave(5);
        progress.RecordReachedWave(5);
        progress.RecordReachedWave(2);

        Assert.That(store.SaveCount, Is.EqualTo(2));
        Assert.That(new HighestWaveProgress(store).HighestReachedWave, Is.EqualTo(5));
    }

    private int AccountPower()
    {
        Assert.That(_power.TryGetAccountCombatPower(out int value), Is.True);
        return value;
    }

    internal sealed class MemoryUpgradeStore : IPersistentUpgradeStore
    {
        private readonly Dictionary<string, int> _levels = new();
        public int GetLevel(string key) => _levels.TryGetValue(key, out int level) ? level : 0;
        public void SetLevel(string key, int level) => _levels[key] = level;
        public void DeleteLevel(string key) => _levels.Remove(key);
        public void Save() { }
    }

    internal sealed class MemoryHighestWaveStore : IHighestWaveStore
    {
        private int _wave;
        public int SaveCount { get; private set; }
        public int Load() => _wave;
        public void Save(int wave)
        {
            _wave = wave;
            SaveCount++;
        }
    }

    internal sealed class MemoryWallet : IPersistentCurrencyWallet, IPersistentCurrencySpender
    {
        public MemoryWallet(int balance) => Balance = balance;
        public int Balance { get; private set; }
        public event Action<int> BalanceChanged;
        public bool Add(int amount) => false;
        public bool TrySpend(int amount)
        {
            if (amount <= 0 || amount > Balance)
                return false;

            Balance -= amount;
            BalanceChanged?.Invoke(Balance);
            return true;
        }
    }
}
