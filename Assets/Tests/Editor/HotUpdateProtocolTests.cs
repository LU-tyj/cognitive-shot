using System;
using System.IO;
using System.Collections.Generic;
using CognitiveShot.Bootstrap;
using NUnit.Framework;
using UnityEngine;

public class HotUpdateProtocolTests
{
    private string _root;

    [SetUp]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "patch-test-" + Guid.NewGuid());
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void Cleanup()
    {
        Directory.Delete(_root, true);
    }

    [TestCase("../outside")]
    [TestCase("/absolute")]
    [TestCase("a/../../outside")]
    [TestCase("a\\outside")]
    [TestCase("a/%2e%2e/b")]
    public void RejectsUnsafePaths(string path)
    {
        Assert.Throws<InvalidDataException>(() => UpdateManifest.GetSafePath(_root, path));
    }

    [Test]
    public void RejectsWrongBaseline()
    {
        UpdateManifest manifest = CreateManifest(1);
        Assert.Throws<InvalidDataException>(() => manifest.Validate("other", "macos"));
    }

    [Test]
    public void RejectsWrongPlatform()
    {
        UpdateManifest manifest = CreateManifest(1);
        Assert.Throws<InvalidDataException>(() => manifest.Validate("macos-v1", "android"));
    }

    [Test]
    public void RejectsAlteredContent()
    {
        string directory = CreateRelease("builtin", 1);
        File.WriteAllText(Path.Combine(directory, "content/catalog.json"), "tamper");
        Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadVerified(directory, "macos-v1", "macos"));
    }

    [Test]
    public void CandidateFailureRecoversConfirmedAndExcludesSameManifest()
    {
        string builtin = CreateRelease("builtin", 1);
        string cache = Path.Combine(_root, "cache");
        var store = new PatchStore(cache, builtin, "macos-v1", "macos");
        SelectedRelease original = store.Select();
        store.BeginBoot(original);
        store.Confirm(original);
        string source = CreateRelease("v2", 2);
        SelectedRelease candidate = store.Stage(source);
        Assert.AreEqual(2, store.Select().Manifest.ContentVersion);
        store.BeginBoot(candidate);
        store = new PatchStore(cache, builtin, "macos-v1", "macos");
        Assert.AreEqual(1, store.Select().Manifest.ContentVersion);
        Assert.IsTrue(store.IsRejected(candidate.Manifest.ContentVersion, candidate.ManifestHash));
        Assert.Throws<InvalidDataException>(() => store.Stage(source));
    }

    [Test]
    public void StageDoesNotChangeAlreadySelectedRelease()
    {
        var store = new PatchStore(Path.Combine(_root, "cache"), CreateRelease("builtin", 1), "macos-v1", "macos");
        SelectedRelease selected = store.Select();
        store.Stage(CreateRelease("v2", 2));
        Assert.AreEqual(1, selected.Manifest.ContentVersion);
    }

    [Test]
    public void CorruptCandidateFallsBackToVerifiedBuiltin()
    {
        var store = new PatchStore(Path.Combine(_root, "cache"), CreateRelease("builtin", 1), "macos-v1", "macos");
        SelectedRelease candidate = store.Stage(CreateRelease("v2", 2));
        File.WriteAllText(Path.Combine(candidate.Root, "dll/HotUpdateAssembly.dll.bytes"), "corrupt");
        Assert.AreEqual(1, store.Select().Manifest.ContentVersion);
    }

    [Test]
    public void RejectsDuplicateManifestPaths()
    {
        UpdateManifest manifest = CreateManifest(1);
        manifest.Files.Add(manifest.Files[0]);
        Assert.Throws<InvalidDataException>(() => manifest.Validate("macos-v1", "macos"));
    }

    [Test]
    public void RepairsIncompleteCachedReleaseBeforeMarkingPending()
    {
        var store = new PatchStore(Path.Combine(_root, "cache"), CreateRelease("builtin", 1), "macos-v1", "macos");
        string source = CreateRelease("v2", 2);
        SelectedRelease staged = store.Stage(source);
        File.Delete(Path.Combine(staged.Root, "content/catalog.json"));
        SelectedRelease repaired = store.Stage(source);
        Assert.AreEqual(2, store.Select().Manifest.ContentVersion);
        Assert.IsTrue(File.Exists(Path.Combine(repaired.Root, "content/catalog.json")));
    }

    [Test]
    public void ExplicitRetryCanReenableTheSameRejectedRelease()
    {
        string builtin = CreateRelease("builtin", 1);
        string cache = Path.Combine(_root, "cache");
        string source = CreateRelease("v2", 2);
        var store = new PatchStore(cache, builtin, "macos-v1", "macos");
        SelectedRelease failed = store.Stage(source);
        store.Reject(failed);
        store.Stage(source, true);
        Assert.AreEqual(2, store.Select().Manifest.ContentVersion);
        Assert.IsTrue(!store.IsRejected(failed.Manifest.ContentVersion, failed.ManifestHash));
    }

    [Test]
    public void FailedConfirmedReleaseRetainsPreviousConfirmedFallback()
    {
        var store = new PatchStore(Path.Combine(_root, "cache"), CreateRelease("builtin", 1), "macos-v1", "macos");
        SelectedRelease v1 = store.Select();
        store.BeginBoot(v1);
        store.Confirm(v1);
        SelectedRelease v2 = store.Stage(CreateRelease("v2", 2));
        store.BeginBoot(v2);
        store.Confirm(v2);
        SelectedRelease v3 = store.Stage(CreateRelease("v3", 3));
        store.BeginBoot(v3);
        store.Confirm(v3);
        store.Reject(v3);
        Assert.AreEqual(2, store.Select().Manifest.ContentVersion);
    }

    [Test]
    public void InterruptedFirstBuiltinBootCanRestartAndReachUpdates()
    {
        string builtin = CreateRelease("builtin", 1);
        string cache = Path.Combine(_root, "cache");
        var store = new PatchStore(cache, builtin, "macos-v1", "macos");
        SelectedRelease initial = store.Select();
        store.BeginBoot(initial);
        store = new PatchStore(cache, builtin, "macos-v1", "macos");
        Assert.AreEqual(1, store.Select().Manifest.ContentVersion);
        Assert.IsTrue(!store.IsRejected(initial.Manifest.ContentVersion, initial.ManifestHash));
        store.Stage(CreateRelease("v2", 2));
        Assert.AreEqual(2, store.Select().Manifest.ContentVersion);
    }

    [Test]
    public void ExplicitBuiltinFailureStillKeepsVerifiedBuiltinFallback()
    {
        string builtin = CreateRelease("builtin", 1);
        string cache = Path.Combine(_root, "cache");
        var store = new PatchStore(cache, builtin, "macos-v1", "macos");
        SelectedRelease initial = store.Select();
        store.Reject(initial);
        store = new PatchStore(cache, builtin, "macos-v1", "macos");
        Assert.AreEqual(1, store.Select().Manifest.ContentVersion);
        Assert.IsTrue(!store.IsRejected(initial.Manifest.ContentVersion, initial.ManifestHash));
    }

    [Test]
    public void RejectionMatchesBothVersionAndManifestHash()
    {
        var store = new PatchStore(Path.Combine(_root, "cache"), CreateRelease("builtin", 1), "macos-v1", "macos");
        string source = CreateRelease("v2", 2);
        SelectedRelease failed = store.Stage(source);
        store.Reject(failed);
        Assert.IsTrue(store.IsRejected(2, failed.ManifestHash));
        Assert.IsTrue(!store.IsRejected(3, failed.ManifestHash));
        string changed = CreateRelease("fixed-v2", 2);
        // New raw manifest content is a distinct release identity, even when all files are unchanged.
        File.AppendAllText(Path.Combine(changed, "version.json"), "\n");
        SelectedRelease fixedRelease = store.Stage(changed);
        Assert.IsTrue(fixedRelease.ManifestHash != failed.ManifestHash);
        Assert.AreEqual(2, store.Select().Manifest.ContentVersion);
    }

    [Test]
    public void RecoveryFloorStillRefusesCorruptBuiltinFiles()
    {
        string builtin = CreateRelease("builtin", 1);
        string cache = Path.Combine(_root, "cache");
        var store = new PatchStore(cache, builtin, "macos-v1", "macos");
        store.BeginBoot(store.Select());
        File.Delete(Path.Combine(builtin, "content/catalog.json"));
        store = new PatchStore(cache, builtin, "macos-v1", "macos");
        Assert.Throws<InvalidDataException>(() => store.Select());
    }

    [Test]
    public void ManifestPropertiesRetainExistingJsonFieldNames()
    {
        UpdateManifest manifest = CreateManifest(7);
        string json = JsonUtility.ToJson(manifest);

        StringAssert.Contains("\"contentVersion\":7", json);
        StringAssert.Contains("\"files\":", json);
        StringAssert.Contains("\"path\":", json);
        StringAssert.DoesNotContain("\"ContentVersion\":", json);

        UpdateManifest restored = JsonUtility.FromJson<UpdateManifest>(json);
        restored.Validate("macos-v1", "macos");
        Assert.AreEqual(7, restored.ContentVersion);
        Assert.AreEqual(UpdateManifest.AssemblyPath, restored.Files[0].Path);
    }

    [Test]
    public void StorePropertiesReadExistingJsonFieldNames()
    {
        const string json = "{\"pending\":{\"root\":\"cache/release\",\"version\":7,\"hash\":\"identity\"},\"rejected\":[]}";
        PatchStore.StoreState state = JsonUtility.FromJson<PatchStore.StoreState>(json);

        Assert.AreEqual("cache/release", state.Pending.Root);
        Assert.AreEqual(7, state.Pending.Version);
        Assert.AreEqual("identity", state.Pending.Hash);
        Assert.IsNotNull(state.Rejected);
        StringAssert.Contains("\"pending\":", JsonUtility.ToJson(state));
    }

    [Test]
    public void SettingsReadExistingSerializedFieldNames()
    {
        const string json = "{\"packageBaseline\":\"test-baseline\",\"platform\":\"test-platform\",\"manifestUrl\":\"https://example.com/version.json\",\"timeoutSeconds\":17,\"checkUpdatesAfterReady\":false,\"allowLocalHttp\":false}";
        BootstrapSettings settings = JsonUtility.FromJson<BootstrapSettings>(json);

        Assert.AreEqual("test-baseline", settings.PackageBaseline);
        Assert.AreEqual("test-platform", settings.Platform);
        Assert.AreEqual("https://example.com/version.json", settings.ManifestUrl);
        Assert.AreEqual(17, settings.TimeoutSeconds);
        Assert.IsFalse(settings.CheckUpdatesAfterReady);
        Assert.IsFalse(settings.AllowLocalHttp);
    }

    private UpdateManifest CreateManifest(long version) => new UpdateManifest
    {
        PackageBaseline = "macos-v1",
        Platform = "macos",
        ContentVersion = version,
        EntryType = "HotUpdate.GameEntry",
        CatalogPath = "content/catalog.json",
        Files = new List<UpdateFile>
        {
            new UpdateFile
            {
                Path = "dll/HotUpdateAssembly.dll.bytes",
                Size = 3,
                Sha256 = UpdateManifest.ComputeBytesHash(new byte[] { 1, 2, 3 }),
                Kind = "dll"
            },
            new UpdateFile
            {
                Path = "content/catalog.json",
                Size = 2,
                Sha256 = UpdateManifest.ComputeBytesHash(System.Text.Encoding.UTF8.GetBytes("{}")),
                Kind = "catalog"
            }
        }
    };

    private string CreateRelease(string name, long version)
    {
        string directory = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(directory, "dll"));
        Directory.CreateDirectory(Path.Combine(directory, "content"));
        File.WriteAllBytes(Path.Combine(directory, "dll/HotUpdateAssembly.dll.bytes"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(directory, "content/catalog.json"), "{}");
        File.WriteAllText(Path.Combine(directory, "version.json"), JsonUtility.ToJson(CreateManifest(version)));
        return directory;
    }
}
