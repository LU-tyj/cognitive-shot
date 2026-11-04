using System.Collections.Generic;
using UnityEngine;

namespace Utils.EventBus
{
    public static class EventBus<T> where T : IEvent {
        static readonly HashSet<IEventBinding<T>> bindings = new HashSet<IEventBinding<T>>();
        
        static EventBus() => EventBusUtil.Register(Clear);

        public static void Subscribe(EventBinding<T> binding) => bindings.Add(binding);
        public static void Unsubscribe(EventBinding<T> binding) => bindings.Remove(binding);

        public static void Publish(T @event) {
            var snapshot = new HashSet<IEventBinding<T>>(bindings);

            foreach (var binding in snapshot) {
                if (bindings.Contains(binding)) {
                    // Facts are already committed. A presentation subscriber must not abort remaining
                    // notifications or prevent the committed card's effects from being submitted.
                    try { binding.OnEvent.Invoke(@event); }
                    catch (System.Exception exception) { Debug.LogException(exception); }
                    try { binding.OnEventNoArgs.Invoke(); }
                    catch (System.Exception exception) { Debug.LogException(exception); }
                }
            }
        }

        static void Clear() {
            Debug.Log($"Clearing {typeof(T).Name} bindings");
            bindings.Clear();
        }
    }
}