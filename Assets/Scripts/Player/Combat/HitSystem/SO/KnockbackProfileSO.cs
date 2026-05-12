using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Knockback Profile")]
public sealed class KnockbackProfileSO : ScriptableObject
{
    [Header("Knockback")]
    [TextArea(2,4)]
    public string description;
    public KnockbackLevel level = KnockbackLevel.Light;
    public Vector2 knockback;
    [Min(0f)] public float randomVariance = 0f;
    public KnockbackApplyMode applyMode = KnockbackApplyMode.Additive;
    public KnockbackDirectionMode directionMode = KnockbackDirectionMode.AttackVector;
}


public enum KnockbackApplyMode
{
    Additive,
    Override
}

public enum KnockbackDirectionMode
{ 
    AttackVector,
    AttackerDir,
    AwayFromAttackerX
}

public enum KnockbackLevel
{
    None = 0,
    Light = 1,
    Medium = 2,
    Heavy = 3,
    Launch = 4
}

public enum KnockbackResistanceLevel
{
    None = 0,
    Light = 1,
    Medium = 2,
    Heavy = 3,
    Immovable = 4
}

public static class KnockbackLevelUtility
{
    public static KnockbackLevel ResolveAgainstResistance(KnockbackLevel attackLevel, KnockbackResistanceLevel resistanceLevel)
    {
        int resolved = Mathf.Clamp((int)attackLevel - (int)resistanceLevel, 0, (int)KnockbackLevel.Launch);
        return (KnockbackLevel)resolved;
    }

    public static KnockbackLevel Scale(KnockbackLevel level, float multiplier)
    {
        if (level == KnockbackLevel.None)
            return KnockbackLevel.None;

        float safeMultiplier = Mathf.Max(0f, multiplier);
        int scaled = Mathf.RoundToInt((int)level * safeMultiplier);
        scaled = Mathf.Clamp(scaled, 0, (int)KnockbackLevel.Launch);
        return (KnockbackLevel)scaled;
    }

    public static bool LocksMovement(KnockbackLevel level)
    {
        return level >= KnockbackLevel.Heavy;
    }

    public static float GetScale(KnockbackLevel sourceLevel, KnockbackLevel targetLevel)
    {
        if (sourceLevel == KnockbackLevel.None || targetLevel == KnockbackLevel.None)
            return 0f;

        int source = Mathf.Max(1, (int)sourceLevel);
        int target = Mathf.Clamp((int)targetLevel, 0, source);
        return (float)target / source;
    }
}
