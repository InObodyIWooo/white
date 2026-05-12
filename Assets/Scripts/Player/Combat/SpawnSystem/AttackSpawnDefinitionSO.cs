using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Attack Spawn Definition")]
public sealed class AttackSpawnDefinitionSO : ScriptableObject
{
    [Header("Prototype")]
    [SerializeField] private GameObject prototypePrefab;

    [Header("Animator")]
    [SerializeField] private RuntimeAnimatorController animatorController;
    [SerializeField, Min(0.01f)] private float animatorSpeed = 1f;

    [Header("Combat")]
    [SerializeField] private AttackData attackData;
    [SerializeField] private CombatAttackSpawnMotionMode motionMode = CombatAttackSpawnMotionMode.LinearVelocity;
    [SerializeField, Min(0f)] private float speed = 8f;
    [SerializeField, Min(0.01f)] private float lifetime = 2f;
    [SerializeField] private bool useRigidbody = true;
    [SerializeField] private bool returnOnAnyHit = true;
    [SerializeField] private bool deactivateOnSuccessfulHit = true;
    [SerializeField] private bool useHitMask = true;
    [SerializeField] private LayerMask hitMask = ~0;
    [SerializeField] private bool faceDirectionByScaleX = true;
    [SerializeField] private GameObject impactFxPrefab;

    [Header("Visual")]
    [SerializeField] private Vector3 scale = Vector3.one;
    [SerializeField] private bool overrideTint;
    [SerializeField] private Color tint = Color.white;

    public GameObject PrototypePrefab => prototypePrefab;
    public RuntimeAnimatorController AnimatorController => animatorController;
    public float AnimatorSpeed => animatorSpeed;
    public AttackData AttackData => attackData;
    public CombatAttackSpawnMotionMode MotionMode => motionMode;
    public float Speed => speed;
    public float Lifetime => lifetime;
    public bool UseRigidbody => useRigidbody;
    public bool ReturnOnAnyHit => returnOnAnyHit;
    public bool DeactivateOnSuccessfulHit => deactivateOnSuccessfulHit;
    public bool UseHitMask => useHitMask;
    public LayerMask HitMask => hitMask;
    public bool FaceDirectionByScaleX => faceDirectionByScaleX;
    public GameObject ImpactFxPrefab => impactFxPrefab;
    public Vector3 Scale => scale;
    public bool OverrideTint => overrideTint;
    public Color Tint => tint;
}
