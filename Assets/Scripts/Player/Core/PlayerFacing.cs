using UnityEngine;
using UnityEngine.Serialization;

public sealed class PlayerFacing : MonoBehaviour
{
    [SerializeField] private Transform facingRoot;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private bool useSpriteFlipX = true;

    private bool _spriteFlipExtra;

    public int Facing { get; private set; } = 1; // -1 left, +1 right
    public bool LockFacing { get; set; } = false;

    public void SetFacing(int facing)
    {
        if (LockFacing) return;
        if (facing == 0) return;

        Facing = facing > 0 ? 1 : -1;
        ApplyFacing();
    }

    public void SetSpriteFlipExtra(bool enable)
    {
        if (_spriteFlipExtra == enable) return;
        _spriteFlipExtra = enable;
        ApplySpriteFlip();
    }

    private void ApplyFacing()
    {
        Transform root = facingRoot != null ? facingRoot : transform;
        Vector3 s = root.localScale;
        s.x = Mathf.Abs(s.x) * Facing;
        root.localScale = s;

        ApplySpriteFlip();
    }

    private void ApplySpriteFlip()
    {
        if (spriteRenderer == null) return;
        if (!useSpriteFlipX)
        {
            spriteRenderer.flipX = false;
            return;
        }
        spriteRenderer.flipX = _spriteFlipExtra;
    }
}
