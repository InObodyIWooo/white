using System;
using UnityEngine;

[Serializable]
public sealed class ParallaxLayer
{
    public Transform layer;
    public Vector2 factor = new Vector2(0.5f, 0.5f);
    public Vector2 axisMask = Vector2.one;
    public bool loopX = true;
    public bool loopY = false;
    public bool autoSizeFromSprite = true;
    public float tileWidth = 1f;
    public float tileHeight = 1f;

    private float _width;
    private float _height;

    public void Initialize()
    {
        _width = tileWidth;
        _height = tileHeight;

        if (!autoSizeFromSprite || layer == null) return;

        SpriteRenderer sr = layer.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;

        _width = sr.bounds.size.x;
        _height = sr.bounds.size.y;
    }

    public void ApplyDelta(Vector3 delta)
    {
        if (layer == null) return;

        layer.position += GetScaledMovement(delta);
    }

    public void HandleLoop(Vector3 targetPos)
    {
        if (layer == null) return;

        Vector3 pos = layer.position;

        if (loopX && _width > 0f)
        {
            float diff = targetPos.x - pos.x;
            while (Mathf.Abs(diff) >= _width)
            {
                pos.x += Mathf.Sign(diff) * _width;
                diff = targetPos.x - pos.x;
            }
        }

        if (loopY && _height > 0f)
        {
            float diff = targetPos.y - pos.y;
            while (Mathf.Abs(diff) >= _height)
            {
                pos.y += Mathf.Sign(diff) * _height;
                diff = targetPos.y - pos.y;
            }
        }

        layer.position = pos;
    }

    private Vector3 GetScaledMovement(Vector3 delta)
    {
        return new Vector3(
            delta.x * factor.x * axisMask.x,
            delta.y * factor.y * axisMask.y,
            0f);
    }
}
