using UnityEngine;

public sealed class CombatCommandBuffer
{
    private struct CommandState
    {
        public float LastPressedTime;
        public float LastConsumedPressTime;
        public bool Held;
        public float HeldSince;
    }

    private CommandState _attack;
    private CommandState _skill1;
    private CommandState _skill2;

    public void Tick(
        float now,
        bool attackPressed,
        bool attackHeld,
        bool skill1Pressed,
        bool skill1Held,
        bool skill2Pressed,
        bool skill2Held)
    {
        UpdateState(ref _attack, now, attackPressed, attackHeld);
        UpdateState(ref _skill1, now, skill1Pressed, skill1Held);
        UpdateState(ref _skill2, now, skill2Pressed, skill2Held);
    }

    public bool HasBufferedPress(ActionCommandType command, float now, float window)
    {
        if (window <= 0f)
            window = 0.001f;

        CommandState state = GetState(command);
        if (state.LastPressedTime < 0f)
            return false;
        if (state.LastPressedTime <= state.LastConsumedPressTime)
            return false;
        return now - state.LastPressedTime <= window;
    }

    public bool TryConsumePress(ActionCommandType command, float now, float window)
    {
        if (!HasBufferedPress(command, now, window))
            return false;

        switch (command)
        {
            case ActionCommandType.Attack:
                _attack.LastConsumedPressTime = _attack.LastPressedTime;
                break;
            case ActionCommandType.Skill1:
                _skill1.LastConsumedPressTime = _skill1.LastPressedTime;
                break;
            case ActionCommandType.Skill2:
                _skill2.LastConsumedPressTime = _skill2.LastPressedTime;
                break;
        }

        return true;
    }

    public float GetHoldDuration(ActionCommandType command, float now)
    {
        CommandState state = GetState(command);
        if (!state.Held || state.HeldSince < 0f)
            return 0f;
        return Mathf.Max(0f, now - state.HeldSince);
    }

    public bool IsHeld(ActionCommandType command)
    {
        return GetState(command).Held;
    }

    public void InjectPress(ActionCommandType command, float now)
    {
        switch (command)
        {
            case ActionCommandType.Attack:
                _attack.LastPressedTime = now;
                break;
            case ActionCommandType.Skill1:
                _skill1.LastPressedTime = now;
                break;
            case ActionCommandType.Skill2:
                _skill2.LastPressedTime = now;
                break;
        }
    }

    public void Clear()
    {
        _attack = CreateDefaultState();
        _skill1 = CreateDefaultState();
        _skill2 = CreateDefaultState();
    }

    public void ClearBufferedPresses()
    {
        _attack.LastConsumedPressTime = Mathf.Max(_attack.LastConsumedPressTime, _attack.LastPressedTime);
        _skill1.LastConsumedPressTime = Mathf.Max(_skill1.LastConsumedPressTime, _skill1.LastPressedTime);
        _skill2.LastConsumedPressTime = Mathf.Max(_skill2.LastConsumedPressTime, _skill2.LastPressedTime);
    }

    private static void UpdateState(ref CommandState state, float now, bool pressed, bool held)
    {
        if (pressed)
            state.LastPressedTime = now;

        if (held)
        {
            if (!state.Held)
                state.HeldSince = now;
            state.Held = true;
            return;
        }

        state.Held = false;
        state.HeldSince = -1f;
    }

    private static CommandState CreateDefaultState()
    {
        return new CommandState
        {
            LastPressedTime = -999f,
            LastConsumedPressTime = -999f,
            Held = false,
            HeldSince = -1f
        };
    }

    private CommandState GetState(ActionCommandType command)
    {
        return command switch
        {
            ActionCommandType.Attack => _attack,
            ActionCommandType.Skill1 => _skill1,
            ActionCommandType.Skill2 => _skill2,
            _ => CreateDefaultState()
        };
    }
}
