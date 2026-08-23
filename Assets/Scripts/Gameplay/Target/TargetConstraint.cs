using Data.Card;

namespace Gameplay.Target
{
    public sealed class TargetConstraint
    {
        public int AdjacentToEntityId { get; }
        public CardSuit RequiredSuit { get; }
        public int ExcludeEntityId { get; }

        public static TargetConstraint None { get; } = new TargetConstraint();

        public TargetConstraint(int adjacentToEntityId = -1, CardSuit requiredSuit = 0, int excludeEntityId = -1)
        {
            AdjacentToEntityId = adjacentToEntityId;
            RequiredSuit = requiredSuit;
            ExcludeEntityId = excludeEntityId;
        }
    }
}
