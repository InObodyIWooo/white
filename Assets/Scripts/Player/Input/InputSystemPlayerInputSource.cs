using UnityEngine;
using UnityEngine.InputSystem;

public sealed class InputSystemPlayerInputSource : MonoBehaviour, IPlayerInputSource
{
    [Header("References")]
    [SerializeField] private PlayerInput playerInput;          // 只拖这个
    [SerializeField] private PlayerInputBuffer buffer;         // 你的双击检测SO

    [Header("Action Names")]
    [SerializeField] private string actionMapName = "Player";
    [SerializeField] private string moveActionName = "Move";
    [SerializeField] private string jumpActionName = "Jump";
    [SerializeField] private string dashOrRollActionName = "DashRoll";
    [SerializeField] private string downActionName = "Down";
    [SerializeField] private string upActionName = "Up";
    [SerializeField] private string interactActionName = "Interact";
    [SerializeField] private string walkToggleActionName = "WalkToggle";
    [SerializeField] private string attackActionName = "Attack";
    [SerializeField] private string skill1ActionName = "Skill1";
    [SerializeField] private string skill2ActionName = "Skill2";

    private InputAction _move;
    private InputAction _jump;
    private InputAction _dashOrRoll;
    private InputAction _down;
    private InputAction _up;
    private InputAction _interact;
    private InputAction _walkToggle;
    private InputAction _attack;
    private InputAction _skill1;
    private InputAction _skill2;

    public Vector2 Move => _move.ReadValue<Vector2>();

    public bool JumpPressed => _jump.WasPressedThisFrame();
    public bool JumpHeld => _jump.IsPressed();
    public bool JumpReleased => _jump.WasReleasedThisFrame();

    public bool DashOrRollPressed => _dashOrRoll.WasPressedThisFrame();
    public bool DownHeld => _down.IsPressed();
    public bool UpHeld => _up.IsPressed();
    public bool InteractPressed => _interact.WasPressedThisFrame();
    public bool WalkTogglePressed => _walkToggle != null && _walkToggle.WasPressedThisFrame();

    public bool AttackPressed => _attack != null && _attack.WasPressedThisFrame();
    public bool AttackHeld => _attack != null && _attack.IsPressed();
    public bool Skill1Pressed => _skill1 != null && _skill1.WasPressedThisFrame();
    public bool Skill2Pressed => _skill2 != null && _skill2.WasPressedThisFrame();
    public bool Skill1Held => _skill1 != null && _skill1.IsPressed();
    public bool Skill2Held => _skill2 != null && _skill2.IsPressed();

    public bool RunIntent => buffer.RunIntent;
    public int DesiredFacing => buffer.DesiredFacing;

    private void Awake()
    {
        if (playerInput == null)
        {
            Debug.LogError($"{nameof(InputSystemPlayerInputSource)}: PlayerInput is not assigned.");
            enabled = false;
            return;
        }

        var map = playerInput.actions.FindActionMap(actionMapName, throwIfNotFound: false);
        if (map == null)
        {
            Debug.LogError($"ActionMap '{actionMapName}' not found in PlayerInput actions.");
            enabled = false;
            return;
        }

        _move = Find(map, moveActionName);
        _jump = Find(map, jumpActionName);
        _dashOrRoll = Find(map, dashOrRollActionName);
        _down = Find(map, downActionName);
        _up = Find(map, upActionName);
        _interact = Find(map, interactActionName);
        _walkToggle = Find(map, walkToggleActionName);
        _attack = Find(map, attackActionName);
        _skill1 = Find(map, skill1ActionName);
        _skill2 = Find(map, skill2ActionName);
    }

    private static InputAction Find(InputActionMap map, string name)
    {
        var act = map.FindAction(name, throwIfNotFound: false);
        if (act == null) Debug.LogError($"InputAction '{name}' not found in map '{map.name}'.");
        return act;
    }

    private void OnEnable()
    {
        buffer.Bind(this);
    }

    private void OnDisable()
    {
        buffer.Unbind();
    }

    private void Update()
    {
        buffer.Tick(Time.unscaledDeltaTime, Move);
    }
}
