using System;
using TMPro;
using UnityEngine;

[Serializable]
public struct CombatDamageNumberStyle
{
    public TMP_FontAsset font;
    public Material fontMaterial;
    [Min(0.1f)] public float fontSize;
    public string sortingLayerName;
    public int sortingOrder;
    public Vector2 spawnOffset;
    public Vector2 randomOffsetRange;
    public Vector2 horizontalVelocityRange;
    public Vector2 verticalVelocityRange;
    public Vector2 angularVelocityRange;
    [Min(0f)] public float gravity;
    [Min(0f)] public float horizontalDamping;
    [Min(0f)] public float angularDamping;
    [Min(0.05f)] public float lifetime;
    [Range(0f, 1f)] public float fadeStartNormalized;
    [Min(0.01f)] public float startScale;
    [Min(0.01f)] public float peakScale;
    [Min(0.01f)] public float endScale;
    [Range(0.01f, 0.99f)] public float peakTimeNormalized;
    [Min(1f)] public float criticalScaleMultiplier;
    public Color physicalColor;
    public Color fireColor;
    public Color thunderColor;
    public Color iceColor;
    public Color poisonColor;

    public static CombatDamageNumberStyle CreateDefault()
    {
        return new CombatDamageNumberStyle
        {
            font = null,
            fontMaterial = null,
            fontSize = 4f,
            sortingLayerName = "Default",
            sortingOrder = 500,
            spawnOffset = new Vector2(0f, 1f),
            randomOffsetRange = new Vector2(0.35f, 0.18f),
            horizontalVelocityRange = new Vector2(-1.2f, 1.2f),
            verticalVelocityRange = new Vector2(2.8f, 3.6f),
            angularVelocityRange = new Vector2(-70f, 70f),
            gravity = 7.5f,
            horizontalDamping = 5f,
            angularDamping = 8f,
            lifetime = 0.8f,
            fadeStartNormalized = 0.6f,
            startScale = 0.75f,
            peakScale = 1.2f,
            endScale = 1f,
            peakTimeNormalized = 0.2f,
            criticalScaleMultiplier = 1.2f,
            physicalColor = new Color(1f, 0.97f, 0.92f, 1f),
            fireColor = new Color(1f, 0.48f, 0.18f, 1f),
            thunderColor = new Color(1f, 0.9f, 0.25f, 1f),
            iceColor = new Color(0.45f, 0.86f, 1f, 1f),
            poisonColor = new Color(0.45f, 1f, 0.45f, 1f)
        };
    }

    public int ResolveSortingLayerId()
    {
        return SortingLayer.NameToID(string.IsNullOrWhiteSpace(sortingLayerName) ? "Default" : sortingLayerName.Trim());
    }
}

[CreateAssetMenu(menuName = "Game/Combat/Damage Number Profile")]
public sealed class CombatDamageNumberProfileSO : ScriptableObject
{
    public CombatDamageNumberStyle style = CombatDamageNumberStyle.CreateDefault();

    public CombatDamageNumberStyle ResolveStyle()
    {
        CombatDamageNumberStyle resolved = style;
        if (resolved.fontSize <= 0f)
            resolved.fontSize = 4f;
        if (resolved.lifetime <= 0f)
            resolved.lifetime = 0.8f;
        if (resolved.startScale <= 0f)
            resolved.startScale = 0.75f;
        if (resolved.peakScale <= 0f)
            resolved.peakScale = 1.2f;
        if (resolved.endScale <= 0f)
            resolved.endScale = 1f;
        if (resolved.peakTimeNormalized <= 0f || resolved.peakTimeNormalized >= 1f)
            resolved.peakTimeNormalized = 0.2f;
        if (resolved.criticalScaleMultiplier < 1f)
            resolved.criticalScaleMultiplier = 1f;
        return resolved;
    }
}
