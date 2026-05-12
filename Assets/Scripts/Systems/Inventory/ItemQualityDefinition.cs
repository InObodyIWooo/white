using System;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public sealed class ItemQualityDefinition
{
    [Min(0)] public int qualityId;
    public string displayName = "Common";
    public Color displayNameColor = Color.white;
    [FormerlySerializedAs("pickupOrbColor")]
    public Color pickupEffectColor = Color.white;
}
