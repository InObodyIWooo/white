using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Guard Meter Profile")]
public sealed class GuardMeterProfileSO : ScriptableObject
{
    [SerializeField, Min(1f)] private float maxValue = 100f;
    [SerializeField, Min(0f)] private float regenDelay = 0.6f;
    [SerializeField, Min(0f)] private float regenRate = 25f;

    public float MaxValue => maxValue;
    public float RegenDelay => regenDelay;
    public float RegenRate => regenRate;
}
