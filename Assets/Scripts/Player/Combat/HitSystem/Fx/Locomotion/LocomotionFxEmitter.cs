using System.Collections.Generic;
using UnityEngine;

public enum LocomotionFxId
{
    None = 0,
    RunStepLeft = 1,
    RunStepRight = 2,
    DashStart = 3,
    DashEnd = 4,
    RollStart = 5,
    RollEnd = 6,
    BackstepStart = 7,
    BackstepEnd = 8,
    Custom1 = 100,
    Custom2 = 101
}

[System.Serializable]
public struct LocomotionFxEntry
{
    public LocomotionFxId id;
    public GameObject prefab;
    public Transform anchor;
    public Vector3 localOffset;
    public Vector3 localEuler;
    public Vector3 scale;
    public bool followAnchor;
}

public sealed class LocomotionFxEmitter : MonoBehaviour
{
    [SerializeField] private Transform defaultAnchor;
    [SerializeField] private MonoBehaviour facingProvider;
    [SerializeField] private bool autoResolveFacingProvider = true;
    [SerializeField] private LocomotionFxEntry[] fxEntries;

    private readonly Dictionary<LocomotionFxId, List<LocomotionFxEntry>> _map = new();
    private ICombatFacingProvider _cachedFacingProvider;

    private void Awake()
    {
        if (defaultAnchor == null)
            defaultAnchor = transform;

        ResolveFacingProvider();
        RebuildMap();
    }

    private void OnValidate()
    {
        RebuildMap();
    }

    public void Play(LocomotionFxId id)
    {
        if (id == LocomotionFxId.None)
            return;
        if (!_map.TryGetValue(id, out List<LocomotionFxEntry> entries) || entries == null || entries.Count == 0)
            return;

        int facingSign = ResolveFacingSign();
        for (int i = 0; i < entries.Count; i++)
            PlaySingle(entries[i], facingSign);
    }

    public void PlayRunStepLeft() => Play(LocomotionFxId.RunStepLeft);
    public void PlayRunStepRight() => Play(LocomotionFxId.RunStepRight);
    public void PlayDashStart() => Play(LocomotionFxId.DashStart);
    public void PlayDashEnd() => Play(LocomotionFxId.DashEnd);
    public void PlayRollStart() => Play(LocomotionFxId.RollStart);
    public void PlayRollEnd() => Play(LocomotionFxId.RollEnd);
    public void PlayBackstepStart() => Play(LocomotionFxId.BackstepStart);
    public void PlayBackstepEnd() => Play(LocomotionFxId.BackstepEnd);

    private void RebuildMap()
    {
        _map.Clear();
        if (fxEntries == null)
            return;

        for (int i = 0; i < fxEntries.Length; i++)
        {
            LocomotionFxEntry entry = fxEntries[i];
            if (entry.id == LocomotionFxId.None)
                continue;

            if (!_map.TryGetValue(entry.id, out List<LocomotionFxEntry> list))
            {
                list = new List<LocomotionFxEntry>(2);
                _map.Add(entry.id, list);
            }

            list.Add(entry);
        }
    }

    private void PlaySingle(LocomotionFxEntry entry, int facingSign)
    {
        if (entry.prefab == null)
            return;

        Transform anchor = entry.anchor != null ? entry.anchor : defaultAnchor;
        if (anchor == null)
            return;

        Vector3 localEuler = entry.localEuler;
        if (facingSign < 0)
            localEuler.z = -localEuler.z;

        Quaternion rot = anchor.rotation * Quaternion.Euler(localEuler);
        Vector3 scale = entry.scale == Vector3.zero ? Vector3.one : entry.scale;
        if (facingSign != 0)
            scale.x *= facingSign;

        FxSpawnRequest request;
        if (entry.followAnchor)
        {
            request = FxSpawnRequest
                .Follow(entry.prefab, anchor, entry.localOffset, Quaternion.Euler(localEuler))
                .WithScale(scale);
        }
        else
        {
            Vector3 worldPos = anchor.TransformPoint(entry.localOffset);
            request = FxSpawnRequest
                .At(entry.prefab, worldPos, rot, null)
                .WithScale(scale);
        }

        FxPoolManager.PlayGlobal(request);
    }

    private void ResolveFacingProvider()
    {
        _cachedFacingProvider = facingProvider as ICombatFacingProvider;
        if (_cachedFacingProvider != null)
            return;
        if (!autoResolveFacingProvider)
            return;

        MonoBehaviour[] all = GetComponentsInParent<MonoBehaviour>(true);
        for (int i = 0; i < all.Length; i++)
        {
            MonoBehaviour candidate = all[i];
            ICombatFacingProvider provider = candidate as ICombatFacingProvider;
            if (provider == null)
                continue;

            _cachedFacingProvider = provider;
            if (facingProvider == null)
                facingProvider = candidate;
            return;
        }
    }

    private int ResolveFacingSign()
    {
        if (_cachedFacingProvider == null)
            ResolveFacingProvider();
        int sign = _cachedFacingProvider != null ? _cachedFacingProvider.FacingSign : 1;
        return sign == 0 ? 1 : sign;
    }
}
