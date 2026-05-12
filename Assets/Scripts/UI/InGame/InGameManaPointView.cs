using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class InGameManaPointView : MonoBehaviour
{
    [Header("Layers")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image fillImage;
    [SerializeField] private Image fullEffectImage;

    private void Awake()
    {
        ResolveReferences();
        ApplyVisuals(0f, filled: false);
    }

    private void OnValidate()
    {
        ResolveReferences();
    }

    public void SetState(float fillNormalized, bool filled)
    {
        ResolveReferences();
        ApplyVisuals(fillNormalized, filled);
    }

    private void ApplyVisuals(float fillNormalized, bool filled)
    {
        if (fillImage != null)
            fillImage.fillAmount = Mathf.Clamp01(fillNormalized);

        if (fullEffectImage != null)
            fullEffectImage.gameObject.SetActive(filled);

        if (backgroundImage != null)
            backgroundImage.enabled = true;
    }

    private void ResolveReferences()
    {
        if (backgroundImage == null)
            backgroundImage = FindImageByName("Background");
        if (fillImage == null)
            fillImage = FindImageByName("Filled");
        if (fullEffectImage == null)
            fullEffectImage = FindImageByName("Effect", "FullEffect", "Fx");

        if (backgroundImage == null || fillImage == null || fullEffectImage == null)
        {
            Image[] images = GetComponentsInChildren<Image>(true);
            if (backgroundImage == null && images.Length > 0)
                backgroundImage = images[0];
            if (fillImage == null && images.Length > 1)
                fillImage = images[1];
            if (fullEffectImage == null && images.Length > 2)
                fullEffectImage = images[2];
        }
    }

    private Image FindImageByName(params string[] names)
    {
        if (names == null || names.Length == 0)
            return null;

        Image[] images = GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            Image image = images[i];
            if (image == null)
                continue;

            for (int j = 0; j < names.Length; j++)
            {
                if (string.Equals(image.gameObject.name, names[j], System.StringComparison.OrdinalIgnoreCase))
                    return image;
            }
        }

        return null;
    }
}
