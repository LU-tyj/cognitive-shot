using System;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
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

namespace UnityEngine { public static class Debug { public static void Log(object o){} public static void LogWarning(object o){} public static void LogException(Exception e){throw new Exception("Queue swallowed failure",e);} } }
namespace Gameplay.Data { public class BattleFieldModel {} }
namespace Utils.EventBus { public struct CardPlayStateChangedEvent {} public static class EventBus<T> { public static void Publish(T e){} } }

namespace Gameplay.Battle.Buff { public class BuffManager {} }
