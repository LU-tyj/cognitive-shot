using System;
using System.Collections.Generic;
namespace UnityEngine {
 public class Object { public string name; }
 public class Sprite : Object { }
 public class ScriptableObject : Object { }
 public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(){} public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type){} }
 public enum RuntimeInitializeLoadType { SubsystemRegistration, BeforeSceneLoad }
 public static class Application { public static event Action quitting; }
 public static class Debug { public static void LogError(object message){} public static void LogWarning(object message){} }
}
namespace UnityEngine.UI { public class Image { public UnityEngine.Sprite sprite; public bool enabled=true; } }
namespace Data.Card { public class CardDataSo : UnityEngine.ScriptableObject { public string CardId; } }
namespace UnityEngine.ResourceManagement.AsyncOperations {
 public enum AsyncOperationStatus { None, Succeeded, Failed }
 public class Operation<T> {
  public T Result; public bool Done, Valid=true; public Exception Error; public AsyncOperationStatus Status;
  public Action<AsyncOperationHandle<T>> Callbacks;
 }
 public struct AsyncOperationHandle<T> {
  public Operation<T> Op;
  public bool IsDone => Op.Done; public T Result => Op.Result; public Exception OperationException => Op.Error;
  public AsyncOperationStatus Status => Op.Status; public bool IsValid()=>Op!=null && Op.Valid;
  public event Action<AsyncOperationHandle<T>> Completed { add { Op.Callbacks+=value; } remove { Op.Callbacks-=value; } }
 }
}
namespace UnityEngine.AddressableAssets {
 using UnityEngine.ResourceManagement.AsyncOperations;
 public class AssetReferenceSprite {
  public string AssetGUID; public AssetReferenceSprite(string key){AssetGUID=key;}
  public object RuntimeKey=>AssetGUID; public bool RuntimeKeyIsValid()=>!string.IsNullOrEmpty(AssetGUID);
 }
 public static class Addressables {
  public static object Label; public static int Loads, Releases;
  public static AsyncOperationHandle<IList<Data.Card.CardDataSo>> Cards;
  public static List<AsyncOperationHandle<UnityEngine.Sprite>> Sprites=new();
  public static AsyncOperationHandle<IList<T>> LoadAssetsAsync<T>(object key,Action<T> callback,bool releaseDependenciesOnFailure) {
   Label=key; Loads++; var h=new AsyncOperationHandle<IList<T>>{Op=new()}; Cards=(AsyncOperationHandle<IList<Data.Card.CardDataSo>>)(object)h; return h;
  }
  public static AsyncOperationHandle<T> LoadAssetAsync<T>(object key) {
   var h=new AsyncOperationHandle<T>{Op=new()}; Sprites.Add((AsyncOperationHandle<UnityEngine.Sprite>)(object)h);return h;
  }
  public static void Release<T>(AsyncOperationHandle<T> h){if(!h.IsValid())throw new Exception("Double release");h.Op.Valid=false;Releases++;}
  public static void Complete<T>(AsyncOperationHandle<T> h,T result,bool success=true) { h.Op.Result=result;h.Op.Done=true;h.Op.Status=success?AsyncOperationStatus.Succeeded:AsyncOperationStatus.Failed;h.Op.Error=success?null:new Exception("Load failed");h.Op.Callbacks?.Invoke(h); }
 }
}
