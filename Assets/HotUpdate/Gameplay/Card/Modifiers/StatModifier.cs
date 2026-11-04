using System;
using UnityEngine;

namespace Gameplay.Card.Modifiers
{
    [Serializable, AddTypeMenu("Data/Modifier/Stat")]
    public sealed class StatModifier : IModifier
    {
        public CardStatType StatType;
        public ModifierOperation Operation;
        public float Value;

        public IModifier Clone() => (StatModifier)MemberwiseClone();

        internal void Validate()
        {
            if (!Enum.IsDefined(typeof(CardStatType), StatType) ||
                !Enum.IsDefined(typeof(ModifierOperation), Operation) ||
                float.IsNaN(Value) || float.IsInfinity(Value) ||
                (Operation == ModifierOperation.Mul && Value < 0))
                throw new ArgumentException("Invalid stat modifier");
        }
    }
}
