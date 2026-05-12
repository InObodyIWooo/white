public interface IHitProcessor
{
    int Order { get; }
    bool Process(HitContext ctx);
}
