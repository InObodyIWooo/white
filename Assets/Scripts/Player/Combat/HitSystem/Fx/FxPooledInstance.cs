using UnityEngine;

public sealed class FxPooledInstance : MonoBehaviour
{
    private FxPoolManager _pool;
    private GameObject _prefab;
    private FxAutoPlay[] _autoPlay;
    private Vector3 _defaultScale;
    private bool _released;
    private bool _followActive;
    private Transform _followTarget;
    private Vector3 _followOffset;
    private Quaternion _followLocalRotation;

    public GameObject Prefab => _prefab;

    private void Awake()
    {
        _defaultScale = transform.localScale;
        CacheAutoPlay();
    }

    private void OnEnable()
    {
        _released = false;
        if (_autoPlay == null || _autoPlay.Length == 0)
            CacheAutoPlay();
    }

    private void OnDisable()
    {
        _followActive = false;
        _followTarget = null;
    }

    private void LateUpdate()
    {
        if (!_followActive || _followTarget == null)
            return;

        Vector3 worldPos = _followTarget.TransformPoint(_followOffset);
        Quaternion worldRot = _followTarget.rotation * _followLocalRotation;
        transform.SetPositionAndRotation(worldPos, worldRot);
    }

    public void Bind(FxPoolManager pool, GameObject prefab)
    {
        _pool = pool;
        _prefab = prefab;
    }

    public void Configure(FxSpawnRequest request, Transform fallbackParent)
    {
        Transform parent = request.Parent != null ? request.Parent : fallbackParent;

        if (parent != null)
            transform.SetParent(parent, false);

        if (request.FollowTarget != null)
        {
            _followActive = true;
            _followTarget = request.FollowTarget;
            _followOffset = request.FollowOffset;
            _followLocalRotation = request.Rotation;
            Vector3 worldPos = _followTarget.TransformPoint(_followOffset);
            Quaternion worldRot = _followTarget.rotation * _followLocalRotation;
            transform.SetPositionAndRotation(worldPos, worldRot);
        }
        else
        {
            _followActive = false;
            _followTarget = null;
            transform.SetPositionAndRotation(request.Position, request.Rotation);
        }

        transform.localScale = request.UseScale ? Vector3.Scale(_defaultScale, request.Scale) : _defaultScale;

        if (_autoPlay == null || _autoPlay.Length == 0)
            CacheAutoPlay();

        for (int i = 0; i < _autoPlay.Length; i++)
        {
            if (_autoPlay[i] == null) continue;
            _autoPlay[i].ApplySpawnRequest(request);
        }
    }

    public void Release()
    {
        if (_released)
            return;
        _released = true;

        if (_pool != null && _prefab != null)
            _pool.Release(this);
        else
            Destroy(gameObject);
    }

    private void CacheAutoPlay()
    {
        _autoPlay = GetComponentsInChildren<FxAutoPlay>(true);
    }
}
