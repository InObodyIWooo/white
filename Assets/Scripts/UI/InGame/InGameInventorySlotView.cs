using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
public sealed class InGameInventorySlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("References")]
    [SerializeField] private Button button;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text quantityText;
    [FormerlySerializedAs("unreadMarker")]
    [SerializeField] private GameObject newItemMarker;

    [Header("New Item Marker")]
    [SerializeField, Range(0f, 1f)] private float newItemMarkerMinAlpha = 0.35f;
    [SerializeField, Range(0f, 1f)] private float newItemMarkerMaxAlpha = 1f;
    [SerializeField, Min(0.01f)] private float newItemMarkerPulseSpeed = 2.5f;

    public event Action PointerEntered;
    public event Action PointerExited;

    private bool _showNewItemMarker;
    private Image _newItemMarkerImage;
    private Color _newItemMarkerBaseColor = Color.white;

    private void Awake()
    {
        EnsureResolvedReferences();
    }

    private void Update()
    {
        UpdateNewItemMarkerAlpha();
    }

    public void SetItem(Sprite icon, int quantity, bool hasItem, bool isNewItem)
    {
        EnsureResolvedReferences();
        _showNewItemMarker = hasItem && isNewItem;

        if (iconImage != null)
        {
            iconImage.sprite = icon;
            iconImage.enabled = hasItem && icon != null;
        }

        if (quantityText != null)
            quantityText.text = hasItem && quantity > 1 ? $"x{quantity}" : string.Empty;

        if (newItemMarker != null)
            newItemMarker.SetActive(_showNewItemMarker);

        ApplyImmediateNewItemMarkerAlpha();
    }

    private void EnsureResolvedReferences()
    {
        if (button == null)
            button = GetComponent<Button>();

        ResolveNewItemMarkerImage();

        if (iconImage == null)
            iconImage = ResolveIconImageFallback();

        if (quantityText == null)
            quantityText = GetComponentInChildren<TMP_Text>(true);

        if (_newItemMarkerImage != null)
            _newItemMarkerBaseColor = _newItemMarkerImage.color;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        PointerEntered?.Invoke();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        PointerExited?.Invoke();
    }

    private void UpdateNewItemMarkerAlpha()
    {
        if (_newItemMarkerImage == null || !_showNewItemMarker)
            return;

        float minAlpha = Mathf.Min(newItemMarkerMinAlpha, newItemMarkerMaxAlpha);
        float maxAlpha = Mathf.Max(newItemMarkerMinAlpha, newItemMarkerMaxAlpha);
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * newItemMarkerPulseSpeed * Mathf.PI * 2f);
        SetNewItemMarkerAlpha(Mathf.Lerp(minAlpha, maxAlpha, pulse));
    }

    private void ApplyImmediateNewItemMarkerAlpha()
    {
        if (_newItemMarkerImage == null)
            return;

        float targetAlpha = _showNewItemMarker ? Mathf.Max(newItemMarkerMinAlpha, newItemMarkerMaxAlpha) : 0f;
        SetNewItemMarkerAlpha(targetAlpha);
    }

    private void SetNewItemMarkerAlpha(float alpha)
    {
        Color color = _newItemMarkerBaseColor;
        color.a = Mathf.Clamp01(alpha);
        _newItemMarkerImage.color = color;
    }

    private void ResolveNewItemMarkerImage()
    {
        if (newItemMarker == null)
            return;

        _newItemMarkerImage = newItemMarker.GetComponent<Image>();
        if (_newItemMarkerImage == null)
            _newItemMarkerImage = newItemMarker.GetComponentInChildren<Image>(true);
    }

    private Image ResolveIconImageFallback()
    {
        Image[] images = GetComponentsInChildren<Image>(true);
        Graphic buttonGraphic = button != null ? button.targetGraphic : null;

        for (int i = 0; i < images.Length; i++)
        {
            Image candidate = images[i];
            if (candidate == null)
                continue;
            if (candidate == _newItemMarkerImage)
                continue;
            if (buttonGraphic != null && ReferenceEquals(candidate, buttonGraphic))
                continue;

            return candidate;
        }

        return null;
    }
}
