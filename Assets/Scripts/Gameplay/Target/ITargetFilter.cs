namespace Gameplay.Target
{
    public interface ITargetFilter
    {
        bool Allows(ITarget target);
    }
}
