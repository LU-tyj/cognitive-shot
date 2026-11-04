using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HybridCLR;
using UnityEngine;

namespace CognitiveShot.Bootstrap
{
    public sealed class HotUpdateLoader
    {
        private static bool _isPlayerAssemblyLoaded;

        public async Task StartAsync(SelectedRelease release, bool isEditorMode)
        {
            Assembly assembly;
            string catalog = "";
            if (isEditorMode)
            {
                // 扫描当前程序集，找到HotUpdateAssembly
                assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(loadedAssembly => loadedAssembly.GetName().Name == "HotUpdateAssembly");
                if (assembly == null)
                {
                    throw new InvalidOperationException("Editor business assembly is unavailable.");
                }
            }
            else
            {
                if (release == null)
                {
                    throw new ArgumentNullException(nameof(release));
                }

                if (_isPlayerAssemblyLoaded || AppDomain.CurrentDomain.GetAssemblies().Any(loadedAssembly => loadedAssembly.GetName().Name == "HotUpdateAssembly"))
                {
                    throw new InvalidOperationException("Business assembly already loaded. Restart the application before retrying.");
                }

                foreach (var file in release.Manifest.Files.Where(file => file.Kind == "metadata"))
                {
                    // 运行时加载并注入补充的元数据DLL
                    LoadImageErrorCode code = RuntimeApi.LoadMetadataForAOTAssembly(File.ReadAllBytes(UpdateManifest.GetSafePath(release.Root, file.Path)), HomologousImageMode.SuperSet);
                    if (code != LoadImageErrorCode.OK)
                    {
                        throw new InvalidOperationException("AOT metadata load failed: " + file.Path + " (" + code + ")");
                    }
                }

                // Set before Assembly.Load: a partially failed load must never trigger an in-process fallback.
                _isPlayerAssemblyLoaded = true;
                
                // 加载热更新包
                assembly = Assembly.Load(File.ReadAllBytes(UpdateManifest.GetSafePath(release.Root, UpdateManifest.AssemblyPath)));
                catalog = UpdateManifest.GetSafePath(release.Root, release.Manifest.CatalogPath);
            }

            // 反射获取 GameEntry 类，调用 StartAsync 方法
            Type type = assembly.GetType(isEditorMode ? "HotUpdate.GameEntry" : release.Manifest.EntryType, true);
            MethodInfo method = type.GetMethod("StartAsync", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            if (method == null || !typeof(Task).IsAssignableFrom(method.ReturnType))
            {
                throw new MissingMethodException(type.FullName, "public static Task StartAsync(string catalogPath)");
            }

            Task ready;
            try
            {
                ready = method.Invoke(null, new object[] { catalog }) as Task;
            }
            catch (TargetInvocationException exception)
            {
                throw exception.InnerException ?? exception;
            }

            if (ready == null)
            {
                throw new InvalidOperationException("Business entry returned no readiness task.");
            }

            await ready;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEditorSession()
        {
#if UNITY_EDITOR
            _isPlayerAssemblyLoaded = false;
#endif
        }
    }
}
