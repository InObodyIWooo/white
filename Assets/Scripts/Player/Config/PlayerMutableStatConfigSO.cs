using UnityEngine;

[CreateAssetMenu(menuName = "Game/Player/Player Mutable Stat Config")]
public sealed class PlayerMutableStatConfigSO : ScriptableObject
{
    [Header("Survivability")]
    [Min(1f)] public float maxHealth = 100f;

    [Header("Mutable Mobility")]
    public float runSpeed = 5.5f;
    public float dashSpeed = 12f;

    [Header("Combat Stats")]
    [Range(0f, 1f)] public float critChance = 0.05f;
    [Min(1f)] public float critDamage = 1.5f;
    [Min(0.01f)] public float attackSpeedRate = 1f;
    [Min(0.01f)] public float chargeTimeRate = 1f;
    [Min(0f)] public float energyGainRate = 0f;
    [Min(0)] public int manaPointMax = 3;
    [Min(1f)] public float manaChargeThreshold = 100f;
    [Min(0f)] public float lifeStealRate = 0f;
    [Min(0f)] public float fireDamageRate = 0f;
    [Min(0f)] public float thunderDamageRate = 0f;
    [Min(0f)] public float iceDamageRate = 0f;
    [Min(0f)] public float burnDamageRate = 0f;
    [Min(0.01f)] public float burnDurationRate = 1f;
    [Min(0f)] public float shockBuildUpRate = 0f;
    [Min(0f)] public float shockTriggerDamageRate = 0f;
    [Min(0f)] public float frostBuildUpRate = 0f;
    [Min(0.01f)] public float freezeDurationRate = 1f;
    [Min(0f)] public float frostSlowRate = 1f;
    [Min(0f)] public float poisonBuildUpRate = 0f;
}
