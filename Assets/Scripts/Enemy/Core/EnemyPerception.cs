using UnityEngine;

public sealed class EnemyPerception : MonoBehaviour
{
    [Header("Detection")]
    [SerializeField, Min(0f)] private float detectRadius = 8f;
    [SerializeField, Min(0f)] private float loseRadius = 10f;
    [SerializeField] private LayerMask targetMask = ~0;
    [SerializeField] private bool useHorizontalDistance = true;

    [Header("Line Of Sight")]
    [SerializeField] private bool requireLineOfSight;
    [SerializeField] private Transform eyePoint;
    [SerializeField] private LayerMask obstacleMask;

    [Header("Forced Target (Optional)")]
    [SerializeField] private Transform forcedTarget;

    private readonly Collider2D[] _overlapBuffer = new Collider2D[16];

    public Transform ForcedTarget
    {
        get => forcedTarget;
        set => forcedTarget = value;
    }

    public void Tick(EnemyBlackboard blackboard)
    {
        if (blackboard == null)
            return;

        Transform target = ResolveTarget(blackboard.Target);
        if (target == null)
        {
            blackboard.TimeSinceLastSeen += Time.deltaTime;
            blackboard.ClearTarget();
            return;
        }

        Vector2 selfPos = transform.position;
        Vector2 targetPos = target.position;
        float distance = useHorizontalDistance
            ? Mathf.Abs(targetPos.x - selfPos.x)
            : Vector2.Distance(selfPos, targetPos);
        bool hasLos = HasLineOfSight(targetPos);

        blackboard.Target = target;
        blackboard.DistanceToTarget = distance;
        blackboard.HasLineOfSight = hasLos;
        if (hasLos)
        {
            blackboard.LastKnownTargetPosition = targetPos;
            blackboard.TimeSinceLastSeen = 0f;
        }
        else
        {
            blackboard.TimeSinceLastSeen += Time.deltaTime;
        }
    }

    private Transform ResolveTarget(Transform currentTarget)
    {
        if (forcedTarget != null)
            return forcedTarget;

        if (currentTarget != null)
        {
            float keepDistance = Mathf.Max(detectRadius, loseRadius);
            float d = useHorizontalDistance
                ? Mathf.Abs(currentTarget.position.x - transform.position.x)
                : Vector2.Distance(transform.position, currentTarget.position);
            if (d <= keepDistance)
                return currentTarget;
        }

        return FindNearestTarget();
    }

    private Transform FindNearestTarget()
    {
        int count = Physics2D.OverlapCircleNonAlloc(transform.position, detectRadius, _overlapBuffer, targetMask);
        if (count <= 0)
            return null;

        Transform best = null;
        float bestSqr = float.PositiveInfinity;
        Vector2 selfPos = transform.position;

        for (int i = 0; i < count; i++)
        {
            Collider2D col = _overlapBuffer[i];
            if (col == null)
                continue;

            Transform candidate = ResolveTargetRoot(col);
            if (candidate == null)
                continue;
            if (candidate == transform || candidate.IsChildOf(transform))
                continue;

            float sqr = ((Vector2)candidate.position - selfPos).sqrMagnitude;
            if (sqr >= bestSqr)
                continue;

            if (requireLineOfSight && !HasLineOfSight(candidate.position))
                continue;

            best = candidate;
            bestSqr = sqr;
        }

        return best;
    }

    private Transform ResolveTargetRoot(Collider2D col)
    {
        if (col == null)
            return null;

        DamageReceiver receiver = col.GetComponentInParent<DamageReceiver>();
        if (receiver != null)
            return receiver.transform;

        if (col.attachedRigidbody != null)
            return col.attachedRigidbody.transform;

        return col.transform;
    }

    private bool HasLineOfSight(Vector2 targetPos)
    {
        if (!requireLineOfSight)
            return true;

        Vector2 origin = eyePoint != null ? (Vector2)eyePoint.position : (Vector2)transform.position;
        Vector2 delta = targetPos - origin;
        float distance = delta.magnitude;
        if (distance <= 0.0001f)
            return true;

        if (obstacleMask.value == 0)
            return true;

        RaycastHit2D hit = Physics2D.Raycast(origin, delta / distance, distance, obstacleMask);
        return hit.collider == null;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectRadius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, loseRadius);
    }
#endif
}
