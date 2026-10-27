using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Data.Effect;
using Gameplay.Battle.Buff;
using Gameplay.Card.Modifiers;

namespace Gameplay.Battle.ActionQueue.Actions
{
    public sealed class AddModifierAction : GameAction
    {
        private readonly BuffManager _manager;
        private readonly EffectSourceContext _source;
        private readonly CardModifierScope _scope;
        private readonly List<IModifier> _modifiers = new();
        public AddModifierAction(BuffManager manager, EffectSourceContext source, CardModifierScope scope, IReadOnlyList<IModifier> modifiers)
        {
            _manager = manager; _source = source; _scope = scope;
            if (modifiers != null) foreach (var modifier in modifiers) _modifiers.Add(modifier?.Clone());
        }
        public override bool Validate(GameContext ctx) => _manager != null && _manager.IsSourceActive(_source.SourceId);
        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            bool registered = Validate(ctx) && _manager.Modifiers.RegisterBatch(
                _source.SourceId, _source.EffectIndex, _scope, _modifiers);
            return UniTask.FromResult(new GameActionResult(registered ? GameActionResult.Kind.Success : GameActionResult.Kind.Failed,
                registered ? "Modifiers registered" : "Invalid or expired modifier source"));
        }
    }
}
