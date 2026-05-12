using UnityEngine;

public abstract class SkillFeatureSO : ScriptableObject
{
    [SerializeField] private int priority = 0;
    public int Priority => priority;

    public abstract ISkillFeatureRuntime CreateRuntime();
}
