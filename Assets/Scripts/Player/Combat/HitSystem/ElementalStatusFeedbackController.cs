using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ElementalStatusFeedbackController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private ElementalStatusController statusSource;
    [SerializeField] private EnemyHealthUiBinder healthUiBinder;
    [SerializeField] private Transform iconAnchor;
    [SerializeField] private Transform iconParent;
    [SerializeField] private Transform fxAnchor;

    [Header("Icons")]
    [SerializeField] private GameObject fireIconPrefab;
    [SerializeField] private GameObject thunderIconPrefab;
    [SerializeField] private GameObject iceIconPrefab;
    [SerializeField] private bool createIconParentWhenMissing = true;
    [SerializeField] private string iconParentName = "ElementalStatusIcons";
    [SerializeField] private Vector3 iconParentLocalOffset = new(0f, 0.45f, 0f);
    [SerializeField, Min(0f)] private float iconSpacing = 0.25f;
    [SerializeField] private bool counterParentFlipX = true;

    [Header("FX")]
    [SerializeField] private GameObject burnFxPrefab;
    [SerializeField] private GameObject thunderFxPrefab;
    [SerializeField] private Vector3 burnFxLocalOffset;
    [SerializeField] private Vector3 thunderFxLocalOffset;
    [SerializeField] private bool attachThunderFxToAnchor;
    [SerializeField] private bool useFxPoolForThunder = true;
    [SerializeField, Min(-1f)] private float thunderFxFallbackLifetime = 1f;

    [Header("Frost Tint")]
    [SerializeField] private bool tintWhileFrostActive = true;
    [SerializeField] private bool autoCollectTintRenderers = true;
    [SerializeField] private Transform frostTintRoot;
    [SerializeField] private SpriteRenderer[] frostTintRenderers;
    [SerializeField] private Color frostTintColor = new(0.45f, 0.85f, 1f, 1f);
    [SerializeField, Range(0f, 1f)] private float frostTintStrength = 0.65f;

    private readonly List<ElementType> _activeIconOrder = new(3);
    private readonly List<GameObject> _fireIconInstances = new(4);
    private readonly Dictionary<SpriteRenderer, Color> _originalTintColors = new();
    private GameObject _thunderIconInstance;
    private GameObject _iceIconInstance;
    private GameObject _burnFxInstance;
    private bool _frostTintActive;
    private Vector3 _iconParentBaseLocalPosition;
    private Vector3 _iconParentBaseLocalScale = Vector3.one;
    private bool _hasIconParentBaseTransform;

    private void Reset()
    {
        ResolveReferences();
    }

    private void Awake()
    {
        ResolveReferences();
        CacheTintRenderersIfNeeded();
        EnsureIconParent();
        CacheIconParentBaseTransform();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
            ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        CacheTintRenderersIfNeeded();
        EnsureIconParent();
        CacheIconParentBaseTransform();
        Subscribe();
        RefreshFromSource();
    }

    private void LateUpdate()
    {
        ApplyIconParentFlipCompensation();
        if (_frostTintActive)
            ApplyFrostTint();
    }

    private void OnDisable()
    {
        Unsubscribe();
        ClearIcons();
        SetBurnFxActive(false);
        SetFrostTintActive(false);
        RestoreIconParentBaseTransform();
    }

    private void Subscribe()
    {
        if (statusSource == null)
            return;

        statusSource.StatusActiveChanged -= OnStatusActiveChanged;
        statusSource.StatusCountChanged -= OnStatusCountChanged;
        statusSource.ElementalEffectTriggered -= OnElementalEffectTriggered;
        statusSource.StatusActiveChanged += OnStatusActiveChanged;
        statusSource.StatusCountChanged += OnStatusCountChanged;
        statusSource.ElementalEffectTriggered += OnElementalEffectTriggered;
    }

    private void Unsubscribe()
    {
        if (statusSource == null)
            return;

        statusSource.StatusActiveChanged -= OnStatusActiveChanged;
        statusSource.StatusCountChanged -= OnStatusCountChanged;
        statusSource.ElementalEffectTriggered -= OnElementalEffectTriggered;
    }

    private void OnStatusActiveChanged(ElementType elementType, bool active)
    {
        RefreshElementDisplay(elementType);

        if (elementType == ElementType.Fire)
            SetBurnFxActive(active);
        else if (elementType == ElementType.Ice)
            SetFrostTintActive(active);
    }

    private void OnStatusCountChanged(ElementType elementType, int _)
    {
        RefreshElementDisplay(elementType);
    }

    private void OnElementalEffectTriggered(ElementType elementType)
    {
        if (elementType == ElementType.Thunder)
            PlayThunderFx();
    }

    private void RefreshFromSource()
    {
        if (statusSource == null)
            return;

        RefreshElementDisplay(ElementType.Fire);
        RefreshElementDisplay(ElementType.Thunder);
        RefreshElementDisplay(ElementType.Ice);
        SetBurnFxActive(statusSource.IsElementStatusActive(ElementType.Fire));
        SetFrostTintActive(statusSource.IsElementStatusActive(ElementType.Ice));
    }

    private void RefreshElementDisplay(ElementType elementType)
    {
        SetIconCount(elementType, ResolveIconCount(elementType));
    }

    private int ResolveIconCount(ElementType elementType)
    {
        if (statusSource == null)
            return 0;

        return elementType switch
        {
            ElementType.Fire => Mathf.Max(0, statusSource.BurnStackCount),
            ElementType.Thunder => statusSource.IsElementStatusActive(ElementType.Thunder) ? 1 : 0,
            ElementType.Ice => statusSource.IsElementStatusActive(ElementType.Ice) ? 1 : 0,
            _ => 0
        };
    }

    private void SetIconCount(ElementType elementType, int count)
    {
        count = Mathf.Max(0, count);
        bool inOrder = _activeIconOrder.Contains(elementType);
        if (count > 0)
        {
            if (!inOrder)
                _activeIconOrder.Add(elementType);
        }
        else if (inOrder)
        {
            _activeIconOrder.Remove(elementType);
        }

        switch (elementType)
        {
            case ElementType.Fire:
                SetFireIconCount(count);
                break;

            case ElementType.Thunder:
                SetSingleIconActive(ElementType.Thunder, count > 0);
                break;

            case ElementType.Ice:
                SetSingleIconActive(ElementType.Ice, count > 0);
                break;
        }

        LayoutIcons();
    }

    private void SetFireIconCount(int count)
    {
        for (int i = 0; i < count; i++)
        {
            GameObject icon = GetOrCreateFireIcon(i);
            if (icon != null)
                icon.SetActive(true);
        }

        for (int i = count; i < _fireIconInstances.Count; i++)
            SetIconInstanceActive(_fireIconInstances[i], false);
    }

    private void SetSingleIconActive(ElementType elementType, bool active)
    {
        GameObject icon = GetOrCreateSingleIcon(elementType);
        if (icon != null)
            icon.SetActive(active);
    }

    private GameObject GetOrCreateSingleIcon(ElementType elementType)
    {
        GameObject existing = GetIconInstance(elementType, 0);
        if (existing != null)
            return existing;

        return CreateIconInstance(elementType, 0);
    }

    private GameObject GetOrCreateFireIcon(int index)
    {
        while (_fireIconInstances.Count <= index)
            _fireIconInstances.Add(null);

        GameObject existing = _fireIconInstances[index];
        if (existing != null)
            return existing;

        GameObject created = CreateIconInstance(ElementType.Fire, index);
        _fireIconInstances[index] = created;
        return created;
    }

    private GameObject CreateIconInstance(ElementType elementType, int index)
    {
        GameObject existing = GetIconInstance(elementType, index);
        if (existing != null)
            return existing;

        GameObject prefab = GetIconPrefab(elementType);
        if (prefab == null)
            return null;

        EnsureIconParent();
        Transform parent = iconParent != null ? iconParent : ResolveIconAnchor();
        if (parent == null)
            return null;

        GameObject instance = Instantiate(prefab, parent);
        instance.name = prefab.name + "_" + elementType + "_" + index;
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        instance.SetActive(false);
        if (elementType != ElementType.Fire)
            SetSingleIconInstance(elementType, instance);
        return instance;
    }

    private GameObject GetIconPrefab(ElementType elementType)
    {
        return elementType switch
        {
            ElementType.Fire => fireIconPrefab,
            ElementType.Thunder => thunderIconPrefab,
            ElementType.Ice => iceIconPrefab,
            _ => null
        };
    }

    private GameObject GetIconInstance(ElementType elementType, int index)
    {
        return elementType switch
        {
            ElementType.Fire => index >= 0 && index < _fireIconInstances.Count ? _fireIconInstances[index] : null,
            ElementType.Thunder => _thunderIconInstance,
            ElementType.Ice => _iceIconInstance,
            _ => null
        };
    }

    private void SetSingleIconInstance(ElementType elementType, GameObject instance)
    {
        switch (elementType)
        {
            case ElementType.Thunder:
                _thunderIconInstance = instance;
                break;
            case ElementType.Ice:
                _iceIconInstance = instance;
                break;
        }
    }

    private void LayoutIcons()
    {
        int totalCount = GetTotalDisplayedIconCount();
        if (totalCount <= 0)
            return;

        float startX = -Mathf.Max(0f, iconSpacing) * (totalCount - 1) * 0.5f;
        int iconIndex = 0;
        for (int orderIndex = 0; orderIndex < _activeIconOrder.Count; orderIndex++)
        {
            ElementType elementType = _activeIconOrder[orderIndex];
            int count = GetDisplayedIconCount(elementType);
            for (int i = 0; i < count; i++)
            {
                GameObject icon = GetIconInstance(elementType, i);
                if (icon == null)
                    continue;

                icon.transform.localPosition = new Vector3(startX + iconSpacing * iconIndex, 0f, 0f);
                icon.transform.localRotation = Quaternion.identity;
                iconIndex++;
            }
        }
    }

    private void ClearIcons()
    {
        _activeIconOrder.Clear();
        for (int i = 0; i < _fireIconInstances.Count; i++)
            SetIconInstanceActive(_fireIconInstances[i], false);
        SetIconInstanceActive(_thunderIconInstance, false);
        SetIconInstanceActive(_iceIconInstance, false);
    }

    private int GetDisplayedIconCount(ElementType elementType)
    {
        return elementType switch
        {
            ElementType.Fire => CountActiveIcons(_fireIconInstances),
            ElementType.Thunder => _thunderIconInstance != null && _thunderIconInstance.activeSelf ? 1 : 0,
            ElementType.Ice => _iceIconInstance != null && _iceIconInstance.activeSelf ? 1 : 0,
            _ => 0
        };
    }

    private int GetTotalDisplayedIconCount()
    {
        int total = 0;
        for (int i = 0; i < _activeIconOrder.Count; i++)
            total += GetDisplayedIconCount(_activeIconOrder[i]);
        return total;
    }

    private void SetBurnFxActive(bool active)
    {
        if (burnFxPrefab == null)
            return;

        if (_burnFxInstance == null)
        {
            Transform anchor = ResolveFxAnchor();
            if (anchor == null)
                return;

            _burnFxInstance = Instantiate(burnFxPrefab, anchor);
            _burnFxInstance.name = burnFxPrefab.name + "_BurnStatus";
            _burnFxInstance.transform.localPosition = burnFxLocalOffset;
            _burnFxInstance.transform.localRotation = Quaternion.identity;
            _burnFxInstance.SetActive(false);
        }

        _burnFxInstance.SetActive(active);
    }

    private void PlayThunderFx()
    {
        if (thunderFxPrefab == null)
            return;

        Transform anchor = ResolveFxAnchor();
        if (anchor == null)
            return;

        if (useFxPoolForThunder && FxPoolManager.Instance != null)
        {
            FxSpawnRequest request = attachThunderFxToAnchor
                ? FxSpawnRequest.Follow(thunderFxPrefab, anchor, thunderFxLocalOffset, Quaternion.identity)
                : FxSpawnRequest.At(thunderFxPrefab, anchor.TransformPoint(thunderFxLocalOffset), Quaternion.identity);

            if (thunderFxFallbackLifetime >= 0f)
                request = request.WithLifetime(thunderFxFallbackLifetime);

            FxHandle handle = FxPoolManager.PlayGlobal(request);
            if (handle.IsValid)
                return;
        }

        GameObject instance;
        if (attachThunderFxToAnchor)
        {
            instance = Instantiate(thunderFxPrefab, anchor);
            instance.transform.localPosition = thunderFxLocalOffset;
            instance.transform.localRotation = Quaternion.identity;
        }
        else
        {
            instance = Instantiate(thunderFxPrefab, anchor.TransformPoint(thunderFxLocalOffset), Quaternion.identity);
        }

        if (thunderFxFallbackLifetime > 0f)
            Destroy(instance, thunderFxFallbackLifetime);
    }

    private void SetFrostTintActive(bool active)
    {
        if (!tintWhileFrostActive || _frostTintActive == active)
            return;

        _frostTintActive = active;
        CacheTintRenderersIfNeeded();

        if (frostTintRenderers == null)
            return;

        if (active)
        {
            ApplyFrostTint();
            return;
        }

        for (int i = 0; i < frostTintRenderers.Length; i++)
        {
            SpriteRenderer renderer = frostTintRenderers[i];
            if (renderer == null)
                continue;

            if (_originalTintColors.TryGetValue(renderer, out Color original))
            {
                renderer.color = original;
            }
        }

        _originalTintColors.Clear();
    }

    private void ApplyFrostTint()
    {
        if (frostTintRenderers == null)
            return;

        for (int i = 0; i < frostTintRenderers.Length; i++)
        {
            SpriteRenderer renderer = frostTintRenderers[i];
            if (renderer == null)
                continue;

            if (!_originalTintColors.ContainsKey(renderer))
                _originalTintColors.Add(renderer, renderer.color);

            Color original = _originalTintColors[renderer];
            renderer.color = Color.Lerp(original, frostTintColor, frostTintStrength);
        }
    }

    private void ResolveReferences()
    {
        if (statusSource == null)
            statusSource = GetComponentInParent<ElementalStatusController>();
        if (statusSource == null)
            statusSource = GetComponentInChildren<ElementalStatusController>(true);
        if (statusSource == null)
            statusSource = ResolveStatusSourceFromActorRoot();

        if (healthUiBinder == null)
            healthUiBinder = GetComponentInParent<EnemyHealthUiBinder>();
        if (healthUiBinder == null)
            healthUiBinder = GetComponentInChildren<EnemyHealthUiBinder>(true);

        if (iconAnchor == null && healthUiBinder != null)
            iconAnchor = healthUiBinder.UiAnchor;
        if (iconAnchor == null)
            iconAnchor = transform;

        if (fxAnchor == null)
            fxAnchor = iconAnchor != null ? iconAnchor : transform;
    }

    private ElementalStatusController ResolveStatusSourceFromActorRoot()
    {
        PlayerController player = GetComponentInParent<PlayerController>();
        if (player != null)
        {
            ElementalStatusController playerStatus = player.GetComponentInChildren<ElementalStatusController>(true);
            if (playerStatus != null)
                return playerStatus;
        }

        EnemyController enemy = GetComponentInParent<EnemyController>();
        if (enemy != null)
        {
            ElementalStatusController enemyStatus = enemy.GetComponentInChildren<ElementalStatusController>(true);
            if (enemyStatus != null)
                return enemyStatus;
        }

        return null;
    }

    private void EnsureIconParent()
    {
        if (iconParent != null || !createIconParentWhenMissing)
            return;

        Transform anchor = ResolveIconAnchor();
        if (anchor == null)
            return;

        string resolvedName = string.IsNullOrWhiteSpace(iconParentName) ? "ElementalStatusIcons" : iconParentName.Trim();
        Transform existing = anchor.Find(resolvedName);
        if (existing != null)
        {
            iconParent = existing;
            return;
        }

        GameObject root = new(resolvedName);
        iconParent = root.transform;
        iconParent.SetParent(anchor, false);
        iconParent.localPosition = iconParentLocalOffset;
        iconParent.localRotation = Quaternion.identity;
        iconParent.localScale = Vector3.one;
        _hasIconParentBaseTransform = false;
        CacheIconParentBaseTransform();
    }

    private void CacheTintRenderersIfNeeded()
    {
        if (!autoCollectTintRenderers || frostTintRenderers != null && frostTintRenderers.Length > 0)
            return;

        Transform root = ResolveFrostTintRoot();
        frostTintRenderers = root != null
            ? root.GetComponentsInChildren<SpriteRenderer>(true)
            : GetComponentsInChildren<SpriteRenderer>(true);
    }

    private Transform ResolveFrostTintRoot()
    {
        if (frostTintRoot != null)
            return frostTintRoot;

        PlayerController player = GetComponentInParent<PlayerController>();
        if (player == null && statusSource != null)
            player = statusSource.GetComponentInParent<PlayerController>();
        if (player != null)
            return player.transform;

        EnemyController enemy = GetComponentInParent<EnemyController>();
        if (enemy == null && statusSource != null)
            enemy = statusSource.GetComponentInParent<EnemyController>();
        if (enemy != null)
            return enemy.transform;

        return statusSource != null ? statusSource.transform : transform;
    }

    private Transform ResolveIconAnchor()
    {
        if (iconAnchor == null)
            ResolveReferences();

        return iconAnchor != null ? iconAnchor : transform;
    }

    private Transform ResolveFxAnchor()
    {
        if (fxAnchor == null)
            ResolveReferences();

        return fxAnchor != null ? fxAnchor : transform;
    }

    private static void SetIconInstanceActive(GameObject instance, bool active)
    {
        if (instance != null)
            instance.SetActive(active);
    }

    private static int CountActiveIcons(List<GameObject> instances)
    {
        if (instances == null)
            return 0;

        int count = 0;
        for (int i = 0; i < instances.Count; i++)
        {
            if (instances[i] != null && instances[i].activeSelf)
                count++;
        }

        return count;
    }

    private void CacheIconParentBaseTransform()
    {
        if (iconParent == null || _hasIconParentBaseTransform)
            return;

        _iconParentBaseLocalPosition = iconParent.localPosition;
        _iconParentBaseLocalScale = iconParent.localScale;
        _hasIconParentBaseTransform = true;
    }

    private void ApplyIconParentFlipCompensation()
    {
        if (!counterParentFlipX || iconParent == null)
            return;

        CacheIconParentBaseTransform();

        Transform parent = iconParent.parent;
        if (parent == null)
            return;

        float parentSignX = parent.lossyScale.x < 0f ? -1f : 1f;

        Vector3 localPosition = _iconParentBaseLocalPosition;
        localPosition.x *= parentSignX;
        iconParent.localPosition = localPosition;

        Vector3 localScale = _iconParentBaseLocalScale;
        localScale.x *= parentSignX;
        iconParent.localScale = localScale;
    }

    private void RestoreIconParentBaseTransform()
    {
        if (!_hasIconParentBaseTransform || iconParent == null)
            return;

        iconParent.localPosition = _iconParentBaseLocalPosition;
        iconParent.localScale = _iconParentBaseLocalScale;
    }
}
