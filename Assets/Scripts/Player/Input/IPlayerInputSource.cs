using UnityEngine;

public interface IPlayerInputSource
{
    Vector2 Move { get; }          // x: -1..1, y: -1..1
    bool JumpPressed { get; }
    bool JumpHeld { get; }
    bool JumpReleased { get; }

    bool DashOrRollPressed { get; }  // Shift
    bool DownHeld { get; }           // S
    bool UpHeld { get; }             // W
    bool InteractPressed { get; }    // F

    bool AttackPressed { get; }
    bool AttackHeld { get; }
    bool Skill1Pressed { get; }
    bool Skill2Pressed { get; }
    bool Skill1Held { get; }
    bool Skill2Held { get; }

    bool WalkTogglePressed { get; }

    /// <summary>Run intent (toggle).</summary>
    bool RunIntent { get; }

    /// <summary>Desired facing: -1 left, +1 right.</summary>
    int DesiredFacing { get; }
}
