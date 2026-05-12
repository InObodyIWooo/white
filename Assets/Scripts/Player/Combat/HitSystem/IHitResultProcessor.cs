public interface IHitResultProcessor
{
    int Order { get; }
    void Process(HitResult result, HitContext context);
}
