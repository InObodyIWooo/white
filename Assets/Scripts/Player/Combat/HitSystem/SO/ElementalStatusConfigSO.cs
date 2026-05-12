using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Elemental Status Config")]
public sealed class ElementalStatusConfigSO : ScriptableObject
{
    public const float DefaultShockThreshold = 100f;
    public const float DefaultShockResetDelay = 1.5f;
    public const float DefaultFrostThreshold = 100f;
    public const float DefaultFrostResetDelay = 1.5f;
    public const float DefaultFreezeDuration = 1.5f;
    public const float DefaultMaxSlowPercent = 0.6f;

    [Header("Shock")]
    [Min(1f)] public float shockThreshold = DefaultShockThreshold;
    [Min(0f)] public float shockResetDelay = DefaultShockResetDelay;

    [Header("Frost")]
    [Min(1f)] public float frostThreshold = DefaultFrostThreshold;
    [Min(0f)] public float frostResetDelay = DefaultFrostResetDelay;
    [Min(0f)] public float freezeDuration = DefaultFreezeDuration;
    [Range(0f, 1f)] public float maxSlowPercent = DefaultMaxSlowPercent;

    public float ShockThreshold => Mathf.Max(1f, shockThreshold);
    public float ShockResetDelay => Mathf.Max(0f, shockResetDelay);
    public float FrostThreshold => Mathf.Max(1f, frostThreshold);
    public float FrostResetDelay => Mathf.Max(0f, frostResetDelay);
    public float FreezeDuration => Mathf.Max(0f, freezeDuration);
    public float MaxSlowPercent => Mathf.Clamp01(maxSlowPercent);
}
