
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class PlayerMotor : MonoBehaviour
{
    [SerializeField] private Rigidbody2D rb;
    public Rigidbody2D Rigidbody => rb;

    public Vector2 Velocity
    {
        get => rb.velocity;
        set => rb.velocity = value;
    }

    public void SetGravityScale(float g) => rb.gravityScale = g;

    public void MoveTowardsX(float targetX, float accel, float decel)
    {
        float currentX = rb.velocity.x;
        float rate = Mathf.Abs(targetX) > 0.01f ? accel : decel;
        float newX = Mathf.MoveTowards(currentX, targetX, rate * Time.fixedDeltaTime);
        rb.velocity = new Vector2(newX, rb.velocity.y);
    }

    public void SetX(float x) => rb.velocity = new Vector2(x, rb.velocity.y);
    public void SetY(float y) => rb.velocity = new Vector2(rb.velocity.x, y);
}
