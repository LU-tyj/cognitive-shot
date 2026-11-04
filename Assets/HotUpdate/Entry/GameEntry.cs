using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using Data.Card;
using Prototype;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.Initialization;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.AddressableAssets.ResourceLocators;
using Utils.EventBus;

namespace HotUpdate
{
    /// <summary>The only reflection entry. Completion means configuration and the real setup scene are ready.</summary>
    public static class GameEntry
    {
        private static Task _initialization;

        private static AsyncOperationHandle<IResourceLocator> _catalog;

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#endif
        public static void ResetSession()
        {
            Application.quitting -= Application_Quitting;
            CardDataBase.Reset();
            EventBusUtil.ClearAllBuses();
            if (_catalog.IsValid())
            {
                Addressables.Release(_catalog);
            }

            _catalog = default;
            _initialization = null;
            BattleSceneService.ResetSession();
            PrototypeSetupController.ResetSession();
            PrototypeMatchSettings.GridSize = 5;
            PrototypeMatchSettings.CoresPerSide = 3;
            PrototypeMatchSettings.SetupPending = true;
        }

        public static async Task StartAsync(string catalogPath)
        {
            await InitializeAsync(catalogPath);
            await BattleSceneService.LoadAsync();
            Managers.CardManager cards = Managers.CardManager.Instance;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (cards != null && !cards.IsInitializationComplete && Time.realtimeSinceStartup < deadline)
            {
                await Task.Yield();
            }

            if (cards == null || !cards.IsReady || Managers.BattleManager.Instance == null || Managers.RunManager.Instance == null)
            {
                throw new InvalidOperationException("The battle scene did not finish initializing its real managers.");
            }

            Debug.Log("[GameEntry] Business ready; cards=" + CardDataBase.Count);
        }

        public static Task InitializeAsync(string catalogPath) => _initialization ??= InitializeCoreAsync(catalogPath);
#if UNITY_EDITOR
        // Direct BattleScene Play uses the same explicit initialization as Bootstrap.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeDirectEditorPlay() => ObserveInitialization();

        private static async void ObserveInitialization()
        {
            try
            {
                await InitializeAsync("");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

#endif

        private static void Application_Quitting()
        {
            CardDataBase.ForgetAtShutdown();
            _catalog = default;
            _initialization = null;
            EventBusUtil.ClearAllBuses();
        }

        private static async Task InitializeCoreAsync(string catalogPath)
        {
            Application.quitting -= Application_Quitting;
            Application.quitting += Application_Quitting;
            if (!string.IsNullOrEmpty(catalogPath))
            {
                AddressablesRuntimeProperties.SetPropertyValue("CognitiveShotContentRoot", Path.GetDirectoryName(catalogPath).Replace('\\', '/'));
            }

            AsyncOperationHandle<IResourceLocator> initialize = Addressables.InitializeAsync(false);
            await initialize.Task;
            if (initialize.Status != AsyncOperationStatus.Succeeded)
            {
                throw initialize.OperationException ?? new Exception("Addressables initialization failed.");
            }

            Addressables.Release(initialize);
            if (!string.IsNullOrEmpty(catalogPath))
            {
                // Remove automatic/default locators: selected DLL and resources form one immutable version.
                Addressables.ClearResourceLocators();
                _catalog = Addressables.LoadContentCatalogAsync(catalogPath, false);
                await _catalog.Task;
                if (_catalog.Status != AsyncOperationStatus.Succeeded)
                {
                    throw _catalog.OperationException ?? new Exception("Selected catalog failed to load.");
                }
            }

            CardDataBase.Bootstrap();
            AsyncOperationHandle<IList<CardDataSo>> load = CardDataBase.LoadAsync();
            await load.Task;
            if (!CardDataBase.IsReady)
            {
                throw new InvalidOperationException("Card configuration failed validation.", CardDataBase.Error);
            }
        }
    }
}
