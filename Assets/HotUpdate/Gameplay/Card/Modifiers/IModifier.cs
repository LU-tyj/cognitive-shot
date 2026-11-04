namespace Gameplay.Card.Modifiers
{
    public interface IModifier { IModifier Clone(); }
    public enum CardStatType { DiscardCount, HpCost }
    public enum ModifierOperation { Add, Mul }
}
