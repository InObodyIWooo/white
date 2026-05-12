using UnityEngine;

public sealed class CombatHurtbox : MonoBehaviour
{
    [SerializeField] private DamageReceiver receiver;
    [Header("Impact FX")]
    [SerializeField] private Vector2 impactFxOffset;
    private Collider2D _hurtboxCollider;

    public DamageReceiver Receiver => receiver;

    private void Awake()
    {
        if (receiver == null)
            receiver = GetComponentInParent<DamageReceiver>();

        CacheHurtboxCollider();
    }

    public Vector2 ResolveImpactFxPoint(Vector2 attackDirection)
    {
        CacheHurtboxCollider();
        Vector2 point = _hurtboxCollider != null ? _hurtboxCollider.bounds.center : (Vector2)transform.position;

        Vector2 offset = impactFxOffset;
        if (Mathf.Abs(attackDirection.x) > 0.0001f)
            offset.x *= Mathf.Sign(attackDirection.x);

        return point + offset;
    }

    private void CacheHurtboxCollider()
    {
        if (_hurtboxCollider != null)
            return;

        _hurtboxCollider = GetComponent<Collider2D>();
        if (_hurtboxCollider == null)
            _hurtboxCollider = GetComponentInChildren<Collider2D>(true);
    }
}
