using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class EnemyHealthBarFallingChunk : MonoBehaviour
{
    [SerializeField] private RectTransform rootRect;
    [SerializeField] private Image image;

    public RectTransform RootRect => rootRect != null ? rootRect : (rootRect = transform as RectTransform);
    public Image Image => image != null ? image : (image = GetComponent<Image>());

    private void Reset()
    {
        rootRect = transform as RectTransform;
        image = GetComponent<Image>();
    }

    private void Awake()
    {
        if (rootRect == null)
            rootRect = transform as RectTransform;
        if (image == null)
            image = GetComponent<Image>();
    }
}
