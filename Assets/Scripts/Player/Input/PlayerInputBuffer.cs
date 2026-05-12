using UnityEngine;

[CreateAssetMenu(menuName = "Game/Input/PlayerInputBuffer")]
public sealed class PlayerInputBuffer : ScriptableObject
{
    [SerializeField] private float moveDeadZone = 0.2f;
    [SerializeField] private bool defaultRun = true;

    public bool RunIntent { get; private set; }
    public int DesiredFacing { get; private set; } = 1;

    private IPlayerInputSource _source;

    public void Bind(IPlayerInputSource source)
    {
        _source = source;
        RunIntent = defaultRun;
    }

    public void Unbind() => _source = null;

    public void Tick(float dt, Vector2 move)
    {
        float x = move.x;

        bool leftHeld = x < -moveDeadZone;
        bool rightHeld = x > moveDeadZone;

        if (leftHeld) DesiredFacing = -1;
        else if (rightHeld) DesiredFacing = 1;

        if (_source != null && _source.WalkTogglePressed)
            RunIntent = !RunIntent;
    }
}
