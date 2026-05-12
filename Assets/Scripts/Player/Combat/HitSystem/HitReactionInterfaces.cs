public interface ICombatFacingProvider
{
    int FacingSign { get; }
}

public interface IHitStaggerResistanceProvider
{
    float CurrentStaggerResistance { get; }
}

public interface IHitKnockbackResistanceProvider
{
    KnockbackResistanceLevel CurrentKnockbackResistance { get; }
}

public interface IHitReactionReceiver
{
    void RequestHitReaction(HitReactionRequest request);
}

public interface IHitstunReceiver
{
    void RequestHitstun(float duration);
}

public interface IElementalStatusTarget
{
    void SetElementalMoveSpeedMultiplier(float multiplier);
    void BeginElementalFreeze();
    void EndElementalFreeze();
}

public readonly struct HitReactionRequest
{
    public readonly HitResult Result;
    public readonly float HitstunDuration;
    public readonly bool InterruptCurrentAction;

    public HitReactionRequest(HitResult result, float hitstunDuration, bool interruptCurrentAction)
    {
        Result = result;
        HitstunDuration = hitstunDuration;
        InterruptCurrentAction = interruptCurrentAction;
    }
}
