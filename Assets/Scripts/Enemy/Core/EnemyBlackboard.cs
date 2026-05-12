using UnityEngine;

public sealed class EnemyBlackboard
{
    public Transform Target;
    public Vector2 LastKnownTargetPosition;
    public float DistanceToTarget = float.PositiveInfinity;
    public bool HasLineOfSight;
    public float TimeSinceLastSeen;
    public float HitstunTimer;
    public bool HitstunLocksMovement;
    public bool IsDead;

    public bool HasTarget => Target != null;

    public void ClearTarget()
    {
        Target = null;
        DistanceToTarget = float.PositiveInfinity;
        HasLineOfSight = false;
    }
}
