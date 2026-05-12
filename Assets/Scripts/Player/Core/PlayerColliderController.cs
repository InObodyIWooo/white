using UnityEngine;

public sealed class PlayerColliderController : MonoBehaviour
{
    [Header("Collider Refs")]
    [SerializeField] private Collider2D standCollider;
    [SerializeField] private Collider2D lowCollider;

    public bool IsLowProfile { get; private set; }

    private void Awake()
    {
        AutoBindIfNeeded();
        if (standCollider == null || lowCollider == null)
        {
            Debug.LogWarning("[PlayerColliderController] Missing stand/low collider reference.");
            return;
        }

        // Keep current active profile if already configured in prefab.
        if (lowCollider.enabled && !standCollider.enabled)
            SetLowProfile();
        else
            SetStandProfile();
    }

    public void SetLowProfile()
    {
        if (standCollider == null || lowCollider == null) return;
        standCollider.enabled = false;
        lowCollider.enabled = true;
        IsLowProfile = true;
    }

    public void SetStandProfile()
    {
        if (standCollider == null || lowCollider == null) return;
        standCollider.enabled = true;
        lowCollider.enabled = false;
        IsLowProfile = false;
    }

    private void AutoBindIfNeeded()
    {
        if (standCollider != null && lowCollider != null)
            return;

        Collider2D[] colliders = GetComponentsInChildren<Collider2D>(true);
        if (colliders == null || colliders.Length == 0)
            return;

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D c = colliders[i];
            if (c == null || c.isTrigger) continue;

            if (standCollider == null)
            {
                standCollider = c;
                continue;
            }

            if (lowCollider == null && c != standCollider)
            {
                lowCollider = c;
                break;
            }
        }
    }
}
