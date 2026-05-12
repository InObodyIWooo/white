using System;

public enum CombatTag
{
    Attack = 0,
    Skill = 1,
    Charge = 2,
    ChargeRelease = 3,
    Derived = 4,
    Hold = 5,
    Projectile = 6,
    SwordWave = 7
}

public enum CombatResourceComparisonOperator
{
    GreaterOrEqual = 0,
    GreaterThan = 1,
    LessOrEqual = 2,
    LessThan = 3
}

public enum CombatResourceTransactionOperation
{
    Consume = 0,
    Gain = 1,
    DrainPerSecond = 2
}

public enum CombatResourceInsufficientPolicy
{
    BlockEnter = 0,
    RequestActionEnd = 1,
    ForceRelease = 2,
    Ignore = 3
}

[Serializable]
public struct CombatResourceRequirement
{
    public ResourceId resourceId;
    public CombatResourceComparisonOperator comparison;
    public float value;
}

[Serializable]
public struct CombatResourceTransaction
{
    public ResourceId resourceId;
    public CombatResourceTransactionOperation operation;
    public float value;
    public CombatResourceInsufficientPolicy insufficientPolicy;
}
