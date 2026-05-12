using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyHealthUiBinder : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HitEffectController healthSource;
    [SerializeField] private Transform uiAnchor;

    [Header("Placement")]
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.2f, 0f);

    [Header("Behavior")]
    [SerializeField] private bool releaseViewWhenHealthDepleted = true;

    public HitEffectController HealthSource => healthSource;
    public Transform UiAnchor => uiAnchor != null ? uiAnchor : transform;
    public Vector3 WorldOffset => worldOffset;
    public bool IsValid => healthSource != null;
    public bool ReleaseViewWhenHealthDepleted => releaseViewWhenHealthDepleted;

    private void Reset()
    {
        ResolveReferences();
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
            ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        EnemyHealthBarManager.RequestRegister(this);
    }

    private void OnDisable()
    {
        EnemyHealthBarManager.RequestUnregister(this);
    }

    public Vector3 ResolveWorldPoint()
    {
        Transform anchor = UiAnchor;
        return anchor != null ? anchor.position + worldOffset : transform.position + worldOffset;
    }

    private void ResolveReferences()
    {
        if (healthSource == null)
            healthSource = GetComponentInChildren<HitEffectController>(true);
        if (uiAnchor == null)
            uiAnchor = transform;
    }
}
