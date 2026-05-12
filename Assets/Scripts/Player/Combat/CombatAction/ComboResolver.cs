using UnityEngine;

public sealed class ComboResolver
{
    private readonly CombatComboSO _rootCombo;
    private CombatComboSO _currentCombo;
    private int _index;

    public ComboResolver(CombatComboSO combo)
    {
        _rootCombo = combo;
        _currentCombo = combo;
        _index = 0;
    }

    public bool HasCombo => IsValidCombo(_currentCombo);
    public CombatComboSO CurrentCombo => _currentCombo;
    public int CurrentIndex => _index;
    public CombatActionSO CurrentAction
    {
        get
        {
            if (!HasCombo)
                return null;
            if (_index < 0 || _index >= _currentCombo.actions.Length)
                return null;
            return _currentCombo.actions[_index];
        }
    }

    public CombatActionSO PeekFirst()
    {
        return PeekFirst(CombatInputDirection.Any);
    }

    public CombatActionSO PeekFirst(CombatInputDirection inputDirection)
    {
        if (!IsValidCombo(_rootCombo))
            return null;

        return _rootCombo.actions[0];
    }

    public CombatActionSO PeekNext()
    {
        return PeekNext(CombatInputDirection.Any);
    }

    public CombatActionSO PeekNext(CombatInputDirection inputDirection)
    {
        if (!HasCombo)
            return null;

        int next = _index + 1;
        if (next >= _currentCombo.actions.Length)
            return null;

        return _currentCombo.actions[next];
    }

    public CombatActionSO GetFirst()
    {
        return GetFirst(CombatInputDirection.Any);
    }

    public CombatActionSO GetFirst(CombatInputDirection inputDirection)
    {
        if (!IsValidCombo(_rootCombo))
            return null;

        _currentCombo = _rootCombo;
        _index = 0;
        return _rootCombo.actions[0];
    }

    public CombatActionSO AdvanceNext()
    {
        return AdvanceNext(CombatInputDirection.Any);
    }

    public CombatActionSO AdvanceNext(CombatInputDirection inputDirection)
    {
        if (!HasCombo)
            return null;

        CombatComboSO comboAtStart = _currentCombo;
        int indexAtStart = _index;

        int next = indexAtStart + 1;
        if (next >= comboAtStart.actions.Length)
        {
            _index = 0;
            return null;
        }

        _currentCombo = comboAtStart;
        _index = next;
        return comboAtStart.actions[_index];
    }

    public bool SetState(CombatComboSO combo, int index)
    {
        if (!IsValidCombo(combo))
            return false;

        _currentCombo = combo;
        _index = Mathf.Clamp(index, 0, combo.actions.Length - 1);
        return true;
    }

    public void Reset()
    {
        _currentCombo = _rootCombo;
        _index = 0;
    }

    private static bool IsValidCombo(CombatComboSO combo)
    {
        return combo != null && combo.actions != null && combo.actions.Length > 0;
    }
}
