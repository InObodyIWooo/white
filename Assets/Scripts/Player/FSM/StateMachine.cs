
using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class StateMachine
{
    private readonly Dictionary<Type, IState> _states = new();
    public IState Current { get; private set; }

    public void Register(IState state)
    {
        if (state == null) return;
        _states[state.GetType()] = state;
    }

    public void ChangeState<T>() where T : class, IState
    {
        if (!_states.TryGetValue(typeof(T), out var next))
        {
            //Debug.LogError($"State '{typeof(T).Name}' is not registered.");
            return;
        }

        ChangeState(next);
    }

    public void ChangeState(IState next)
    {
        if (Current == next) return;
        //Debug.Log($"State: {next?.GetType().Name ?? "None"}");

        Current?.Exit();
        Current = next;
        Current?.Enter();
        
    }

    public void Tick() => Current?.Tick();
    public void FixedTick() => Current?.FixedTick();
}
