using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace HotUpdate
{
    public static class BattleSceneService
    {
        public const string Address = "Scenes/Battle";

        private static AsyncOperationHandle<SceneInstance> _scene;

        private static Task _loading;

        public static Task LoadAsync() => ReplaceAsync();

        public static Task ReloadAsync() => ReplaceAsync();

        internal static void ResetSession()
        {
            _scene = default;
            _loading = null;
        }

        private static Task ReplaceAsync()
        {
            if (_loading != null && !_loading.IsCompleted)
            {
                return _loading;
            }

            return _loading = ReplaceCoreAsync();
        }

        private static async Task ReplaceCoreAsync()
        {
            if (_scene.IsValid())
            {
                AsyncOperationHandle<SceneInstance> unload = Addressables.UnloadSceneAsync(_scene, false);
                await unload.Task;
                Debug.Log("[BattleScene] Unload completed: " + unload.Status);
                if (unload.Status != AsyncOperationStatus.Succeeded)
                {
                    throw unload.OperationException ?? new Exception("Cannot unload battle scene.");
                }

                Addressables.Release(unload);
                _scene = default;
            }
#if UNITY_EDITOR
            else
            {
                Scene direct = SceneManager.GetActiveScene();
                if (direct.path == "Assets/Scenes/BattleScene.unity")
                {
                    // Direct Play has no addressable handle. Keep a neutral scene while replacing it.
                    SceneManager.SetActiveScene(SceneManager.CreateScene("Editor Battle Host"));
                    AsyncOperation operation = SceneManager.UnloadSceneAsync(direct);
                    while (!operation.isDone)
                    {
                        await Task.Yield();
                    }
                }
            }

#endif
            Debug.Log("[BattleScene] Loading " + Address);
            _scene = Addressables.LoadSceneAsync(Address, LoadSceneMode.Additive, true);
            await _scene.Task;
            Debug.Log("[BattleScene] Load completed: " + _scene.Status);
            if (_scene.Status != AsyncOperationStatus.Succeeded)
            {
                throw _scene.OperationException ?? new Exception("BattleScene Addressables load failed.");
            }

            if (!SceneManager.SetActiveScene(_scene.Result.Scene))
            {
                throw new Exception("Battle scene could not become active.");
            }

            await Task.Yield(); // allow Start to run before readiness checks
        }
    }
}
