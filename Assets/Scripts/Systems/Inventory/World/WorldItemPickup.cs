using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class WorldItemPickup : MonoBehaviour, IInteractable
{
    [Header("Item")]
    [SerializeField] private ItemDefinitionSO item;
    [SerializeField, Min(1)] private int quantity = 1;

    [Header("References")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Collider2D triggerCollider;
    [SerializeField] private Rigidbody2D body;

    [Header("Flight")]
    [SerializeField] private LayerMask landingMask = ~0;
    [SerializeField, Min(0f)] private float launchGravity = 20f;
    [SerializeField] private string airborneLayerName = "NoPlayerCollision";
    [SerializeField] private string collectibleLayerName = "Interactable";
    [SerializeField, Min(0f)] private float settleVelocityThreshold = 0.35f;
    [SerializeField, Min(0f)] private float settleAngularVelocityThreshold = 40f;
    [SerializeField, Min(0f)] private float settleContactTime = 0.08f;

    [Header("Hover")]
    [SerializeField, Min(0f)] private float hoverAmplitude = 0.08f;
    [SerializeField, Min(0f)] private float hoverFrequency = 2.5f;
    [SerializeField, Min(0f)] private float collectDelay = 0.05f;

    [Header("Collect Feedback")]
    [SerializeField, Min(0f)] private float collectShrinkDuration = 0.08f;
    [SerializeField, Min(0f)] private float collectDestroyDelay = 0.02f;

    private Vector3 _basePosition;
    private float _hoverTime;
    private Quaternion _restingRotation;
    private Vector3 _initialLocalScale;
    private readonly ContactPoint2D[] _landingContacts = new ContactPoint2D[8];
    private bool _canCollect;
    private bool _collected;
    private bool _isAirborne;
    private float _settleTimer;
    private int _defaultLayer;
    private int _airborneLayer = -1;
    private int _collectibleLayer = -1;

    public Transform InteractionTransform => transform;
    public ItemDefinitionSO Item => item;
    public int Quantity => quantity;

    private void Awake()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();
        if (triggerCollider == null)
            triggerCollider = GetComponent<Collider2D>();
        if (body == null)
            body = GetComponent<Rigidbody2D>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody2D>();

        _defaultLayer = gameObject.layer;
        _initialLocalScale = transform.localScale;
        ResolveRuntimeLayers();
        ConfigureBodyDefaults();
        ApplyCollectiblePhysicsState();
        RefreshVisuals();
        _basePosition = transform.position;
        _canCollect = true;
    }

    private void Update()
    {
        if (_collected)
            return;

        if (_isAirborne)
            return;

        _hoverTime += Time.deltaTime;
        Vector3 position = _basePosition;
        position.y += Mathf.Sin(_hoverTime * hoverFrequency) * hoverAmplitude;
        transform.position = position;
    }

    public void Initialize(ItemDefinitionSO itemDefinition, int itemQuantity = 1)
    {
        item = itemDefinition;
        quantity = Mathf.Max(1, itemQuantity);
        RefreshVisuals();
    }

    public void SetLandingMask(LayerMask mask)
    {
        landingMask = mask;
    }

    public void LaunchWithVelocity(Vector3 startPosition, Vector2 initialVelocity, float angularVelocity = 0f)
    {
        StopAllCoroutines();
        _canCollect = false;
        _collected = false;
        _isAirborne = true;
        _settleTimer = 0f;
        _hoverTime = 0f;
        _restingRotation = transform.rotation;
        transform.position = startPosition;
        transform.rotation = _restingRotation;
        _basePosition = startPosition;

        ApplyAirbornePhysicsState(startPosition, initialVelocity, angularVelocity);
    }

    public void LaunchFrom(Vector3 startPosition)
    {
        LaunchWithVelocity(startPosition, new Vector2(0f, 5f));
    }

    public void LaunchTo(Vector3 startPosition, Vector3 endPosition)
    {
        float duration = 0.35f;
        Vector2 start = startPosition;
        Vector2 end = endPosition;
        Vector2 velocity = new(
            (end.x - start.x) / duration,
            (end.y - start.y + 0.5f * launchGravity * duration * duration) / duration);

        LaunchWithVelocity(startPosition, velocity);
    }

    public bool CanInteract(PlayerInteractor interactor)
    {
        return !_collected && !_isAirborne && _canCollect && item != null;
    }

    public bool Interact(PlayerInteractor interactor)
    {
        if (!CanInteract(interactor))
            return false;

        PlayerEquipmentController equipmentController = ResolveEquipmentController(interactor);
        if (!InventoryService.Instance.TryAddItem(item, quantity, equipmentController))
            return false;

        _collected = true;
        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.simulated = false;
        }
        if (triggerCollider != null)
            triggerCollider.enabled = false;
        StopAllCoroutines();
        StartCoroutine(CollectAndAbsorbRoutine(interactor != null ? interactor.transform : null));
        return true;
    }

    private static PlayerEquipmentController ResolveEquipmentController(PlayerInteractor interactor)
    {
        if (interactor == null)
            return null;

        PlayerController player = interactor.GetComponentInParent<PlayerController>();
        return player != null ? player.EquipmentController : null;
    }

    private void FixedUpdate()
    {
        if (_collected || !_isAirborne || body == null)
            return;

        bool canSettle = HasLandingContact();
        if (!canSettle)
        {
            _settleTimer = 0f;
            return;
        }

        bool nearlyStopped = body.IsSleeping()
            || (body.velocity.sqrMagnitude <= settleVelocityThreshold * settleVelocityThreshold
                && Mathf.Abs(body.angularVelocity) <= settleAngularVelocityThreshold);

        if (!nearlyStopped)
        {
            _settleTimer = 0f;
            return;
        }

        _settleTimer += Time.fixedDeltaTime;
        if (body.IsSleeping() || _settleTimer >= settleContactTime)
            SettleFromPhysics();
    }

    private IEnumerator EnableCollectAfterDelay()
    {
        if (collectDelay > 0f)
            yield return new WaitForSeconds(collectDelay);

        _canCollect = true;
    }

    private IEnumerator CollectAndAbsorbRoutine(Transform targetTransform)
    {
        Vector3 startScale = transform.localScale;
        if (collectShrinkDuration > 0f && spriteRenderer != null && spriteRenderer.enabled)
        {
            Color startColor = spriteRenderer.color;
            float elapsed = 0f;
            while (elapsed < collectShrinkDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / collectShrinkDuration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                transform.localScale = Vector3.LerpUnclamped(startScale, Vector3.zero, eased);

                Color color = startColor;
                color.a = Mathf.LerpUnclamped(startColor.a, 0f, eased);
                spriteRenderer.color = color;
                yield return null;
            }
        }

        if (spriteRenderer != null)
            spriteRenderer.enabled = false;

        PickupFeedbackService.TryShowWorldPickup(item, quantity, transform.position, targetTransform);

        if (collectDestroyDelay > 0f)
            yield return new WaitForSeconds(collectDestroyDelay);

        Destroy(gameObject);
    }

    private void ConfigureBodyDefaults()
    {
        if (body == null)
            return;

        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.sleepMode = RigidbodySleepMode2D.StartAwake;
        body.gravityScale = 0f;
    }

    private void ApplyAirbornePhysicsState(Vector3 startPosition, Vector2 initialVelocity, float angularVelocity)
    {
        if (body == null)
            return;

        transform.position = startPosition;
        ApplyLayer(_airborneLayer);

        if (triggerCollider != null)
        {
            triggerCollider.enabled = true;
            triggerCollider.isTrigger = false;
        }

        body.bodyType = RigidbodyType2D.Dynamic;
        body.simulated = true;
        body.gravityScale = ResolveGravityScale();
        body.velocity = initialVelocity;
        body.angularVelocity = angularVelocity;
        body.WakeUp();
    }

    private void ApplyCollectiblePhysicsState()
    {
        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.gravityScale = 0f;
            body.bodyType = RigidbodyType2D.Kinematic;
            body.simulated = true;
        }

        if (triggerCollider != null)
        {
            triggerCollider.enabled = true;
            triggerCollider.isTrigger = true;
        }

        ApplyLayer(_collectibleLayer);
    }

    private void SettleFromPhysics()
    {
        _isAirborne = false;
        _settleTimer = 0f;
        transform.rotation = _restingRotation;
        _basePosition = transform.position;
        ApplyCollectiblePhysicsState();
        StopAllCoroutines();
        StartCoroutine(EnableCollectAfterDelay());
    }

    private bool HasLandingContact()
    {
        if (triggerCollider == null)
            return false;

        ContactFilter2D filter = new()
        {
            useLayerMask = true,
            layerMask = landingMask,
            useTriggers = false
        };

        int hitCount = triggerCollider.GetContacts(filter, _landingContacts);
        for (int i = 0; i < hitCount; i++)
        {
            if (_landingContacts[i].normal.y > 0.1f)
                return true;
        }

        return false;
    }

    private float ResolveGravityScale()
    {
        float gravityMagnitude = Mathf.Abs(Physics2D.gravity.y);
        if (gravityMagnitude <= 0.0001f)
            return 0f;

        return launchGravity / gravityMagnitude;
    }

    private void ResolveRuntimeLayers()
    {
        _airborneLayer = ResolveLayer(airborneLayerName, _defaultLayer);
        _collectibleLayer = ResolveLayer(collectibleLayerName, _defaultLayer);
    }

    private static int ResolveLayer(string layerName, int fallbackLayer)
    {
        if (!string.IsNullOrWhiteSpace(layerName))
        {
            int layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0)
                return layer;
        }

        return fallbackLayer;
    }

    private void ApplyLayer(int targetLayer)
    {
        if (targetLayer >= 0)
            gameObject.layer = targetLayer;
    }

    private void RefreshVisuals()
    {
        if (spriteRenderer == null)
            return;

        spriteRenderer.sprite = item != null ? item.icon : null;
        spriteRenderer.enabled = spriteRenderer.sprite != null;
        spriteRenderer.color = Color.white;
        transform.localScale = _initialLocalScale == Vector3.zero ? Vector3.one : _initialLocalScale;
    }
}
