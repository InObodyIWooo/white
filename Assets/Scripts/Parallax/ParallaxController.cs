using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ParallaxController : MonoBehaviour
{
    [Header("Targets")]
    [SerializeField] private Transform target;
    [SerializeField] private Transform motionTarget;
    [SerializeField] private Transform loopReferenceTarget;
    [SerializeField] private bool autoUseMainCamera = true;

    [Header("Initialization")]
    [SerializeField] private Transform initialAlignmentTarget;
    [SerializeField] private bool preferInitialAlignmentTarget = true;
    [SerializeField] private bool autoUseSceneAlignmentAnchor = true;
    [SerializeField] private Vector3 initialReferenceOffset;

    [Header("Tracking")]
    [SerializeField] private bool ignoreTinyDelta = true;
    [SerializeField] private Vector2 minDelta = new Vector2(0.0001f, 0.0001f);
    [SerializeField] private List<ParallaxLayer> layers = new List<ParallaxLayer>();

    private Vector3 _lastMotionPos;
    private bool _autoAssignedTarget;
    private bool _autoAssignedMotionTarget;
    private bool _autoAssignedLoopReferenceTarget;
    private bool _usingSceneManagerFallback;
    private Coroutine _deferredMotionSyncRoutine;
    private bool _suspendTracking;
    private float _initialWorldZ;
    private bool _hasInitialWorldZ;

    private void Awake()
    {
        RefreshCameraBinding(resetMotionPosition: false);
        _initialWorldZ = transform.position.z;
        _hasInitialWorldZ = true;

        foreach (ParallaxLayer layer in layers)
        {
            layer?.Initialize();
        }

        ResetMotionPosition();
    }

    private void OnEnable()
    {
        SubscribeSceneLoadedEvent();
        PlayerController.Spawned += OnPlayerSpawned;
        StartDeferredMotionSync();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        UnsubscribeSceneLoadedEvent();
        StopDeferredMotionSync();
    }

    private void LateUpdate()
    {
        if (_suspendTracking)
            return;
        if (motionTarget == null) return;

        Vector3 delta = motionTarget.position - _lastMotionPos;
        if (ignoreTinyDelta)
        {
            if (Mathf.Abs(delta.x) < minDelta.x) delta.x = 0f;
            if (Mathf.Abs(delta.y) < minDelta.y) delta.y = 0f;
        }
        if (delta.sqrMagnitude <= 0f) return;

        Vector3 loopRefPos = loopReferenceTarget != null ? loopReferenceTarget.position : motionTarget.position;

        foreach (ParallaxLayer layer in layers)
        {
            if (layer == null) continue;
            layer.ApplyDelta(delta);
            layer.HandleLoop(loopRefPos);
        }

        _lastMotionPos = motionTarget.position;
    }

    public void SetMotionTarget(Transform value, bool resetPosition = true)
    {
        motionTarget = value;
        _autoAssignedMotionTarget = false;
        if (resetPosition && motionTarget != null)
            _lastMotionPos = motionTarget.position;
    }

    public void SetInitialAlignmentTarget(Transform value)
    {
        initialAlignmentTarget = value;
    }

    private void SubscribeSceneLoadedEvent()
    {
        if (AppManager.Instance != null)
        {
            AppManager.SceneLoaded += OnSceneLoaded;
            _usingSceneManagerFallback = false;
            return;
        }

        SceneManager.sceneLoaded += OnSceneLoaded;
        _usingSceneManagerFallback = true;
    }

    private void UnsubscribeSceneLoadedEvent()
    {
        if (_usingSceneManagerFallback)
            SceneManager.sceneLoaded -= OnSceneLoaded;
        else
            AppManager.SceneLoaded -= OnSceneLoaded;

        _usingSceneManagerFallback = false;
    }

    private void OnSceneLoaded(Scene _, LoadSceneMode __)
    {
        StartDeferredMotionSync();
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (player == null)
            return;
        if (!gameObject.scene.IsValid() || player.gameObject.scene != gameObject.scene)
            return;

        StartDeferredMotionSync();
    }

    private void RefreshCameraBinding(bool resetMotionPosition)
    {
        Transform previousTarget = target;
        Transform resolvedTarget = autoUseMainCamera ? ResolveAutoTarget() : target;

        if (resolvedTarget != null && (target == null || _autoAssignedTarget))
        {
            target = resolvedTarget;
            _autoAssignedTarget = true;
        }

        if (motionTarget == null || _autoAssignedMotionTarget || motionTarget == previousTarget)
        {
            motionTarget = target;
            _autoAssignedMotionTarget = motionTarget != null;
        }

        if (loopReferenceTarget == null || _autoAssignedLoopReferenceTarget || loopReferenceTarget == previousTarget)
        {
            loopReferenceTarget = target;
            _autoAssignedLoopReferenceTarget = loopReferenceTarget != null;
        }

        if (resetMotionPosition)
            ResetMotionPosition();
    }

    private static Transform ResolveAutoTarget()
    {
        AppManager appManager = AppManager.Instance;
        if (appManager != null && appManager.MainCamera != null)
            return appManager.MainCamera.transform;

        Camera cam = Camera.main;
        if (cam != null)
            return cam.transform;

        Camera fallback = FindObjectOfType<Camera>(true);
        return fallback != null ? fallback.transform : null;
    }

    private void ResetMotionPosition()
    {
        if (motionTarget != null)
            _lastMotionPos = motionTarget.position;
    }

    private void StartDeferredMotionSync()
    {
        StopDeferredMotionSync();
        _suspendTracking = true;
        RefreshCameraBinding(resetMotionPosition: false);
        AlignRootToReferencePosition();
        _deferredMotionSyncRoutine = StartCoroutine(DeferredMotionSyncRoutine());
    }

    private void StopDeferredMotionSync()
    {
        if (_deferredMotionSyncRoutine == null)
            return;

        StopCoroutine(_deferredMotionSyncRoutine);
        _deferredMotionSyncRoutine = null;
    }

    private IEnumerator DeferredMotionSyncRoutine()
    {
        yield return null;
        yield return new WaitForEndOfFrame();
        yield return null;

        RefreshCameraBinding(resetMotionPosition: false);
        AlignRootToReferencePosition();
        ResetMotionPosition();
        _suspendTracking = false;
        _deferredMotionSyncRoutine = null;
    }

    private void AlignRootToReferencePosition()
    {
        Transform alignmentTarget = ResolveInitialAlignmentTarget();
        if (alignmentTarget == null)
            return;

        float z = (_hasInitialWorldZ ? _initialWorldZ : transform.position.z) + initialReferenceOffset.z;
        transform.position = new Vector3(
            alignmentTarget.position.x + initialReferenceOffset.x,
            alignmentTarget.position.y + initialReferenceOffset.y,
            z);
    }

    private Transform ResolveInitialAlignmentTarget()
    {
        if (preferInitialAlignmentTarget)
        {
            if (initialAlignmentTarget != null)
                return initialAlignmentTarget;

            if (autoUseSceneAlignmentAnchor)
            {
                SceneAlignmentAnchor sceneAnchor = SceneAlignmentAnchor.FindForScene(gameObject.scene);
                if (sceneAnchor != null && sceneAnchor.ParallaxAnchor != null)
                    return sceneAnchor.ParallaxAnchor;
            }
        }

        if (motionTarget != null)
            return motionTarget;

        return target;
    }
}
