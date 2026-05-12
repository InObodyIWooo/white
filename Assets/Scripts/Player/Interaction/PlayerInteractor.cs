using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerInteractor : MonoBehaviour
{
    [Header("Detection")]
    [SerializeField, Min(0.1f)] private float interactionRadius = 1.25f;
    [SerializeField] private Vector2 interactionOffset = new(0.4f, 0f);
    [SerializeField] private LayerMask interactionMask = ~0;
    [SerializeField] private bool includeTriggers = true;

    [Header("References")]
    [SerializeField] private PlayerFacing facing;
    [SerializeField] private PlayerAnimatorDriver animatorDriver;

    private readonly Collider2D[] _overlapResults = new Collider2D[16];
    private Collider2D[] _selfColliders;

    public IInteractable CurrentTarget => FindBestInteractable();

    private void Awake()
    {
        if (facing == null)
            facing = GetComponentInChildren<PlayerFacing>(true);
        if (animatorDriver == null)
            animatorDriver = GetComponentInChildren<PlayerAnimatorDriver>(true);

        CacheSelfColliders();
    }

    public bool TryInteract()
    {
        IInteractable interactable = FindBestInteractable();
        if (interactable == null)
            return false;

        return interactable.Interact(this);
    }

    public void FaceTowards(Vector3 worldPosition)
    {
        if (facing == null)
            return;

        float deltaX = worldPosition.x - transform.position.x;
        if (Mathf.Abs(deltaX) < 0.01f)
            return;

        facing.SetFacing(deltaX >= 0f ? 1 : -1);
    }

    public void TriggerChestOpenAnimation(Vector3 targetPosition)
    {
        FaceTowards(targetPosition);
        animatorDriver?.TriggerChestOpen();
    }

    public Vector3 GetInteractionOrigin()
    {
        Vector2 offset = interactionOffset;
        if (facing != null && facing.Facing < 0)
            offset.x = -Mathf.Abs(offset.x);
        else
            offset.x = Mathf.Abs(offset.x);

        return transform.position + (Vector3)offset;
    }

    private IInteractable FindBestInteractable()
    {
        Vector3 origin = GetInteractionOrigin();
        ContactFilter2D filter = new()
        {
            useLayerMask = true,
            layerMask = interactionMask,
            useTriggers = includeTriggers
        };

        int hitCount = Physics2D.OverlapCircle((Vector2)origin, interactionRadius, filter, _overlapResults);
        IInteractable best = null;
        float bestSqrDistance = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = _overlapResults[i];
            if (hit == null || IsSelfCollider(hit))
                continue;

            IInteractable interactable = ResolveInteractable(hit);
            if (interactable == null || !interactable.CanInteract(this))
                continue;

            Transform targetTransform = interactable.InteractionTransform != null
                ? interactable.InteractionTransform
                : hit.transform;

            float sqrDistance = (targetTransform.position - origin).sqrMagnitude;
            if (sqrDistance >= bestSqrDistance)
                continue;

            best = interactable;
            bestSqrDistance = sqrDistance;
        }

        return best;
    }

    private IInteractable ResolveInteractable(Collider2D hit)
    {
        if (hit == null)
            return null;

        Component[] components = hit.GetComponentsInParent<Component>(true);
        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] is IInteractable interactable)
                return interactable;
        }

        return null;
    }

    private bool IsSelfCollider(Collider2D hit)
    {
        if (hit == null || _selfColliders == null)
            return false;

        for (int i = 0; i < _selfColliders.Length; i++)
        {
            if (_selfColliders[i] == hit)
                return true;
        }

        return false;
    }

    private void CacheSelfColliders()
    {
        _selfColliders = GetComponentsInChildren<Collider2D>(true);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(GetInteractionOrigin(), interactionRadius);
    }
#endif
}
