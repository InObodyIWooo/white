using UnityEngine;

public enum AfterimageEmitMode
{
    StateDriven = 0,
    AlwaysOn = 1
}

public sealed class FxAfterimageEmitter : MonoBehaviour
{
    [SerializeField] private GameObject ghostPrefab;
    [SerializeField] private SpriteRenderer sourceRenderer;
    [SerializeField] private Transform sourceTransform;
    [SerializeField] private AfterimageEmitMode emitMode = AfterimageEmitMode.StateDriven;
    [SerializeField, Min(0.01f)] private float emitInterval = 0.04f;
    [SerializeField, Min(0.01f)] private float ghostLifetime = 0.12f;
    [SerializeField, Min(0f)] private float minMoveDistance = 0.02f;
    [Header("Guard Success Burst")]
    [SerializeField] private bool enableGuardSuccessBurst = true;
    [SerializeField, Min(1)] private int guardSuccessBurstCount = 1;
    [SerializeField, Min(0f)] private float guardSuccessBurstInterval = 0.02f;
    [SerializeField, Min(0.01f)] private float guardSuccessLifetime = 0.16f;
    [SerializeField, Min(0.5f)] private float guardSuccessEndScale = 1.18f;
    [SerializeField] private Vector2 guardSuccessOffset = new Vector2(0.08f, 0f);
    [SerializeField] private bool guardSuccessOffsetUseFacing = true;
    [SerializeField] private bool guardSuccessFollowSource = true;
    [SerializeField] private bool guardSuccessOverrideColor = true;
    [SerializeField] private Color guardSuccessColor = new Color(0.16f, 0.30f, 0.95f, 0.82f);

    private bool _isEmitting;
    private float _emitTimer;
    private Vector3 _lastEmitPosition;
    private int _guardBurstRemaining;
    private float _guardBurstTimer;
    private int _guardBurstFacingSign = 1;

    private void Awake()
    {
        if (sourceRenderer == null)
            sourceRenderer = GetComponentInChildren<SpriteRenderer>(true);
        if (sourceTransform == null && sourceRenderer != null)
            sourceTransform = sourceRenderer.transform;
        if (sourceTransform == null)
            sourceTransform = transform;
        _lastEmitPosition = sourceTransform.position;
    }

    private void OnDisable()
    {
        _isEmitting = false;
        _emitTimer = 0f;
        _guardBurstRemaining = 0;
        _guardBurstTimer = 0f;
    }

    private void OnEnable()
    {
        if (emitMode == AfterimageEmitMode.AlwaysOn)
            SetEmittingInternal(true);
    }

    private void Update()
    {
        if (ghostPrefab == null || sourceRenderer == null || sourceTransform == null)
            return;

        TickContinuousEmit();
        TickGuardSuccessBurst();
    }

    public void SetEmitting(bool value)
    {
        bool target = emitMode == AfterimageEmitMode.AlwaysOn ? true : value;
        SetEmittingInternal(target);
    }

    private void SetEmittingInternal(bool value)
    {
        bool changed = _isEmitting != value;
        _isEmitting = value;
        if (_isEmitting && changed)
        {
            _emitTimer = 0f;
            _lastEmitPosition = sourceTransform != null ? sourceTransform.position : transform.position;
        }
    }

    public void PlayGuardSuccessBurst(int facingSign)
    {
        if (!enableGuardSuccessBurst)
            return;

        if (ghostPrefab == null || sourceRenderer == null || sourceTransform == null)
            return;

        _guardBurstFacingSign = facingSign < 0 ? -1 : 1;
        int burstCount = Mathf.Max(1, guardSuccessBurstCount);

        SpawnGuardSuccessGhost(_guardBurstFacingSign);

        _guardBurstRemaining = Mathf.Max(0, burstCount - 1);
        _guardBurstTimer = guardSuccessBurstInterval;
    }

    private void TickContinuousEmit()
    {
        if (!_isEmitting)
            return;

        _emitTimer -= Time.deltaTime;
        if (_emitTimer > 0f)
            return;

        Vector3 pos = sourceTransform.position;
        if ((pos - _lastEmitPosition).sqrMagnitude < minMoveDistance * minMoveDistance)
            return;

        SpawnGhost(pos, sourceTransform.rotation, ghostLifetime, 1f, false, Color.white, false);
        _lastEmitPosition = pos;
        _emitTimer = emitInterval;
    }

    private void TickGuardSuccessBurst()
    {
        if (_guardBurstRemaining <= 0)
            return;

        _guardBurstTimer -= Time.unscaledDeltaTime;
        if (_guardBurstTimer > 0f)
            return;

        SpawnGuardSuccessGhost(_guardBurstFacingSign);

        _guardBurstRemaining--;
        _guardBurstTimer = guardSuccessBurstInterval;
    }

    private void SpawnGuardSuccessGhost(int facingSign)
    {
        Vector3 pos = sourceTransform.position + ResolveGuardBurstOffset(facingSign);
        SpawnGhost(
            pos,
            sourceTransform.rotation,
            guardSuccessLifetime,
            guardSuccessEndScale,
            guardSuccessOverrideColor,
            guardSuccessColor,
            guardSuccessFollowSource);
    }

    private Vector3 ResolveGuardBurstOffset(int facingSign)
    {
        Vector2 offset = guardSuccessOffset;
        if (guardSuccessOffsetUseFacing)
            offset.x *= facingSign < 0 ? -1f : 1f;
        return offset;
    }

    private void SpawnGhost(
        Vector3 position,
        Quaternion rotation,
        float lifetime,
        float endScaleMultiplier,
        bool overrideColor,
        Color colorOverride,
        bool followSource)
    {
        FxSpawnRequest request = FxSpawnRequest.At(ghostPrefab, position, rotation, null).WithLifetime(lifetime);
        FxHandle handle = FxPoolManager.PlayGlobal(request);

        GameObject spawned = handle.GameObject;
        if (spawned == null)
            spawned = Instantiate(ghostPrefab, position, rotation);

        if (spawned == null)
            return;

        FxAfterimageGhost ghost = spawned.GetComponentInChildren<FxAfterimageGhost>(true);
        if (ghost != null)
        {
            if (followSource && sourceTransform != null)
            {
                Vector3 localOffset = sourceTransform.InverseTransformPoint(position);
                ghost.SetFollowTarget(sourceTransform, localOffset);
            }
            else
            {
                ghost.ClearFollowTarget();
            }

            ghost.CaptureFrom(sourceRenderer, lifetime, overrideColor, colorOverride, endScaleMultiplier);
        }
    }
}
