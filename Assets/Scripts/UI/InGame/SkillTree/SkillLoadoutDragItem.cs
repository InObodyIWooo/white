using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class SkillLoadoutDragItem : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
{
    public CombatSkillSO Skill { get; private set; }
    public CombatComboSO Combo { get; private set; }
    public SkillLoadoutItemKind ItemKind { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;

    public event Action<SkillLoadoutDragItem> Clicked;

    private Canvas _rootCanvas;
    private CanvasGroup _canvasGroup;
    private RectTransform _dragGhost;
    private TMP_Text _dragGhostText;
    private Image _dragGhostImage;

    public void Initialize(Canvas rootCanvas, CombatSkillSO skill)
    {
        _rootCanvas = rootCanvas;
        Skill = skill;
        Combo = null;
        ItemKind = SkillLoadoutItemKind.Skill;
        DisplayName = skill != null ? skill.GetDisplayName() : "Skill";
    }

    public void Initialize(Canvas rootCanvas, CombatComboSO combo)
    {
        _rootCanvas = rootCanvas;
        Skill = null;
        Combo = combo;
        ItemKind = SkillLoadoutItemKind.Combo;
        DisplayName = combo != null ? combo.GetDisplayName() : "Combo";
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
            return;

        Clicked?.Invoke(this);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData == null || _rootCanvas == null)
            return;

        if (_canvasGroup == null)
            _canvasGroup = gameObject.GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();

        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.alpha = 0.45f;

        CreateGhostVisual();
        UpdateGhostPosition(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_dragGhost == null || eventData == null)
            return;
        UpdateGhostPosition(eventData);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (_canvasGroup != null)
        {
            _canvasGroup.blocksRaycasts = true;
            _canvasGroup.alpha = 1f;
        }

        if (_dragGhost != null)
            Destroy(_dragGhost.gameObject);
        _dragGhost = null;
        _dragGhostText = null;
        _dragGhostImage = null;
    }

    private void CreateGhostVisual()
    {
        if (_dragGhost != null || _rootCanvas == null)
            return;

        GameObject ghost = new GameObject("DragGhost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        ghost.transform.SetParent(_rootCanvas.transform, false);

        _dragGhost = ghost.GetComponent<RectTransform>();
        _dragGhost.anchorMin = new Vector2(0f, 1f);
        _dragGhost.anchorMax = new Vector2(0f, 1f);
        _dragGhost.pivot = new Vector2(0.5f, 0.5f);
        _dragGhost.sizeDelta = new Vector2(220f, 40f);

        _dragGhostImage = ghost.GetComponent<Image>();
        _dragGhostImage.raycastTarget = false;
        _dragGhostImage.color = new Color(0.15f, 0.15f, 0.15f, 0.85f);

        GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelGo.transform.SetParent(ghost.transform, false);
        RectTransform labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(12f, 6f);
        labelRect.offsetMax = new Vector2(-12f, -6f);

        _dragGhostText = labelGo.GetComponent<TextMeshProUGUI>();
        _dragGhostText.font = TMP_Settings.defaultFontAsset;
        _dragGhostText.fontSize = 18f;
        _dragGhostText.color = new Color(0.95f, 0.95f, 0.95f, 1f);
        _dragGhostText.alignment = TextAlignmentOptions.Left;
        _dragGhostText.raycastTarget = false;
        _dragGhostText.text = DisplayName;
    }

    private void UpdateGhostPosition(PointerEventData eventData)
    {
        if (_dragGhost == null || _rootCanvas == null || eventData == null)
            return;

        RectTransform canvasRect = _rootCanvas.transform as RectTransform;
        if (canvasRect == null)
            return;

        Camera camera = _rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _rootCanvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, eventData.position, camera, out Vector2 local))
            return;

        _dragGhost.anchoredPosition = local;
    }
}
