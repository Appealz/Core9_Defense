using System;

// The state is saved with the run so drawing a checkpoint again does not reroll the next card batch.
internal sealed class CheckpointRewardRandom : Random
{
    private uint _state;

    public CheckpointRewardRandom() => State = Guid.NewGuid().GetHashCode();

    public int State
    {
        get => unchecked((int)_state);
        set => _state = value != 0 ? unchecked((uint)value) : 1u;
    }

    public override double NextDouble()
    {
        uint bits = _state;
        bits ^= bits << 13;
        bits ^= bits >> 17;
        bits ^= bits << 5;
        _state = bits;
        return bits * (1d / 4294967296d);
    }

    public override int Next(int maxValue) =>
        maxValue < 0 ? throw new ArgumentOutOfRangeException(nameof(maxValue)) : (int)(NextDouble() * maxValue);
}
