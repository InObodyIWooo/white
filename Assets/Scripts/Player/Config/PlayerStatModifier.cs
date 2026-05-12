public readonly struct PlayerStatModifier
{
    public PlayerStatModifierId StatId { get; }
    public float Value { get; }

    public PlayerStatModifier(PlayerStatModifierId statId, float value)
    {
        StatId = statId;
        Value = value;
    }
}
