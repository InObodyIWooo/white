using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class EnemyHealthBarView : MonoBehaviour
{
    private sealed class ChunkRun
    {
        public EnemyHealthBarFallingChunk chunk;
        public float elapsed;
    }

    [Header("References")]
    [SerializeField] private RectTransform rootRect;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private RectTransform contentRect;
    [SerializeField] private Image fillImage;
    [SerializeField] private RectTransform fillRect;
    [SerializeField] private Image activeChunkImage;
    [SerializeField] private RectTransform activeChunkRect;
    [SerializeField] private RectTransform fallingChunksRoot;
    [SerializeField] private GameObject fallingChunkPrefab;

    [Header("Behavior")]
    [SerializeField, Min(0.01f)] private float mergeWindow = 0.3f;
    [SerializeField, Min(0.01f)] private float visibleDuration = 1.8f;
    [SerializeField, Min(0.01f)] private float fadeDuration = 0.18f;
    [SerializeField] private bool hideWhenIdle = true;

    [Header("Chunk Pool")]
    [SerializeField, Min(1f)] private float chunkDropDistance = 16f;
    [SerializeField, Min(0.01f)] private float chunkDropDuration = 0.28f;
    [SerializeField, Min(0)] private int chunkPrewarmCount = 4;
    [SerializeField, Min(0)] private int chunkPoolMaxSize = 12;

    private readonly List<ChunkRun> _activeChunks = new();
    private readonly Queue<EnemyHealthBarFallingChunk> _chunkPool = new();
    private float _w = 1f, _h = 1f, _current = 1f, _visibleTimer, _alpha, _aggTimer, _aggStart = 1f;
    private bool _inited, _tracked = true, _aggActive, _loggedMissingRefs;

    public bool ShouldRender => _alpha > 0.001f;

    private void Awake() => CacheRefs();

    private void OnValidate()
    {
        if (!Application.isPlaying) CacheRefs();
    }

    public void Initialize()
    {
        CacheRefs();
        ValidateReferences();
        RefreshMeasure();
        PrewarmChunks();
        ResetState();
        UpdateFill();
        HideActiveChunk();
        ApplyVisibility();
    }

    public void SetAnchoredPosition(Vector2 pos)
    {
        CacheRefs();
        if (rootRect != null) rootRect.anchoredPosition = pos;
    }

    public void SetTrackedVisible(bool visible)
    {
        _tracked = visible;
        ApplyVisibility();
    }

    public void SetHealth(float current, float max, bool snap)
    {
        CacheRefs();
        RefreshMeasure();
        float n = Mathf.Clamp01(current / Mathf.Max(1f, max));
        if (!_inited || snap)
        {
            _inited = true;
            _current = n;
            _aggActive = false;
            _aggTimer = 0f;
            _aggStart = n;
            _visibleTimer = (!hideWhenIdle || n < 0.999f) ? visibleDuration : 0f;
            _alpha = (!hideWhenIdle || n < 0.999f) ? 1f : 0f;
            ResetChunks();
            UpdateFill();
            HideActiveChunk();
            ApplyVisibility();
            return;
        }

        float prev = _current;
        _current = n;
        UpdateFill();

        if (n < prev - 0.0001f)
        {
            if (!_aggActive)
            {
                _aggActive = true;
                _aggTimer = Mathf.Max(0.01f, mergeWindow);
                _aggStart = prev;
            }

            _visibleTimer = Mathf.Max(_visibleTimer, visibleDuration);
            _alpha = 1f;
            UpdateActiveChunk();
            ApplyVisibility();
            return;
        }

        if (n > prev + 0.0001f)
        {
            _visibleTimer = Mathf.Max(_visibleTimer, visibleDuration * 0.5f);
            if (_aggActive)
            {
                if (n >= _aggStart - 0.0001f)
                {
                    _aggActive = false;
                    _aggTimer = 0f;
                    HideActiveChunk();
                }
                else
                {
                    UpdateActiveChunk();
                }
            }
        }

        ApplyVisibility();
    }

    public void Tick(float dt)
    {
        if (_aggActive)
        {
            _aggTimer = Mathf.Max(0f, _aggTimer - Mathf.Max(0f, dt));
            if (_aggTimer <= 0f) FinalizeAggregateChunk();
        }

        TickChunks(dt);
        TickVisibility(dt);
        ApplyVisibility();
    }

    public void HideImmediate()
    {
        _visibleTimer = 0f;
        _alpha = 0f;
        _aggActive = false;
        _aggTimer = 0f;
        HideActiveChunk();
        ResetChunks();
        ApplyVisibility();
    }

    private void CacheRefs()
    {
        if (rootRect == null)
            rootRect = transform as RectTransform;
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (fillRect == null && fillImage != null)
            fillRect = fillImage.rectTransform;
        if (activeChunkRect == null && activeChunkImage != null)
            activeChunkRect = activeChunkImage.rectTransform;
    }

    private void ValidateReferences()
    {
        if (_loggedMissingRefs)
            return;

        bool missing =
            rootRect == null ||
            contentRect == null ||
            (fillImage == null && fillRect == null) ||
            (activeChunkImage == null && activeChunkRect == null);

        if (!missing)
            return;

        _loggedMissingRefs = true;
        Debug.LogWarning(
            "[EnemyHealthBarView] Missing UI references. Assign the hand-authored health bar hierarchy in the prefab.",
            this);
    }

    private void RefreshMeasure()
    {
        if (contentRect == null) return;
        _w = Mathf.Max(1f, contentRect.rect.width);
        _h = Mathf.Max(1f, contentRect.rect.height);
    }

    private void ResetState()
    {
        _current = 1f;
        _visibleTimer = 0f;
        _alpha = 0f;
        _aggTimer = 0f;
        _aggStart = 1f;
        _aggActive = false;
        _tracked = true;
        _inited = false;
        ResetChunks();
    }

    private void TickVisibility(float dt)
    {
        if (_visibleTimer > 0f) _visibleTimer = Mathf.Max(0f, _visibleTimer - dt);
        bool wants = _aggActive || _activeChunks.Count > 0 || _visibleTimer > 0f || !hideWhenIdle;
        _alpha = Mathf.MoveTowards(_alpha, wants ? 1f : 0f, Mathf.Max(0f, dt) / Mathf.Max(0.01f, fadeDuration));
    }

    private void UpdateFill()
    {
        if (fillImage == null && fillRect == null) return;
        if (fillImage != null && fillImage.type == Image.Type.Filled && fillImage.fillMethod == Image.FillMethod.Horizontal)
        {
            fillImage.fillAmount = _current;
            return;
        }

        SetSeg(fillRect ?? fillImage.rectTransform, 0f, _current);
    }

    private void UpdateActiveChunk()
    {
        RectTransform rect = activeChunkRect != null ? activeChunkRect : (activeChunkImage != null ? activeChunkImage.rectTransform : null);
        if (rect == null) return;
        float min = Mathf.Min(_current, _aggStart);
        float max = Mathf.Max(_current, _aggStart);
        if (max - min <= 0.0001f)
        {
            HideActiveChunk();
            return;
        }

        SetSeg(rect, min, max);
        rect.gameObject.SetActive(true);
    }

    private void HideActiveChunk()
    {
        if (activeChunkRect != null) activeChunkRect.gameObject.SetActive(false);
        else if (activeChunkImage != null) activeChunkImage.gameObject.SetActive(false);
    }

    private void FinalizeAggregateChunk()
    {
        _aggActive = false;
        _aggTimer = 0f;
        float min = Mathf.Min(_current, _aggStart);
        float max = Mathf.Max(_current, _aggStart);
        if (max - min > 0.0001f) SpawnChunk(min, max);
        HideActiveChunk();
    }

    private void SpawnChunk(float min, float max)
    {
        EnemyHealthBarFallingChunk chunk = AcquireChunk();
        if (chunk == null) return;
        RectTransform rect = chunk.RootRect;
        Image image = chunk.Image;
        if (rect == null || image == null)
        {
            ReleaseChunk(chunk);
            return;
        }

        rect.SetParent(fallingChunksRoot != null ? fallingChunksRoot : transform, false);
        SetSeg(rect, min, max);
        if (activeChunkImage != null) image.color = activeChunkImage.color;
        chunk.gameObject.SetActive(true);
        _activeChunks.Add(new ChunkRun { chunk = chunk, elapsed = 0f });
    }

    private void TickChunks(float dt)
    {
        float dur = Mathf.Max(0.01f, chunkDropDuration);
        float dist = Mathf.Max(0f, chunkDropDistance);
        for (int i = _activeChunks.Count - 1; i >= 0; i--)
        {
            ChunkRun run = _activeChunks[i];
            if (run?.chunk == null)
            {
                _activeChunks.RemoveAt(i);
                continue;
            }

            RectTransform rect = run.chunk.RootRect;
            Image image = run.chunk.Image;
            if (rect == null || image == null)
            {
                ReleaseChunk(run.chunk);
                _activeChunks.RemoveAt(i);
                continue;
            }

            run.elapsed += Mathf.Max(0f, dt);
            float t = Mathf.Clamp01(run.elapsed / dur);
            float e = EaseOutCubic(t);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, Mathf.Lerp(0f, -dist, e));
            Color c = image.color;
            c.a = 1f - t;
            image.color = c;
            if (t < 1f) continue;
            ReleaseChunk(run.chunk);
            _activeChunks.RemoveAt(i);
        }
    }

    private void ResetChunks()
    {
        for (int i = _activeChunks.Count - 1; i >= 0; i--)
            if (_activeChunks[i]?.chunk != null) ReleaseChunk(_activeChunks[i].chunk);
        _activeChunks.Clear();
    }

    private void PrewarmChunks()
    {
        if (fallingChunkPrefab == null || chunkPrewarmCount <= 0) return;
        while (_chunkPool.Count < chunkPrewarmCount)
        {
            EnemyHealthBarFallingChunk c = CreateChunk();
            if (c == null) break;
            ReleaseChunk(c);
        }
    }

    private EnemyHealthBarFallingChunk AcquireChunk()
    {
        while (_chunkPool.Count > 0)
        {
            EnemyHealthBarFallingChunk c = _chunkPool.Dequeue();
            if (c != null) return c;
        }

        return CreateChunk();
    }

    private EnemyHealthBarFallingChunk CreateChunk()
    {
        if (fallingChunkPrefab == null)
        {
            Debug.LogWarning("[EnemyHealthBarView] Missing falling chunk prefab.", this);
            return null;
        }

        GameObject go = Instantiate(fallingChunkPrefab, fallingChunksRoot != null ? fallingChunksRoot : transform);
        EnemyHealthBarFallingChunk c = go.GetComponent<EnemyHealthBarFallingChunk>();
        if (c != null) return c;
        Debug.LogError("[EnemyHealthBarView] Falling chunk prefab has no EnemyHealthBarFallingChunk.", fallingChunkPrefab);
        Destroy(go);
        return null;
    }

    private void ReleaseChunk(EnemyHealthBarFallingChunk chunk)
    {
        if (chunk == null) return;
        RectTransform rect = chunk.RootRect;
        Image image = chunk.Image;
        if (rect != null) rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 0f);
        if (image != null && activeChunkImage != null) image.color = activeChunkImage.color;
        chunk.gameObject.SetActive(false);
        if (chunkPoolMaxSize > 0 && _chunkPool.Count >= chunkPoolMaxSize)
        {
            Destroy(chunk.gameObject);
            return;
        }
        _chunkPool.Enqueue(chunk);
    }

    private void SetSeg(RectTransform rect, float min, float max)
    {
        if (rect == null) return;
        float a = Mathf.Clamp01(Mathf.Min(min, max));
        float b = Mathf.Clamp01(Mathf.Max(min, max));
        rect.anchorMin = new Vector2(0f, rect.anchorMin.y);
        rect.anchorMax = new Vector2(0f, rect.anchorMax.y);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2((b - a) * _w, rect.sizeDelta.y > 0f ? rect.sizeDelta.y : _h);
        rect.anchoredPosition = new Vector2(a * _w, 0f);
    }

    private void ApplyVisibility()
    {
        if (canvasGroup != null) canvasGroup.alpha = _tracked ? _alpha : 0f;
        bool active = _tracked && (_alpha > 0.001f || _aggActive || _activeChunks.Count > 0);
        if (gameObject.activeSelf != active) gameObject.SetActive(active);
    }

    private static float EaseOutCubic(float v)
    {
        float t = 1f - Mathf.Clamp01(v);
        return 1f - (t * t * t);
    }
}
