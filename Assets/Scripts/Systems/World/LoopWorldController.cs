using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class LoopWorldController : MonoBehaviour
{
    [SerializeField] private Transform worldRoot;
    [SerializeField] private Transform target;
    [SerializeField] private bool autoResolvePlayerTarget = true;

    [Header("Loop Settings")]
    [SerializeField, Min(0.01f)] private float loopLength = 20f;
    [SerializeField] private float leftWrapThreshold = 0f;
    [SerializeField] private float rightWrapThreshold = 10f;
    [SerializeField, Min(0f)] private float wrapCooldown = 0.05f;
    [SerializeField] private bool processInLateUpdate = true;
    [SerializeField] private bool syncPhysicsTransformsAfterWrap = true;

    [Header("Synchronized Roots")]
    [SerializeField] private Transform[] synchronizedRoots;

    [Header("Debug")]
    [SerializeField] private bool drawThresholdGizmos = true;
    [SerializeField] private Color thresholdColor = new Color(0.25f, 1f, 0.85f, 0.9f);
    [SerializeField, Min(0.1f)] private float gizmoHeight = 8f;

    public event Action<float> Wrapped;

    private readonly List<Transform> _shiftTargets = new();
    private float _wrapCooldownTimer;

    private void Awake()
    {
        ResolveReferences();
        RebuildShiftTargets();
    }

    private void OnEnable()
    {
        ResolveReferences();
        RebuildShiftTargets();
        PlayerController.Spawned += OnPlayerSpawned;
        PlayerController.Despawned += OnPlayerDespawned;
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        PlayerController.Despawned -= OnPlayerDespawned;
    }

    private void Update()
    {
        if (processInLateUpdate)
        {
            TickCooldown();
            return;
        }

        TickCooldown();
        TryWrap();
    }

    private void LateUpdate()
    {
        if (!processInLateUpdate)
            return;

        TryWrap();
    }

    public void SetTarget(Transform value)
    {
        target = value;
    }

    public void SetWorldRoot(Transform value)
    {
        worldRoot = value;
        RebuildShiftTargets();
    }

    public bool TryWrap()
    {
        if (_wrapCooldownTimer > 0f)
            return false;

        ResolveReferences();
        if (worldRoot == null || target == null || loopLength <= 0.0001f)
            return false;

        float relativeX = target.position.x - worldRoot.position.x;
        if (relativeX > rightWrapThreshold)
            return ApplyWrap(+loopLength);

        if (relativeX < leftWrapThreshold)
            return ApplyWrap(-loopLength);

        return false;
    }

    public bool ForceWrapRight()
    {
        ResolveReferences();
        return ApplyWrap(+Mathf.Abs(loopLength));
    }

    public bool ForceWrapLeft()
    {
        ResolveReferences();
        return ApplyWrap(-Mathf.Abs(loopLength));
    }

    private bool ApplyWrap(float deltaX)
    {
        if (Mathf.Approximately(deltaX, 0f))
            return false;

        RebuildShiftTargets();
        if (_shiftTargets.Count == 0)
            return false;

        Vector3 delta = new Vector3(deltaX, 0f, 0f);
        for (int i = 0; i < _shiftTargets.Count; i++)
        {
            Transform t = _shiftTargets[i];
            if (t == null)
                continue;

            t.position += delta;
        }

        if (syncPhysicsTransformsAfterWrap)
            Physics2D.SyncTransforms();

        _wrapCooldownTimer = wrapCooldown;
        Wrapped?.Invoke(deltaX);
        return true;
    }

    private void TickCooldown()
    {
        if (_wrapCooldownTimer > 0f)
            _wrapCooldownTimer = Mathf.Max(0f, _wrapCooldownTimer - Time.deltaTime);
    }

    private void ResolveReferences()
    {
        if (worldRoot == null)
            worldRoot = transform;

        if (!autoResolvePlayerTarget || target != null)
            return;

        PlayerController player = FindObjectOfType<PlayerController>(true);
        if (player != null)
            target = player.transform;
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (!autoResolvePlayerTarget || player == null)
            return;

        if (target == null)
            target = player.transform;
    }

    private void OnPlayerDespawned(PlayerController player)
    {
        if (player == null || target != player.transform)
            return;

        target = null;
    }

    private void RebuildShiftTargets()
    {
        _shiftTargets.Clear();
        AddShiftTarget(worldRoot);

        if (synchronizedRoots == null)
            return;

        for (int i = 0; i < synchronizedRoots.Length; i++)
            AddShiftTarget(synchronizedRoots[i]);
    }

    private void AddShiftTarget(Transform candidate)
    {
        if (candidate == null || _shiftTargets.Contains(candidate))
            return;

        _shiftTargets.Add(candidate);
    }

    private void OnValidate()
    {
        loopLength = Mathf.Max(0.01f, loopLength);
        if (rightWrapThreshold < leftWrapThreshold)
            rightWrapThreshold = leftWrapThreshold;
        wrapCooldown = Mathf.Max(0f, wrapCooldown);
        gizmoHeight = Mathf.Max(0.1f, gizmoHeight);
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawThresholdGizmos)
            return;

        Transform root = worldRoot != null ? worldRoot : transform;
        if (root == null)
            return;

        Vector3 left = new Vector3(root.position.x + leftWrapThreshold, root.position.y, root.position.z);
        Vector3 right = new Vector3(root.position.x + rightWrapThreshold, root.position.y, root.position.z);
        Vector3 topOffset = Vector3.up * gizmoHeight * 0.5f;
        Vector3 bottomOffset = Vector3.down * gizmoHeight * 0.5f;

        Gizmos.color = thresholdColor;
        Gizmos.DrawLine(left + bottomOffset, left + topOffset);
        Gizmos.DrawLine(right + bottomOffset, right + topOffset);
        Gizmos.DrawLine(left, right);
    }
}
