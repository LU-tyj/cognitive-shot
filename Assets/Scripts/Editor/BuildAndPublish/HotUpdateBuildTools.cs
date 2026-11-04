using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using HybridCLR.Commands;
using HybridCLR.HotUpdate;
using HybridCLR.Installer;
using HybridCLR.Settings;
using HybridCLR;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CognitiveShot.EditorTools
{
    /// <summary>Builds immutable, complete offline releases against one frozen IL2CPP player.</summary>
    public static class HotUpdateBuildTools
    {
        private const string Menu = "Tools/Cognitive Shot/Hot Update/";

        private const string BaselineName = "macos-v1";

        private const string BootstrapScene = "Assets/Scenes/Bootstrap.unity";

        private const string BattleScene = "Assets/Scenes/BattleScene.unity";

        private const string BuildVariable = "CognitiveShotBuildRoot";

        private const string LoadVariable = "CognitiveShotLoadRoot";

        private const BuildTarget Target = BuildTarget.StandaloneOSX;
        static string Root => Path.GetFullPath("LocalHotUpdate");
        static string Baseline => Path.Combine(Root, "baseline", BaselineName);
        static string Embedded => Path.GetFullPath("Assets/StreamingAssets/HotUpdate");
        static string HotDll => Path.Combine(SettingsUtil.GetHotUpdateDllsOutputDirByTarget(Target), "HotUpdateAssembly.dll");
        static string PostStrip => SettingsUtil.GetAssembliesPostIl2CppStripDir(Target);
        static AddressableAssetSettings Settings => AddressableAssetSettingsDefaultObject.Settings;

        [MenuItem(Menu + "Install Local HybridCLR")]
        public static void InstallLocalHybridCLR()
        {
            RequireIdle();
            if (Directory.Exists(Baseline))
            {
                throw new BuildFailedException("Do not replace the local toolchain of a frozen baseline; create a new package baseline first.");
            }

            HybridCLRSettings settings = HybridCLRSettings.instance;
            settings.enable = true;
            settings.useGlobalIl2cpp = false;
            HybridCLRSettings.Save();
            // This package API is synchronous and uses Unity APIs: keep it on the Editor main thread.
            // It copies Editor files into Library/HybridCLR, then replaces only the local libil2cpp.
            var installer = new InstallerController();
            if (installer.HasInstalledHybridCLR() && installer.InstalledLibil2cppVersion == installer.PackageVersion)
            {
                Debug.Log("[HotUpdate] Matching project-local HybridCLR is already installed: " + SettingsUtil.LocalIl2CppDir);
                return;
            }

            installer.InstallDefaultHybridCLR();
            installer = new InstallerController();
            if (!installer.HasInstalledHybridCLR() || installer.InstalledLibil2cppVersion != installer.PackageVersion)
            {
                throw new BuildFailedException("Project-local HybridCLR installation did not complete for the installed package version.");
            }

            Debug.Log("[HotUpdate] Local installer completed: " + SettingsUtil.LocalIl2CppDir);
        }

        [MenuItem(Menu + "Prepare Project")]
        public static void PrepareProject()
        {
            RequireIdle();
            if (Directory.Exists(Baseline))
            {
                throw new BuildFailedException("A baseline is frozen. Prepare a new package baseline before changing player configuration.");
            }

            HybridCLRSettings hybrid = HybridCLRSettings.instance;
            hybrid.enable = true;
            hybrid.useGlobalIl2cpp = false;
            hybrid.hotUpdateAssemblyDefinitions = new[]
            {
                AssetDatabase.LoadAssetAtPath<UnityEditorInternal.AssemblyDefinitionAsset>("Assets/HotUpdate/HotUpdateAssembly.asmdef")
            };
            hybrid.hotUpdateAssemblies = Array.Empty<string>();
            HybridCLRSettings.Save();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Unity_4_8);
            // The updater is local development infrastructure; release builds should use HTTPS.
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            EditorUserBuildSettings.development = false;
            if (Settings == null)
            {
                throw new BuildFailedException("Create the existing project's Addressables settings first.");
            }

            EnrollAssets();
            MigrateSerializedTypes();
            if (!File.Exists(BootstrapScene))
            {
                SceneSetup[] previous = EditorSceneManager.GetSceneManagerSetup();
                try
                {
                    Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    Type type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("CognitiveShot.Bootstrap.GameBootstrap")).FirstOrDefault(type => type != null);
                    if (type == null)
                    {
                        throw new BuildFailedException("Game.Bootstrap must compile before preparing the scene.");
                    }

                    new GameObject("GameBootstrap").AddComponent(type);
                    if (!EditorSceneManager.SaveScene(scene, BootstrapScene))
                    {
                        throw new BuildFailedException("Cannot save Bootstrap scene.");
                    }
                }
                finally
                {
                    EditorSceneManager.RestoreSceneManagerSetup(previous);
                }
            }

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootstrapScene, true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log("[HotUpdate] Project prepared. Install HybridCLR with its project-local Installer, then Validate Setup.");
        }

        [MenuItem(Menu + "Validate Setup")]
        public static void ValidateSetup()
        {
            RequireIdle();
            if (EditorUserBuildSettings.activeBuildTarget != Target)
            {
                throw new BuildFailedException("Switch the active build target to macOS first.");
            }

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, Target))
            {
                throw new BuildFailedException("Install macOS IL2CPP build support.");
            }

            if (!HybridCLRSettings.instance.enable || HybridCLRSettings.instance.useGlobalIl2cpp)
            {
                throw new BuildFailedException("Enable HybridCLR and disable Use Global Il2cpp.");
            }

            var installer = new InstallerController();
            if (!installer.HasInstalledHybridCLR() || installer.InstalledLibil2cppVersion != installer.PackageVersion)
            {
                throw new BuildFailedException("HybridCLR project-local Installer is missing or its version differs from the package; run Install Local HybridCLR.");
            }

            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) != ScriptingImplementation.IL2CPP)
            {
                throw new BuildFailedException("macOS scripting backend must be IL2CPP.");
            }

            if (PlayerSettings.GetApiCompatibilityLevel(NamedBuildTarget.Standalone) != ApiCompatibilityLevel.NET_Unity_4_8)
            {
                throw new BuildFailedException("macOS API compatibility must be .NET Framework; run Prepare Project.");
            }

            if (EditorUserBuildSettings.development)
            {
                throw new BuildFailedException("Baseline and patch use Release; disable Development Build.");
            }

            UnityEditorInternal.AssemblyDefinitionAsset[] definitions = HybridCLRSettings.instance.hotUpdateAssemblyDefinitions;
            if (definitions == null || definitions.Count(assembly => assembly != null && assembly.name == "HotUpdateAssembly") != 1 || SettingsUtil.HotUpdateAssemblyNamesExcludePreserved.Count != 1 || (HybridCLRSettings.instance.hotUpdateAssemblies ?? Array.Empty<string>()).Contains("HotUpdateAssembly"))
            {
                throw new BuildFailedException("Register HotUpdateAssembly exactly once in HybridCLR assembly definitions.");
            }

            if (!File.Exists(BootstrapScene) || EditorBuildSettings.scenes.Count(scene => scene.enabled) != 1 || EditorBuildSettings.scenes.First(scene => scene.enabled).path != BootstrapScene)
            {
                throw new BuildFailedException("Only Bootstrap.unity may be enabled in player scenes; run Prepare Project.");
            }

            if (Settings == null || Settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(BattleScene))?.address != "Scenes/Battle")
            {
                throw new BuildFailedException("BattleScene Addressables address must be Scenes/Battle.");
            }

            ValidateAssemblyBoundaries();
            if (!Settings.EnableJsonCatalog || !Settings.DisableCatalogUpdateOnStartup || Settings.BuildAddressablesWithPlayerBuild != AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer)
            {
                throw new BuildFailedException("Run Prepare Project: JSON catalogs, disabled startup catalog updates and independent resource builds are required.");
            }

            Debug.Log("[HotUpdate] Setup checks passed. This does not replace a real IL2CPP build and player acceptance.");
        }

        [MenuItem(Menu + "Build Base Player")]
        public static void BuildBasePlayer()
        {
            ValidateSetup();
            if (Directory.Exists(Baseline) || Directory.Exists(Path.Combine(Root, "player-v1")))
            {
                throw new BuildFailedException("The base player/baseline already exists and is immutable. Use a new package baseline for another player.");
            }

            Directory.CreateDirectory(Root);
            const long version = 1;
            string stage = StagePath(version);
            if (Directory.Exists(stage))
            {
                throw new BuildFailedException("Remove the incomplete staged first release before retrying: " + stage);
            }

            PrebuildCommand.GenerateAll();
            CompileDllCommand.CompileDll(Target, false);
            BuildContent(stage, version);
            CopyHotDll(stage);
            // GenerateAll metadata is provisional. A second build incorporates the actual first player's stripped assemblies.
            CopyMetadata(PostStrip, stage);
            WriteManifest(stage, version);
            string playerTemp = Path.Combine(Root, "building-player", "CognitiveShot.app");
            string previousHash = null;
            bool isStable = false;
            for (int pass = 0; pass < 3; pass++)
            {
                CopyReleaseToStreamingAssets(stage);
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { BootstrapScene }, target = Target, locationPathName = playerTemp, options = BuildOptions.None });
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new BuildFailedException("Base player build failed: " + report.summary.result);
                }

                string finalHash = TreeHash(PostStrip, "*.dll");
                if (previousHash == finalHash)
                {
                    isStable = true;
                    break;
                }

                previousHash = finalHash;
                CopyMetadata(PostStrip, stage);
                WriteManifest(stage, version);
            }

            if (!isStable)
            {
                throw new BuildFailedException("Player AOT metadata did not stabilize after three passes. Nothing was frozen or published.");
            }

            var checker = new MissingMetadataChecker(PostStrip, new[] { "HotUpdateAssembly" });
            if (!checker.Check(HotDll))
            {
                throw new BuildFailedException("The base hot-update DLL references stripped AOT members.");
            }

            // Freeze only after shipped metadata and final-player output agree byte-for-byte.
            Directory.CreateDirectory(Baseline);
            CopyDirectory(PostStrip, Path.Combine(Baseline, "aot"));
            CopyDirectory(Path.Combine(stage, "metadata"), Path.Combine(Baseline, "metadata"));
            CopyDirectory(Path.Combine(Root, "addressables-state", version.ToString()), Path.Combine(Baseline, "addressables-state"));
            CopyDirectory("Assets/AddressableAssetsData", Path.Combine(Baseline, "addressables-settings"));
            string finalPlayer = Path.Combine(Root, "player-v1");
            Directory.Move(Path.Combine(Root, "building-player"), finalPlayer);
            var frozen = new Frozen
            {
                UnityVersion = Application.unityVersion,
                Configuration = ConfigurationHash(),
                AotInputs = AotInputHash(),
                PostStrip = previousHash,
                PlayerExecutable = TreeHash(Path.Combine(finalPlayer, "CognitiveShot.app", "Contents", "MacOS"), "*"),
                PlayerFiles = TreeHash(Path.Combine(finalPlayer, "CognitiveShot.app"), "*"),
                AddressablesState = TreeHash(Path.Combine(Baseline, "addressables-state"), "*"),
                Metadata = TreeHash(Path.Combine(Baseline, "metadata"), "*"),
                AddressablesSettings = TreeHash(Path.Combine(Baseline, "addressables-settings"), "*"),
                FirstVersion = version
            };
            File.WriteAllText(Path.Combine(Baseline, "baseline.json"), JsonUtility.ToJson(frozen, true));
            File.WriteAllText(Path.Combine(Root, "latest-stage.txt"), stage);
            Debug.Log("[HotUpdate] Base player frozen: " + finalPlayer + ". Publish Local to expose the complete first release.");
        }

        [MenuItem(Menu + "Build Patch")]
        public static void BuildPatch()
        {
            ValidateSetup();
            VerifyBaseline();
            long version = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string stage = StagePath(version);
            if (Directory.Exists(stage))
            {
                throw new BuildFailedException("Version already staged: " + version);
            }

            CompileDllCommand.CompileDll(Target, false);
            if (!new MissingMetadataChecker(Path.Combine(Baseline, "aot"), new[] { "HotUpdateAssembly" }).Check(HotDll))
            {
                throw new BuildFailedException("Patch calls missing AOT metadata; it requires a new base player.");
            }

            BuildContent(stage, version);
            CopyHotDll(stage);
            CopyDirectory(Path.Combine(Baseline, "metadata"), Path.Combine(stage, "metadata"));
            WriteManifest(stage, version);
            VerifyBaseline();
            File.WriteAllText(Path.Combine(Root, "latest-stage.txt"), stage);
            Debug.Log("[HotUpdate] Complete patch staged: " + stage + ". No player was rebuilt.");
        }

        [MenuItem(Menu + "Publish Local")]
        public static void PublishLocal()
        {
            RequireIdle();
            VerifyBaseline();
            string stage = File.ReadAllText(Path.Combine(Root, "latest-stage.txt")).Trim();
            if (!Path.GetFullPath(stage).StartsWith(Path.Combine(Root, "staged") + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new BuildFailedException("Invalid stage path.");
            }

            Release manifest = JsonUtility.FromJson<Release>(File.ReadAllText(Path.Combine(stage, "version.json")));
            JsonUtility.FromJson<CognitiveShot.Bootstrap.UpdateManifest>(File.ReadAllText(Path.Combine(stage, "version.json"))).Validate(BaselineName, "macos");
            foreach (var file in manifest.Files)
            {
                string filePath = Path.Combine(stage, file.Path);
                if (!File.Exists(filePath) || new FileInfo(filePath).Length != file.Size || ComputeFileHash(filePath) != file.Sha256)
                {
                    throw new BuildFailedException("Staged release failed integrity validation: " + file.Path);
                }
            }

            string server = Path.Combine(Root, "server", "macos");
            string currentManifest = Path.Combine(server, "version.json");
            if (File.Exists(currentManifest) && JsonUtility.FromJson<Release>(File.ReadAllText(currentManifest)).ContentVersion >= manifest.ContentVersion)
            {
                throw new BuildFailedException("Publish a strictly newer content version; the current server release is already as new or newer.");
            }

            string release = Path.Combine(server, "releases", manifest.ContentVersion.ToString());
            if (Directory.Exists(release))
            {
                throw new BuildFailedException("Published releases are immutable: " + release);
            }

            string temporary = release + ".publishing";
            CopyDirectory(stage, temporary);
            Directory.CreateDirectory(Path.GetDirectoryName(release));
            Directory.Move(temporary, release);
            // Readers see the new path only after the entire immutable release exists.
            string path = Path.Combine(server, "version.json");
            File.Copy(Path.Combine(release, "version.json"), path + ".tmp", true);
            if (File.Exists(path))
            {
                File.Replace(path + ".tmp", path, null);
            }
            else
            {
                File.Move(path + ".tmp", path);
            }

            Debug.Log("[HotUpdate] Published " + manifest.ContentVersion + ". Serve with: python3 -m http.server 8000 --bind 127.0.0.1 --directory LocalHotUpdate/server");
        }

        [MenuItem(Menu + "Show Paths")]
        public static void ShowPaths() => Debug.Log("[HotUpdate]\nOutput: " + Root + "\nBaseline: " + Baseline + "\nBuilt-in: " + Embedded + "\nEditor cache (player differs): " + Application.persistentDataPath + "/HotUpdate/" + BaselineName + "/macos\nManifest: http://127.0.0.1:8000/macos/version.json");

        private static void EnrollAssets()
        {
            AddressableAssetGroup group = Settings.FindGroup("Data") ?? Settings.DefaultGroup;
            if (group == null)
            {
                throw new BuildFailedException("Addressables has no default group.");
            }

            foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/Data", "Assets/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (path.Contains("/Resources/"))
                {
                    throw new BuildFailedException("Business resources must move out of Resources with GUIDs preserved: " + path);
                }

                if (Settings.FindAssetEntry(guid) == null)
                {
                    Settings.CreateOrMoveEntry(guid, group);
                }
            }

            AddressableAssetEntry battle = Settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(BattleScene), group);
            battle.address = "Scenes/Battle";
            Settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            Settings.BuildRemoteCatalog = true;
            Settings.EnableJsonCatalog = true;
            Settings.DisableCatalogUpdateOnStartup = true;
#if ENABLE_JSON_CATALOG
            Settings.BundleLocalCatalog = false;
#endif
            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone, out string[] symbols);
            if (!symbols.Contains("ENABLE_JSON_CATALOG"))
            {
                PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, symbols.Concat(new[] { "ENABLE_JSON_CATALOG" }).ToArray());
            }

            EditorUtility.SetDirty(Settings);
        }

        private static void MigrateSerializedTypes()
        {
            var paths = new List<string>();
            System.Reflection.Assembly assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == "HotUpdateAssembly");
            if (assembly == null)
            {
                throw new BuildFailedException("HotUpdateAssembly must compile before serialization migration.");
            }

            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/Data" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset == null)
                    {
                        continue;
                    }

                    // MovedFrom attributes restore managed references; never reset missing objects to hide data loss.
                    if (UnityEditor.SerializationUtility.HasManagedReferencesWithMissingTypes(asset))
                    {
                        throw new BuildFailedException("Unresolved SerializeReference type in " + path + "; repair its explicit MovedFrom mapping before saving.");
                    }

                    var serialized = new SerializedObject(asset);
                    SerializedProperty property = serialized.GetIterator();
                    bool hasChanged = false;
                    while (property.Next(true))
                    {
                        if (property.propertyType != SerializedPropertyType.String || property.name != "TypeName")
                        {
                            continue;
                        }

                        string old = property.stringValue;
                        if (string.IsNullOrEmpty(old) || !old.Contains(", Assembly-CSharp"))
                        {
                            continue;
                        }

                        string typeName = old.Split(',')[0].Trim();
                        Type migrated = assembly.GetType(typeName);
                        if (migrated == null)
                        {
                            throw new BuildFailedException("Cannot map serialized Buff event " + old + " in " + path);
                        }

                        property.stringValue = migrated.AssemblyQualifiedName;
                        hasChanged = true;
                    }

                    if (hasChanged)
                    {
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                paths.Add(path);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.ForceReserializeAssets(paths, ForceReserializeAssetsOptions.ReserializeAssets);
        }

        private static void ValidateAssemblyBoundaries()
        {
            Assembly[] assemblies = CompilationPipeline.GetAssemblies(AssembliesType.Player);
            var names = new HashSet<string>(assemblies.Select(assembly => assembly.name), StringComparer.Ordinal);
            foreach (string required in new[]
            {
                "Game.Foundation",
                "Game.Bootstrap",
                "HotUpdateAssembly"
            }

            )
            {
                if (!names.Contains(required))
                {
                    throw new BuildFailedException("Missing player assembly: " + required);
                }
            }

            foreach (var assembly in assemblies)
            {
                if (assembly.name == "HotUpdateAssembly")
                {
                    if (assembly.assemblyReferences.Any(assembly => assembly.name == "Assembly-CSharp" || assembly.name == "Assembly-CSharp-firstpass" || assembly.name == "Game.Editor"))
                    {
                        throw new BuildFailedException("HotUpdateAssembly cannot reference default or Editor assemblies.");
                    }

                    continue;
                }

                // Every player assembly except the hot DLL is AOT, including third-party assemblies.
                var pending = new Stack<UnityEditor.Compilation.Assembly>(assembly.assemblyReferences);
                var visited = new HashSet<string>(StringComparer.Ordinal);
                while (pending.Count > 0)
                {
                    Assembly dependency = pending.Pop();
                    if (!visited.Add(dependency.name))
                    {
                        continue;
                    }

                    if (dependency.name == "HotUpdateAssembly")
                    {
                        throw new BuildFailedException("AOT assembly " + assembly.name + " depends on HotUpdateAssembly; remove the reverse dependency.");
                    }

                    foreach (var reference in dependency.assemblyReferences)
                    {
                        pending.Push(reference);
                    }
                }
            }

            if (names.Contains("Game.Editor"))
            {
                throw new BuildFailedException("Game.Editor must be Editor only.");
            }
        }

        private static Frozen VerifyBaseline()
        {
            string file = Path.Combine(Baseline, "baseline.json");
            if (!File.Exists(file))
            {
                throw new BuildFailedException("Build and freeze the base player first.");
            }

            Frozen frozen = JsonUtility.FromJson<Frozen>(File.ReadAllText(file));
            if (frozen.UnityVersion != Application.unityVersion || frozen.Configuration != ConfigurationHash() || frozen.AotInputs != AotInputHash())
            {
                throw new BuildFailedException("AOT source, toolchain or player settings changed since the base player. Restore them or create a new package baseline.");
            }

            if (frozen.PostStrip != TreeHash(Path.Combine(Baseline, "aot"), "*.dll") || frozen.AddressablesState != TreeHash(Path.Combine(Baseline, "addressables-state"), "*") || frozen.Metadata != TreeHash(Path.Combine(Baseline, "metadata"), "*") || frozen.AddressablesSettings != TreeHash(Path.Combine(Baseline, "addressables-settings"), "*"))
            {
                throw new BuildFailedException("Frozen baseline files changed; restore the original baseline.");
            }

            string executable = Path.Combine(Root, "player-v1", "CognitiveShot.app", "Contents", "MacOS");
            if (TreeHash(executable, "*") != frozen.PlayerExecutable)
            {
                throw new BuildFailedException("Frozen player executable changed.");
            }

            if (string.IsNullOrEmpty(frozen.PlayerFiles) || TreeHash(Path.Combine(Root, "player-v1", "CognitiveShot.app"), "*") != frozen.PlayerFiles)
            {
                throw new BuildFailedException("Frozen player application files changed or the baseline predates full application hashing.");
            }

            return frozen;
        }

        private static void BuildContent(string stage, long version)
        {
            string content = Path.Combine(stage, "content");
            Directory.CreateDirectory(content);
            AddressableAssetSettings settings = Settings;
            AddressableAssetProfileSettings profiles = settings.profileSettings;
            profiles.CreateValue(BuildVariable, content);
            profiles.CreateValue(LoadVariable, "{CognitiveShotContentRoot}");
            profiles.SetValue(settings.activeProfileId, BuildVariable, content);
            profiles.SetValue(settings.activeProfileId, LoadVariable, "{CognitiveShotContentRoot}");
            foreach (var group in settings.groups.Where(group => group != null))
            {
                BundledAssetGroupSchema schema = group.GetSchema<BundledAssetGroupSchema>();
                if (schema == null)
                {
                    continue;
                }

                schema.BuildPath.SetVariableByName(settings, BuildVariable);
                schema.LoadPath.SetVariableByName(settings, LoadVariable);
                schema.UseAssetBundleCache = true;
                EditorUtility.SetDirty(schema);
            }

            settings.RemoteCatalogBuildPath.SetVariableByName(settings, BuildVariable);
            settings.RemoteCatalogLoadPath.SetVariableByName(settings, LoadVariable);
            settings.BuildRemoteCatalog = true;
            settings.EnableJsonCatalog = true;
            settings.DisableCatalogUpdateOnStartup = true;
#if ENABLE_JSON_CATALOG
            settings.BundleLocalCatalog = false;
#endif
            settings.OverridePlayerVersion = version.ToString();
            settings.ContentStateBuildPath = Path.Combine(Root, "addressables-state", version.ToString());
            Directory.CreateDirectory(settings.ContentStateBuildPath);
            settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);
            if (!string.IsNullOrEmpty(result.Error))
            {
                throw new BuildFailedException("Addressables build failed: " + result.Error);
            }

            string catalog = Directory.GetFiles(content, "catalog_*.json", SearchOption.AllDirectories).SingleOrDefault();
            if (catalog == null)
            {
                throw new BuildFailedException("Expected an unbundled JSON Addressables catalog in " + content);
            }

            File.Copy(catalog, Path.Combine(content, "catalog.json"), false);
            if (!Directory.GetFiles(settings.ContentStateBuildPath, "*.bin", SearchOption.AllDirectories).Any())
            {
                throw new BuildFailedException("Addressables content-state was not produced.");
            }
        }

        private static void CopyHotDll(string stage)
        {
            Directory.CreateDirectory(Path.Combine(stage, "dll"));
            File.Copy(HotDll, Path.Combine(stage, "dll", "HotUpdateAssembly.dll.bytes"), false);
        }

        private static void CopyMetadata(string source, string stage)
        {
            string destination = Path.Combine(stage, "metadata");
            if (Directory.Exists(destination))
            {
                Directory.Delete(destination, true);
            }

            Directory.CreateDirectory(destination);
            string[] files = Directory.GetFiles(source, "*.dll");
            var hotNames = new HashSet<string>(SettingsUtil.HotUpdateAssemblyNamesExcludePreserved, StringComparer.Ordinal);
            if (files.Any(file => hotNames.Contains(Path.GetFileNameWithoutExtension(file))))
            {
                throw new BuildFailedException("Stripped AOT output contains a hot-update DLL. Refusing to ship it as AOT metadata.");
            }

            if (files.Length == 0)
            {
                throw new BuildFailedException("No stripped AOT assemblies found: " + source);
            }

            // Conservative superset: every final stripped AOT DLL, not freshly generated patch metadata.
            foreach (string file in files)
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file) + ".bytes"));
            }
        }

        private static void WriteManifest(string stage, long version)
        {
            var release = new Release
            {
                ContentVersion = version
            };
            foreach (string file in Directory.GetFiles(stage, "*", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.Ordinal))
            {
                string relative = file.Substring(stage.Length + 1).Replace('\\', '/');
                if (relative == "version.json" || relative.EndsWith(".meta", StringComparison.Ordinal))
                {
                    continue;
                }

                release.Files.Add(new ReleaseFile { Path = relative, Size = new FileInfo(file).Length, Sha256 = ComputeFileHash(file), Kind = relative.StartsWith("dll/") ? "dll" : relative.StartsWith("metadata/") ? "metadata" : relative == "content/catalog.json" ? "catalog" : "bundle" });
            }

            File.WriteAllText(Path.Combine(stage, "version.json"), JsonUtility.ToJson(release, true), new UTF8Encoding(false));
        }

        private static string StagePath(long version) => Path.Combine(Root, "staged", version.ToString());

        private static void RequireIdle()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                throw new BuildFailedException("Exit Play mode and wait for compilation before building.");
            }
        }

        private static void CopyReleaseToStreamingAssets(string stage)
        {
            if (Directory.Exists(Embedded))
            {
                Directory.Delete(Embedded, true);
            }

            CopyDirectory(stage, Embedded);
            AssetDatabase.Refresh();
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(Path.Combine(destination, directory.Substring(source.Length).TrimStart('/', '\\')));
            }

            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                if (!file.EndsWith(".meta", StringComparison.Ordinal))
                {
                    File.Copy(file, Path.Combine(destination, file.Substring(source.Length).TrimStart('/', '\\')), false);
                }
            }
        }

        private static string ComputeFileHash(string file)
        {
            using SHA256 hash = SHA256.Create();
            using FileStream stream = File.OpenRead(file);
            return Hex(hash.ComputeHash(stream));
        }

        private static string Hex(byte[] data) => BitConverter.ToString(data).Replace("-", "").ToLowerInvariant();

        private static string HashText(string text)
        {
            using SHA256 hash = SHA256.Create();
            return Hex(hash.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }

        private static string TreeHash(string directory, string pattern)
        {
            if (!Directory.Exists(directory))
            {
                throw new BuildFailedException("Missing baseline directory: " + directory);
            }

            return HashText(string.Join("\n", Directory.GetFiles(directory, pattern, SearchOption.AllDirectories).Where(path => !path.EndsWith(".meta", StringComparison.Ordinal)).OrderBy(path => path, StringComparer.Ordinal).Select(path => path.Substring(directory.Length).Replace('\\', '/') + ":" + ComputeFileHash(path))));
        }

        private static string ConfigurationHash() => HashText(Application.unityVersion + "\n" + string.Join("\n", new[] { "ProjectSettings/ProjectSettings.asset", "ProjectSettings/HybridCLRSettings.asset", "Packages/manifest.json", "Packages/packages-lock.json", "Packages/com.code-philosophy.hybridclr/package.json", "Packages/com.code-philosophy.hybridclr/Data~/hybridclr_version.json", new InstallerController().LocalVersionFile }.Where(File.Exists).Select(path => path + ":" + ComputeFileHash(path))));

        private static string AotInputHash()
        {
            string generatedLink = Path.Combine(Settings.ConfigFolder, "link.xml").Replace('\\', '/');
            string archivedLink = Path.Combine(Baseline, "addressables-settings", "link.xml");
            bool hasArchivedLink = File.Exists(archivedLink);
            Dictionary<string, string> inputs = Directory.GetFiles("Assets", "*", SearchOption.AllDirectories).Where(path => (path.EndsWith(".cs", StringComparison.Ordinal) || path.EndsWith(".asmdef", StringComparison.Ordinal) || path.EndsWith(".dll", StringComparison.Ordinal) || path.EndsWith("link.xml", StringComparison.Ordinal)) && !path.StartsWith("Assets/HotUpdate/", StringComparison.Ordinal) && !path.Contains("/Editor/") && !path.StartsWith("Assets/Editor/", StringComparison.Ordinal)).Where(path => !hasArchivedLink || !string.Equals(path.Replace('\\', '/'), generatedLink, StringComparison.Ordinal)).ToDictionary(path => path, ComputeFileHash, StringComparer.Ordinal);
            // AddressablesPlayerBuildProcessor.PrepareForPlayerbuild copies its generated linker file
            // into Settings.ConfigFolder/link.xml; RemovePlayerBuildLinkXML removes it after reload.
            // Hash the exact shipped copy under its original canonical key even after that cleanup.
            // All other source linker files remain live inputs; the immutable archive is verified too.
            if (hasArchivedLink)
            {
                inputs.Add(generatedLink, ComputeFileHash(archivedLink));
            }

            return HashText(string.Join("\n", inputs.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key + ":" + pair.Value)));
        }

        [Serializable]
        private sealed class Release
        {
            // Keep serialized field names stable for existing release and baseline JSON.
            [SerializeField]
            private int schemaVersion = 1;

            [SerializeField]
            private string packageBaseline = BaselineName;

            [SerializeField]
            private string platform = "macos";

            [SerializeField]
            private long contentVersion;

            [SerializeField]
            private string entryType = "HotUpdate.GameEntry";

            [SerializeField]
            private string catalogPath = "content/catalog.json";

            [SerializeField]
            private List<ReleaseFile> files = new();

            public int SchemaVersion
            {
                get => schemaVersion;
                set => schemaVersion = value;
            }

            public string PackageBaseline
            {
                get => packageBaseline;
                set => packageBaseline = value;
            }

            public string Platform
            {
                get => platform;
                set => platform = value;
            }

            public long ContentVersion
            {
                get => contentVersion;
                set => contentVersion = value;
            }

            public string EntryType
            {
                get => entryType;
                set => entryType = value;
            }

            public string CatalogPath
            {
                get => catalogPath;
                set => catalogPath = value;
            }

            public List<ReleaseFile> Files
            {
                get => files;
                set => files = value;
            }
        }

        [Serializable]
        private sealed class ReleaseFile
        {
            [SerializeField]
            private string path;

            [SerializeField]
            private long size;

            [SerializeField]
            private string sha256;

            [SerializeField]
            private string kind;

            public string Path
            {
                get => path;
                set => path = value;
            }

            public long Size
            {
                get => size;
                set => size = value;
            }

            public string Sha256
            {
                get => sha256;
                set => sha256 = value;
            }

            public string Kind
            {
                get => kind;
                set => kind = value;
            }
        }

        [Serializable]
        private sealed class Frozen
        {
            [SerializeField]
            private string unityVersion;

            [SerializeField]
            private string configuration;

            [SerializeField]
            private string aotInputs;

            [SerializeField]
            private string postStrip;

            [SerializeField]
            private string playerExecutable;

            [SerializeField]
            private string playerFiles;

            [SerializeField]
            private string addressablesState;

            [SerializeField]
            private string metadata;

            [SerializeField]
            private string addressablesSettings;

            [SerializeField]
            private long firstVersion;

            public string UnityVersion
            {
                get => unityVersion;
                set => unityVersion = value;
            }

            public string Configuration
            {
                get => configuration;
                set => configuration = value;
            }

            public string AotInputs
            {
                get => aotInputs;
                set => aotInputs = value;
            }

            public string PostStrip
            {
                get => postStrip;
                set => postStrip = value;
            }

            public string PlayerExecutable
            {
                get => playerExecutable;
                set => playerExecutable = value;
            }

            public string PlayerFiles
            {
                get => playerFiles;
                set => playerFiles = value;
            }

            public string AddressablesState
            {
                get => addressablesState;
                set => addressablesState = value;
            }

            public string Metadata
            {
                get => metadata;
                set => metadata = value;
            }

            public string AddressablesSettings
            {
                get => addressablesSettings;
                set => addressablesSettings = value;
            }

            public long FirstVersion
            {
                get => firstVersion;
                set => firstVersion = value;
            }
        }
    }
}
