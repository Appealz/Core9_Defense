using System;
using System.Collections.Generic;

namespace Core9.DataTables.Editor
{
    public enum DataTableValueType
    {
        String,
        Integer,
        Number,
        Boolean,
        Scalar
    }

    public sealed class DataTableColumnSchema
    {
        public DataTableColumnSchema(
            string name,
            DataTableValueType valueType,
            bool allowBlank = false,
            bool formula = false)
        {
            Name = name;
            ValueType = valueType;
            AllowBlank = allowBlank;
            Formula = formula;
        }

        public string Name { get; }
        public DataTableValueType ValueType { get; }
        public bool AllowBlank { get; }
        public bool Formula { get; }
    }

    public sealed class DataTableSchema
    {
        public DataTableSchema(
            string fileName,
            string sheetName,
            string[] keyColumns,
            params DataTableColumnSchema[] columns)
        {
            FileName = fileName;
            SheetName = sheetName;
            KeyColumns = keyColumns;
            Columns = columns;
        }

        public string FileName { get; }
        public string SheetName { get; }
        public IReadOnlyList<string> KeyColumns { get; }
        public IReadOnlyList<DataTableColumnSchema> Columns { get; }
        public string QualifiedName => FileName + "/" + SheetName;
    }

    public static class Core9DataTableSchema
    {
        public static readonly string[] RequiredWorkbookNames =
        {
            "Core_Table.xlsx",
            "Enemy_Table.xlsx",
            "GameConfig_Table.xlsx",
            "Gem_Table.xlsx",
            "Reward_Table.xlsx",
            "Tower_Table.xlsx",
            "Wave_Table.xlsx"
        };

        public static readonly IReadOnlyList<DataTableSchema> Tables = new[]
        {
            new DataTableSchema("Core_Table.xlsx", "CoreGoldUpgrade", new[] { "UpgradeId" },
                I("index"), S("Scope"), S("UpgradeId"), S("StatType"), N("IncreasePerLevel"),
                I("BaseCost"), S("CostGrowth"), N("CostGrowthValue"), B("HasMaxLevel"), I("MaxLevel")),
            new DataTableSchema("Core_Table.xlsx", "CoreSlotEffect", new[] { "SlotEffectId" },
                I("index"), S("SlotEffectId"), S("EffectId"), I("MaxStackCount"),
                S("StatType", true), S("ModifierType", true), N("Value", true), N("MaxTotalValue", true),
                N("FlatHealing", true), N("MaxHpPercentHealing", true), N("Interval", true)),

            new DataTableSchema("Enemy_Table.xlsx", "Enemy", new[] { "EnemyId" },
                I("index"), S("EnemyId"), S("Role"), N("MaxHp"), N("AttackDamage"), N("MoveSpeed"),
                N("AttackRange"), N("AttackCooldown"), I("GoldReward"), I("ExperienceReward"),
                S("MovementType"), S("AttackType", true), S("AbilityType", true), S("DeathType", true)),
            new DataTableSchema("Enemy_Table.xlsx", "EnemySpecialStats",
                new[] { "OwnerId", "DefinitionType", "Parameter" },
                I("index"), S("OwnerType"), S("OwnerId"), S("DefinitionType"), S("Parameter"), V("Value")),

            new DataTableSchema("GameConfig_Table.xlsx", "GameSettings", new[] { "Setting" },
                S("Setting"), V("Value")),
            new DataTableSchema("GameConfig_Table.xlsx", "TowerCapacity", new[] { "UnlockWave" },
                I("UnlockWave"), I("MaxTowerCount")),
            new DataTableSchema("GameConfig_Table.xlsx", "EconomySettings",
                new[] { "Category", "Setting" }, S("Category"), S("Setting"), V("Value", true)),
            new DataTableSchema("GameConfig_Table.xlsx", "PlayerExp", new[] { "Level" },
                I("Level"), I("RequiredExp"), N("CumulativeExp", false, true),
                S("Setting", true), V("Value", true)),

            new DataTableSchema("Gem_Table.xlsx", "GemSettings", new[] { "Category", "Setting" },
                S("Category"), S("Setting"), V("Value")),

            new DataTableSchema("Reward_Table.xlsx", "Reward", new[] { "RewardId" },
                I("index"), S("RewardId"), S("RewardName"), S("Category"), S("Rarity"),
                N("SelectionWeight"), S("EffectType"), S("StatType", true), S("ModifierType", true),
                N("Value", true), S("TargetId", true), I("TargetLevel", true),
                S("PatternId", true), S("SlotEffectId", true)),
            new DataTableSchema("Reward_Table.xlsx", "RewardSettings", new[] { "Group", "Setting" },
                I("index"), S("Group"), S("Setting"), N("Value")),

            new DataTableSchema("Tower_Table.xlsx", "Tower", new[] { "TowerId" },
                I("index"), S("TowerId"), S("TowerName"), I("MaxHp"), N("AttackDamage"),
                N("AttackRange"), N("AttackRate"), N("CriticalChance"), N("CriticalDamageMultiplier"),
                N("CriticalChanceCap"), N("MinimumAttackInterval"), I("MaxUpgradeLevel"),
                S("AttackType"), S("FireMode")),
            new DataTableSchema("Tower_Table.xlsx", "TowerSpecialStats",
                new[] { "OwnerId", "DefinitionType", "Parameter" },
                I("index"), S("OwnerType"), S("OwnerId"), S("DefinitionType"), S("Parameter"), V("Value")),
            new DataTableSchema("Tower_Table.xlsx", "TowerTypeUpgrade",
                new[] { "TowerId", "Level", "EffectGroup", "EffectIndex" },
                I("index"), S("TowerId"), I("Level"), S("EffectGroup"), I("EffectIndex"),
                S("StatType"), S("ModifierType"), N("Value")),
            new DataTableSchema("Tower_Table.xlsx", "TowerGoldUpgrade", new[] { "UpgradeId" },
                I("index"), S("Scope"), S("UpgradeId"), S("StatType"), N("IncreasePerLevel"),
                I("BaseCost"), S("CostGrowth"), N("CostGrowthValue"), B("HasMaxLevel"), I("MaxLevel")),
            new DataTableSchema("Tower_Table.xlsx", "PersistentUpgrade", new[] { "StatType" },
                I("index"), S("StatType"), N("FlatPerLevel"), N("RatePerLevel"), I("FlatBaseCost"),
                I("FlatCostPerLevel"), I("RateBaseCost"), I("RateCostPerLevel"), I("RateUnlockFlatLevel"),
                I("FlatMaxLevel"), S("FlatPrerequisite"), I("FlatPrerequisiteLevel")),
            new DataTableSchema("Tower_Table.xlsx", "PersistentUpgradeSettings", new[] { "Setting" },
                I("index"), S("Setting"), I("Value")),

            new DataTableSchema("Wave_Table.xlsx", "WaveEnemies", new[] { "EnemyId" },
                I("index"), S("EnemyId"), S("EnemyType"), I("FirstWave"),
                I("FirstWaveMinimumCount"), I("MaximumCount")),
            new DataTableSchema("Wave_Table.xlsx", "WaveRules",
                new[] { "EnemyId", "RuleType", "RuleIndex" },
                I("index"), S("EnemyId"), S("RuleType"), I("RuleIndex"), I("FirstWave"),
                I("LastWave"), I("MinimumCount", true)),
            new DataTableSchema("Wave_Table.xlsx", "WavePatterns", new[] { "PatternType" },
                I("index"), S("PatternType"), N("SelectionWeight"), B("RequiresEnemy"),
                S("RequiredEnemyType", true), N("NormalWeight"), N("RangedWeight"), N("TankWeight"),
                N("SplitWeight"), N("HealerWeight")),
            new DataTableSchema("Wave_Table.xlsx", "WaveSettings", new[] { "Group", "Setting" },
                I("index"), S("Group"), S("Setting"), V("Value", true))
        };

        private static DataTableColumnSchema S(string name, bool allowBlank = false) =>
            new(name, DataTableValueType.String, allowBlank);

        private static DataTableColumnSchema I(string name, bool allowBlank = false) =>
            new(name, DataTableValueType.Integer, allowBlank);

        private static DataTableColumnSchema N(string name, bool allowBlank = false, bool formula = false) =>
            new(name, DataTableValueType.Number, allowBlank, formula);

        private static DataTableColumnSchema B(string name, bool allowBlank = false) =>
            new(name, DataTableValueType.Boolean, allowBlank);

        private static DataTableColumnSchema V(string name, bool allowBlank = false) =>
            new(name, DataTableValueType.Scalar, allowBlank);
    }
}
