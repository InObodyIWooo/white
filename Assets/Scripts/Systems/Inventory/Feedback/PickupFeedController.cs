using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PickupFeedController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject root;
    [SerializeField] private RectTransform entriesRoot;
    [SerializeField] private GameObject entryPrefabObject;

    [Header("Behavior")]
    [SerializeField, Min(1)] private int maxVisibleEntries = 4;
    [SerializeField] private bool hideRootWhenEmpty = true;
    [SerializeField] private bool dismissOldestWhenOverflow = true;

    private readonly List<PickupFeedEntryView> _activeEntries = new();
    private readonly Stack<PickupFeedEntryView> _pooledEntries = new();

    private void Awake()
    {
        if (root == null)
            root = gameObject;

        if (hideRootWhenEmpty && root != null)
            root.SetActive(false);
    }

    public bool Show(PickupFeedEntryRequest request)
    {
        if (request == null || !request.IsValid() || entriesRoot == null)
            return false;

        PickupFeedEntryView entry = GetOrCreateEntry();
        if (entry == null)
            return false;

        if (root != null)
        {
            if (!root.activeSelf)
                root.SetActive(true);
            root.transform.SetAsLastSibling();
        }

        entry.transform.SetParent(entriesRoot, false);
        entry.transform.SetAsFirstSibling();

        _activeEntries.Insert(0, entry);
        entry.BeginDisplay(request, OnEntryDisplayCompleted);
        EnforceVisibleLimit();
        RebuildEntriesLayout();
        return true;
    }

    public void ClearAllImmediate()
    {
        for (int i = _activeEntries.Count - 1; i >= 0; i--)
        {
            PickupFeedEntryView entry = _activeEntries[i];
            if (entry == null)
                continue;

            entry.HideImmediate();
            ReleaseEntry(entry);
        }

        _activeEntries.Clear();

        if (hideRootWhenEmpty && root != null)
            root.SetActive(false);
    }

    private void EnforceVisibleLimit()
    {
        if (!dismissOldestWhenOverflow || _activeEntries.Count <= maxVisibleEntries)
            return;

        for (int i = maxVisibleEntries; i < _activeEntries.Count; i++)
        {
            PickupFeedEntryView entry = _activeEntries[i];
            if (entry != null)
                entry.RequestDismiss();
        }
    }

    private void OnEntryDisplayCompleted(PickupFeedEntryView entry)
    {
        if (entry == null)
            return;

        _activeEntries.Remove(entry);
        ReleaseEntry(entry);
        RebuildEntriesLayout();

        if (hideRootWhenEmpty && root != null && _activeEntries.Count == 0)
            root.SetActive(false);
    }

    private PickupFeedEntryView GetOrCreateEntry()
    {
        while (_pooledEntries.Count > 0)
        {
            PickupFeedEntryView pooled = _pooledEntries.Pop();
            if (pooled != null)
                return pooled;
        }

        if (entryPrefabObject == null)
        {
            Debug.LogWarning("[PickupFeedController] Entry prefab reference is missing.", this);
            return null;
        }

        GameObject entryObject = Instantiate(entryPrefabObject, entriesRoot);
        PickupFeedEntryView entry = entryObject.GetComponent<PickupFeedEntryView>();
        if (entry == null)
            entry = entryObject.GetComponentInChildren<PickupFeedEntryView>(true);

        if (entry != null)
            return entry;

        Debug.LogWarning($"[PickupFeedController] Prefab '{entryPrefabObject.name}' is missing PickupFeedEntryView.", this);
        Destroy(entryObject);
        return null;
    }

    private void ReleaseEntry(PickupFeedEntryView entry)
    {
        if (entry == null)
            return;

        entry.transform.SetParent(entriesRoot, false);
        entry.gameObject.SetActive(false);
        _pooledEntries.Push(entry);
    }

    private void RebuildEntriesLayout()
    {
        if (entriesRoot == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(entriesRoot);
        Canvas.ForceUpdateCanvases();
    }
}
