public interface ICombatAction
{
    CombatActionSO Data { get; }
    bool CanStart(CombatContext ctx);
    void Start(CombatContext ctx);
    void Tick(CombatContext ctx);
    void Cancel(CombatContext ctx);
    bool IsFinished { get; }
}
