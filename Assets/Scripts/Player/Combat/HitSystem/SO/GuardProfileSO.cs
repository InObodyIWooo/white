using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Guard Profile")]
public sealed class GuardProfileSO : ScriptableObject
{
    [Header("Common")]
    [SerializeField] private bool requireFront = true;

    [Header("Block - Multipliers")]
    [SerializeField, Min(0f)] private float blockDamageMultiplier = 1f;
    [SerializeField, Min(0f)] private float blockHitstunMultiplier = 1f;
    [SerializeField, Min(0f)] private float blockImpactMultiplier = 1f;
    [SerializeField, Min(0f)] private float blockKnockbackMultiplier = 1f;
    [SerializeField, Min(0f)] private float blockHitstopMultiplier = 1f;
    [SerializeField, Min(0f)] private float blockCameraShakeMultiplier = 1f;

    [Header("Block - Guard Meter")]
    [SerializeField, Min(0f)] private float blockGuardDamageMultiplier = 1f;

    [Header("Parry - Multipliers")]
    [SerializeField, Min(0f)] private float parryDamageMultiplier = 0f;
    [SerializeField, Min(0f)] private float parryHitstunMultiplier = 0f;
    [SerializeField, Min(0f)] private float parryImpactMultiplier = 0f;
    [SerializeField, Min(0f)] private float parryKnockbackMultiplier = 0f;
    [SerializeField, Min(0f)] private float parryHitstopMultiplier = 0f;
    [SerializeField, Min(0f)] private float parryCameraShakeMultiplier = 0f;

    [Header("Parry - Reward")]
    [SerializeField, Min(0f)] private float parryCounterHitstun = 0f;

    [Header("Parry - Guard Meter")]
    [SerializeField, Min(0f)] private float parryGuardDamageMultiplier = 1f;

    [Header("Guard Break")]
    [SerializeField, Min(0f)] private float guardBreakHitstun = 0f;

    public bool RequireFront => requireFront;

    public float BlockDamageMultiplier => blockDamageMultiplier;
    public float BlockHitstunMultiplier => blockHitstunMultiplier;
    public float BlockImpactMultiplier => blockImpactMultiplier;
    public float BlockCameraShakeMultiplier => blockCameraShakeMultiplier;
    public float BlockKnockbackMultiplier => blockKnockbackMultiplier;
    public float BlockHitstopMultiplier => blockHitstopMultiplier;
    public float BlockGuardDamageMultiplier => blockGuardDamageMultiplier;

    public float ParryDamageMultiplier => parryDamageMultiplier;
    public float ParryHitstunMultiplier => parryHitstunMultiplier;
    public float ParryImpactMultiplier => parryImpactMultiplier;
    public float ParryCameraShakeMultiplier => parryCameraShakeMultiplier;
    public float ParryKnockbackMultiplier => parryKnockbackMultiplier;
    public float ParryHitstopMultiplier => parryHitstopMultiplier;
    public float ParryCounterHitstun => parryCounterHitstun;
    public float ParryGuardDamageMultiplier => parryGuardDamageMultiplier;

    public float GuardBreakHitstun => guardBreakHitstun;
}
