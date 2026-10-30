// Engine/scheduler boundary only. All Modifier, Buff, cost, context and queue code is linked unchanged.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Linq;
namespace UnityEngine
{
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type){} }
    public enum RuntimeInitializeLoadType { SubsystemRegistration, BeforeSceneLoad }
    public static class Application { public static event Action quitting; }
    public class Object { public string name; }
    public partial class Transform { }
    public class MonoBehaviour : Object { public Transform transform = new(); public static T FindFirstObjectByType<T>() where T:new() => new(); }
    public partial class GameObject : Object { public bool activeSelf = true; public bool activeInHierarchy => activeSelf; public void SetActive(bool active) => activeSelf = active; }
    public class MinAttribute : Attribute { public MinAttribute(int value) {} }
    public class ScriptableObject : Object { }
    public class Sprite : Object { }
    public class TooltipAttribute : Attribute { public TooltipAttribute(string text) {} }
    public class HideInInspector : Attribute {}
    public class SerializeField : Attribute {}
    public class SerializeReference : Attribute {}
    public class SubclassSelector : Attribute {}
    public class CreateAssetMenuAttribute : Attribute { public string menuName; public string fileName; }
    public static class Mathf { public static int Max(int a, int b) => Math.Max(a,b); }
    public static class Debug
    {
        public static void Log(object message) {}
        public static void LogWarning(object message, object context = null) {}
        public static void LogError(object message, object context = null) {}
        public static void LogException(Exception exception) { Console.WriteLine("Expected exception boundary: "+exception.Message); }
    }
    public static class Resources { public static T Load<T>(string path) => default; }
}
namespace Cysharp.Threading.Tasks
{
    [AsyncMethodBuilder(typeof(UniTaskMethodBuilder))]
    public struct UniTask
    {
        internal Task Task;
        public TaskAwaiter GetAwaiter() => (Task ?? System.Threading.Tasks.Task.CompletedTask).GetAwaiter();
        public static UniTask<T> FromResult<T>(T value) => new() { Value = value };
        public static UniTask WaitWhile(Func<bool> predicate) => predicate() ? throw new Exception("Unexpected asynchronous wait") : default;
        public void Forget() { if (Task?.IsCompleted != false) GetAwaiter().GetResult(); }
    }
    public struct UniTask<T>
    {
        internal T Value;
        internal Task<T> Task;
        public TaskAwaiter<T> GetAwaiter() => (Task ?? System.Threading.Tasks.Task.FromResult(Value)).GetAwaiter();
    }
    public struct UniTaskMethodBuilder
    {
        private AsyncTaskMethodBuilder _builder;
        public static UniTaskMethodBuilder Create() => new() { _builder = AsyncTaskMethodBuilder.Create() };
        public UniTask Task => new() { Task = _builder.Task };
        public void SetResult() => _builder.SetResult();
        public void SetException(Exception error) => _builder.SetException(error);
        public void SetStateMachine(IAsyncStateMachine machine) => _builder.SetStateMachine(machine);
        public void Start<T>(ref T machine) where T:IAsyncStateMachine => _builder.Start(ref machine);
        public void AwaitOnCompleted<TA,TS>(ref TA awaiter, ref TS machine) where TA:INotifyCompletion where TS:IAsyncStateMachine => _builder.AwaitOnCompleted(ref awaiter,ref machine);
        public void AwaitUnsafeOnCompleted<TA,TS>(ref TA awaiter, ref TS machine) where TA:ICriticalNotifyCompletion where TS:IAsyncStateMachine => _builder.AwaitUnsafeOnCompleted(ref awaiter,ref machine);
    }
}

namespace Gameplay.Target
{
    public interface ITarget { int EntityId { get; } }
    public interface ITargetFilter { bool IsValid(int id, IReadOnlyCollection<int> selected); ITargetFilter Clone(); }
    public enum TargetType { None, SelfCarrier, SelfPlayer, OpponentPlayer, CardInHand, AnyNode, SelfCore, AnyCore }
    public class TargetResult { public ITargetSource Source; public IReadOnlyList<int> TargetIds = Array.Empty<int>(); }
    public static class TargetResolver
    {
        public static readonly List<int> Universe = new();
        public static HashSet<int> Resolve(ITargetSource source,IReadOnlyCollection<int> selected) => new(Universe);
        public static List<ITarget> ResolveTargets(ITargetSource source,IReadOnlyList<int> ids) => ids.Where(Universe.Contains).Select(id=>(ITarget)new Entity(id)).ToList();
        sealed class Entity:ITarget { public int EntityId {get;} public Entity(int id){EntityId=id;} }
    }
    public class TargetSelector { public static TargetSelector Instance = new(); public void Cancel() {} }
    public static class RandomTargetResolver
    { public static List<int> Resolve(global::Data.Card.TargetSpec spec, object source, Managers.RngSystem channel) => new(); }
}

namespace Gameplay.Data
{
    public class BattleFieldModel
    {
        public readonly List<Node.NodeModel> NodeModels = new();
        public Node.NodeModel GetNode(int id) => NodeModels.FirstOrDefault(n=>n.NodeId==id);
    }
    public static class BoardGeometry
    {
        public static int GridRows = 5, GridCols = 5;
        public static (int row, int col) IdToRowCol(int id) => (id / GridCols, id % GridCols);
        public static int RowColToId(int row, int col) => row * GridCols + col; public static readonly List<int> Neighbors = new(); public static IReadOnlyList<int> GetArea(int id,Gameplay.Target.AreaShape shape)=>Neighbors; }
}
namespace Gameplay.Data.Node
{
    public struct CoreInfo { public int CoreId; public int OwnerPlayerId; public bool IsReal; }
    public class NodeModel
    {
        public int NodeId; public bool IsDestroyed;
        public List<CoreInfo> Cores=new();
        public bool FindCore(int id)=>Cores.Any(c=>c.CoreId==id);
    }
}
namespace Managers
{
    public enum RngSystem { BuffTarget, CardTarget, CoreMove, CardShuffle }
    public class RandomManager { public static RandomManager Instance=new(); public int Calls; public bool HasSeed; public void SetSeed(string seed) {HasSeed=true;} public int GetNextInt(RngSystem channel,int min,int max){Calls++;return min;} }

}
// EventBus events that don't belong to the domain under test are excluded from the linked source set.
namespace Utils.EventBus
{
    public interface IEvent {}
    public struct CardPlayedEvent : IEvent
    {
        public int CardId; public int PlayerId; public global::Data.Card.CardType CardType;
        public IReadOnlyCollection<long> UsedModifierSourceIds;
        internal Gameplay.Battle.Buff.BuffManager ProcessedBy;
    }
    public struct CardModifiersChangedEvent:IEvent { public int PlayerId; }
    public struct CoresDeployedEvent:IEvent {}
    public struct CardZoneChangedEvent:IEvent { public int CardId; public Gameplay.Card.Zones.CardZone FromZone; public Gameplay.Card.Zones.CardZone ToZone; }
    public struct CardDiscardedEvent:IEvent { public int CardId; public Gameplay.Card.Zones.DiscardReason Reason; }
    public struct PlayerHpChangedEvent:IEvent { public int PlayerId; public int CurrentHp; }
    public struct PlayerTurnStartedEvent:IEvent { public int PlayerId; }
    public struct PlayerTurnEndedEvent:IEvent { public int PlayerId; }
    public struct CoreRemovedEvent:IEvent { public int CoreId; public int NodeId; }
    public struct NodeDestroyedEvent:IEvent { public int NodeId; public bool HitCore; public IReadOnlyList<Gameplay.Data.Node.CoreInfo> DestroyedCores; public int? AttackerPlayerId; }
    public struct DrawFailedEvent:IEvent { public int FailedCount; }
    public struct CardPlayStateChangedEvent:IEvent {}
    public struct BuffChangedEvent:IEvent { public int PlayerId; }
    public struct EmberChangedEvent:IEvent { public int Ember; }
}

namespace Data.Buff { public class BuffEventTypeAttribute:System.Attribute {} }

namespace Managers
{
    public class SceneSingleton<T> : UnityEngine.MonoBehaviour where T:class
    {
        public static T Instance;
        protected virtual void Awake() { Instance=this as T; }
        protected virtual void OnDestroy() { Instance=null; }
    }
    public class BattleManager
    {
        public static BattleManager Instance;
        public bool CanPlayerAct=true;
        public int LocalPlayerId;
        public Gameplay.Data.BattleFieldModel BattlefieldModel=new();
        public Gameplay.Battle.Buff.BuffManager BuffManager => RunManager.Instance.BuffManager;
        public object ProbabilityManager=new();
        public Gameplay.Battle.ActionQueue.ActionQueue ActionQueue;
    }
}
namespace Gameplay.Card
{
    public class CardViewController
    {
        public UnityEngine.Transform transform = new();
        public CardModel Model;
        public int Cancelled;
        public bool FailAnimation;
        public Action AnimationCallback;
        public void NotifyCancelled() => Cancelled++;
        public void PlayUseAnimation(Action callback) { if(FailAnimation) throw new Exception("animation failed"); AnimationCallback=callback; }
    }
}
namespace Gameplay.Card.Zones
{
    public class HandView
    {
        public int Retained;
        public CardViewController View = new();
        public bool TryGetCardView(int id,out CardViewController view) {view=View;return true;}
        public void RetainForUse(CardViewController view) => Retained++;
        public void ReleaseAfterUse(CardViewController view) => Retained--;
    }
}
namespace Gameplay.Card.ActionSteps
{
    public class SelectCostStep : IActionStep<Gameplay.Target.TargetResult>
    {
        public SelectCostStep(Gameplay.Card.Cost.CostSystem costs) {}
        public void OnEnter(ActionContext context) {}
        public Cysharp.Threading.Tasks.UniTask<Gameplay.Target.TargetResult> ExecuteAsync() => default;
        public void OnExit() {}
    }
}
namespace Cysharp.Threading.Tasks
{
    [AsyncMethodBuilder(typeof(UniTaskVoidMethodBuilder))]
    public struct UniTaskVoid { public void Forget() {} }
    public struct UniTaskVoidMethodBuilder
    {
        private AsyncTaskMethodBuilder _builder;
        public static UniTaskVoidMethodBuilder Create() => new(){_builder=AsyncTaskMethodBuilder.Create()};
        public UniTaskVoid Task => default;
        public void SetResult() => _builder.SetResult();
        public void SetException(Exception error) => _builder.SetException(error);
        public void SetStateMachine(IAsyncStateMachine machine) => _builder.SetStateMachine(machine);
        public void Start<T>(ref T machine) where T:IAsyncStateMachine => _builder.Start(ref machine);
        public void AwaitOnCompleted<TA,TS>(ref TA awaiter,ref TS machine) where TA:INotifyCompletion where TS:IAsyncStateMachine => _builder.AwaitOnCompleted(ref awaiter,ref machine);
        public void AwaitUnsafeOnCompleted<TA,TS>(ref TA awaiter,ref TS machine) where TA:ICriticalNotifyCompletion where TS:IAsyncStateMachine => _builder.AwaitUnsafeOnCompleted(ref awaiter,ref machine);
    }
}

namespace Gameplay.Card.ActionSteps
{
    public class SelectTargetStep:IActionStep<Gameplay.Target.TargetResult>
    {
        public SelectTargetStep(Gameplay.Target.ITargetSource source,UnityEngine.Transform origin,bool hasCost) {}
        public void OnEnter(ActionContext ctx) {}
        public Cysharp.Threading.Tasks.UniTask<Gameplay.Target.TargetResult> ExecuteAsync()=>default;
        public void OnExit() {}
    }
}
namespace Gameplay.Battle.ActionQueue.Actions
{
    public class MoveCoreAction:GameAction
    {
        public MoveCoreAction(int from,int to,int player,int? coreId = null) {}
        public override Cysharp.Threading.Tasks.UniTask<GameActionResult> ExecuteAsync(GameContext ctx)=>default;
    }
}

namespace System { public class AddTypeMenuAttribute : Attribute { public AddTypeMenuAttribute(string text) {} } }

namespace Data.Enemy { public class EnemyAIDataSo:UnityEngine.ScriptableObject {} }
namespace Gameplay.Enemy.EnemyAI
{
    public class EnemyAIRuntime
    {
        public EnemyAIRuntime(global::Data.Enemy.EnemyAIDataSo data,int player,Gameplay.Battle.ActionQueue.ActionQueue queue,Gameplay.Data.BattleFieldModel field,object probability) {}
        public void Dispose() {}
        public void GetNextIntent() {}
        public Cysharp.Threading.Tasks.UniTask ExecuteIntent()=>default;
    }
}
namespace Utils.EventBus
{
    public struct EnemyIntentPhaseEvent:IEvent {}
    public struct EnemyTurnPhaseEvent:IEvent {}
}
