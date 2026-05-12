using UnityEngine;

[CreateAssetMenu(menuName = "Game/Combat/Action Graph/Transition")]
public sealed class ActionTransitionSO : ScriptableObject
{
    public string transitionId = "Transition";
    public ActionNodeSO targetNode;
    public int priority = 0;
    [Header("Input")]
    public bool consumeInputCommand = true;
    [Header("Conditions")]
    public ActionTransitionConditionMode conditionMode = ActionTransitionConditionMode.All;
    public ActionTransitionCondition[] conditions = { new ActionTransitionCondition { type = ActionTransitionConditionType.Always } };
    [Header("Post-Action")]
    public bool allowAfterSourceActionEnd = false;
    [Min(0f)] public float postActionBufferTime = 0f;
}
