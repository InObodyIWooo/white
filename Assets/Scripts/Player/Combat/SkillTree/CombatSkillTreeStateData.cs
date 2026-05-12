using System;
using System.Collections.Generic;

[Serializable]
public sealed class CombatSkillTreeStateData
{
    public List<string> unlockedNodeIds = new();
    public List<string> equippedOptionIds = new();
}
