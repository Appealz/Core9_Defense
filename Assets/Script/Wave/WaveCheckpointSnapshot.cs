using Newtonsoft.Json;

[JsonObject(MemberSerialization.Fields)]
public sealed class WaveCheckpointSnapshot
{
    public const int CurrentVersion = 1;

    [JsonRequired] public int Version = CurrentVersion;
    [JsonRequired] public int Wave;
    [JsonRequired] public int Gold;
    [JsonRequired] public int PlayerLevel;
    [JsonRequired] public int Experience;
    [JsonRequired] public bool ContinueUsed;
    [JsonRequired] public int RewardRandomState;
    [JsonRequired] public WaveCheckpointTower[] Towers;
    [JsonRequired] public WaveCheckpointSlot[] Slots;
    [JsonRequired] public WaveCheckpointLevel[] CoreGold;
    [JsonRequired] public WaveCheckpointModifier[] CoreGoldModifiers;
    [JsonRequired] public WaveCheckpointLevel[] TowerTypes;
    [JsonRequired] public WaveCheckpointModifier[] GlobalRewards;
    [JsonRequired] public WaveCheckpointLevel[] Rewards;
    [JsonRequired] public WaveCheckpointProjectile[] Projectiles;
    [JsonRequired] public WaveCheckpointLaser[] Lasers;
    public WaveCheckpointTower LastDestroyedTower;
}

[JsonObject(MemberSerialization.Fields)]
public sealed class WaveCheckpointTower
{
    [JsonRequired] public string Id;
    [JsonRequired] public int Slot;
    [JsonRequired] public float HpRatio;
    [JsonRequired] public WaveCheckpointLevel[] GoldLevels;
    [JsonRequired] public WaveCheckpointModifier[] GoldModifiers;
    [JsonRequired] public float AttackRemaining;
    [JsonRequired] public int BurstShots;
    [JsonRequired] public float BurstTimer;
    [JsonRequired] public float[] SlotTimers;
}

[JsonObject(MemberSerialization.Fields)]
public sealed class WaveCheckpointSlot
{
    [JsonRequired] public int Slot;
    [JsonRequired] public string[] EffectIds;
}

[JsonObject(MemberSerialization.Fields)]
public sealed class WaveCheckpointModifier
{
    [JsonRequired] public TowerStatType Stat;
    [JsonRequired] public StatModifierType Kind;
    [JsonRequired] public float Value;
}

[JsonObject(MemberSerialization.Fields)]
public sealed class WaveCheckpointLevel
{
    [JsonRequired] public string Id;
    [JsonRequired] public int Level;
}

[JsonObject(MemberSerialization.Fields)]
public struct WaveCheckpointPoint
{
    [JsonRequired] public float X, Y, Z;

    public WaveCheckpointPoint(UnityEngine.Vector3 value)
    {
        X = value.x;
        Y = value.y;
        Z = value.z;
    }

    public UnityEngine.Vector3 ToVector() => new(X, Y, Z);
}

public enum WaveCheckpointImpact { Direct, Explosion, Core }

[JsonObject(MemberSerialization.Fields)]
public sealed class WaveCheckpointProjectile
{
    [JsonRequired] public WaveCheckpointPoint Position, DirectionOrTarget;
    [JsonRequired] public float Damage, Speed, Distance, Lifetime, CollisionRadius, ExplosionRadius;
    [JsonRequired] public bool Homing;
    [JsonRequired] public WaveCheckpointImpact Impact;
}

[JsonObject(MemberSerialization.Fields)]
public sealed class WaveCheckpointLaser
{
    [JsonRequired] public WaveCheckpointPoint Origin, End, BoundsMin, BoundsMax;
    [JsonRequired] public float Damage, Width, Remaining, DamageInterval, DamageTimer;
}
