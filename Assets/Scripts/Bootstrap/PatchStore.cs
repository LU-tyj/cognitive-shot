using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CognitiveShot.Bootstrap
{
    public sealed class SelectedRelease
    {
        public string Root { get; }

        public UpdateManifest Manifest { get; }

        public string ManifestHash { get; }

        public SelectedRelease(string root, UpdateManifest manifest, string hash)
        {
            Root = root;
            Manifest = manifest;
            ManifestHash = hash;
        }
    }

    public sealed class PatchStore
    {
        private readonly string _cacheRoot;

        private readonly string _builtinRoot;

        private readonly string _baseline;

        private readonly string _platform;

        private readonly string _statePath;

        private StoreState _state;

        public PatchStore(string cacheRoot, string builtinRoot, string baseline, string platform)
        {
            _cacheRoot = Path.GetFullPath(cacheRoot);
            _builtinRoot = Path.GetFullPath(builtinRoot);
            _baseline = baseline;
            _platform = platform;
            Directory.CreateDirectory(_cacheRoot);
            _statePath = Path.Combine(_cacheRoot, "state.json");
            _state = ReadState(_statePath) ?? ReadState(_statePath + ".bak") ?? new StoreState();
            if (_state.Rejected == null)
            {
                _state.Rejected = new List<ReleasePointer>();
            }

            bool removedBuiltinRejection = _state.Rejected.RemoveAll(pointer => pointer != null && pointer.Root == _builtinRoot) > 0;
            if (_state.Booting != null)
            {
                AddRejected(_state.Booting);
                if (IsSameRelease(_state.Pending, _state.Booting))
                {
                    _state.Pending = null;
                }

                _state.Booting = null;
                Save();
            }
            else if (removedBuiltinRejection)
            {
                Save();
            }
        }

        public bool IsRejected(long version, string hash) => _state.Rejected.Exists(pointer => pointer.Version == version && pointer.Hash == hash);

        public SelectedRelease Select()
        {
            var choices = new List<SelectedRelease>();
            foreach (ReleasePointer pointer in new[] { _state.Pending, _state.Confirmed, _state.Previous })
            {
                SelectedRelease release = TryRead(pointer);
                if (release != null)
                {
                    choices.Add(release);
                }
            }

            try
            {
                UpdateManifest manifest = UpdateManifest.ReadVerified(_builtinRoot, _baseline, _platform);
                var release = new SelectedRelease(_builtinRoot, manifest, UpdateManifest.ComputeFileHash(Path.Combine(_builtinRoot, "version.json")));
                // The verified immutable installation is the recovery floor. An interrupted
                // first launch must not blacklist the only version capable of reaching updates.
                choices.Add(release);
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException)
            {
            }

            if (choices.Count == 0)
            {
                throw new InvalidDataException("No complete compatible release is available. Restore the application or retry a valid release.");
            }

            choices.Sort((first, second) => second.Manifest.ContentVersion.CompareTo(first.Manifest.ContentVersion));
            return choices[0];
        }

        public SelectedRelease Stage(string completeSource, bool isExplicitRetry = false)
        {
            UpdateManifest manifest = UpdateManifest.ReadVerified(completeSource, _baseline, _platform);
            string hash = UpdateManifest.ComputeFileHash(Path.Combine(completeSource, "version.json"));
            if (IsRejected(manifest.ContentVersion, hash) && !isExplicitRetry)
            {
                throw new InvalidDataException("This exact release previously failed to start.");
            }

            SelectedRelease current = null;
            try
            {
                current = Select();
            }
            catch (InvalidDataException)
            {
            }

            if (!isExplicitRetry && current != null && manifest.ContentVersion <= current.Manifest.ContentVersion)
            {
                throw new InvalidDataException("Update does not advance the current content version.");
            }

            string destination = Path.Combine(_cacheRoot, "releases", manifest.ContentVersion + "-" + hash);
            if (Directory.Exists(destination))
            {
                try
                {
                    UpdateManifest.ReadVerified(destination, _baseline, _platform);
                    if (UpdateManifest.ComputeFileHash(Path.Combine(destination, "version.json")) != hash)
                    {
                        throw new InvalidDataException("Existing cached release has a different identity.");
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException)
                {
                    // Preserve damaged content for diagnostics; install a complete replacement before updating pointers.
                    Directory.Move(destination, destination + ".corrupt-" + Guid.NewGuid().ToString("N"));
                }
            }

            if (!Directory.Exists(destination))
            {
                string staging = Path.Combine(_cacheRoot, "staging-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(staging);
                    foreach (var file in manifest.Files)
                    {
                        string target = UpdateManifest.GetSafePath(staging, file.Path);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        File.Copy(UpdateManifest.GetSafePath(completeSource, file.Path), target);
                    }

                    File.Copy(Path.Combine(completeSource, "version.json"), Path.Combine(staging, "version.json"));
                    UpdateManifest.ReadVerified(staging, _baseline, _platform);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    Directory.Move(staging, destination);
                }
                finally
                {
                    if (Directory.Exists(staging))
                    {
                        Directory.Delete(staging, true);
                    }
                }
            }

            UpdateManifest verified = UpdateManifest.ReadVerified(destination, _baseline, _platform);
            if (UpdateManifest.ComputeFileHash(Path.Combine(destination, "version.json")) != hash)
            {
                throw new InvalidDataException("Existing release identity mismatch.");
            }

            if (isExplicitRetry)
            {
                _state.Rejected.RemoveAll(pointer => pointer.Version == manifest.ContentVersion && pointer.Hash == hash);
            }

            var release = new SelectedRelease(destination, verified, hash);
            _state.Pending = CreatePointer(release);
            Save();
            return release;
        }

        public void BeginBoot(SelectedRelease release)
        {
            _state.Booting = CreatePointer(release);
            Save();
        }

        public void Confirm(SelectedRelease release)
        {
            ReleasePointer pointer = CreatePointer(release);
            if (!IsSameRelease(_state.Confirmed, pointer))
            {
                _state.Previous = _state.Confirmed;
            }

            _state.Confirmed = pointer;
            if (IsSameRelease(_state.Pending, pointer))
            {
                _state.Pending = null;
            }

            _state.Booting = null;
            Save();
        }

        public void Reject(SelectedRelease release)
        {
            ReleasePointer pointer = CreatePointer(release);
            AddRejected(pointer);
            if (IsSameRelease(_state.Pending, pointer))
            {
                _state.Pending = null;
            }

            _state.Booting = null;
            Save();
        }

        public static void AtomicWrite(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(true);
            }

            if (File.Exists(path))
            {
                File.Replace(temp, path, path + ".bak");
            }
            else
            {
                File.Move(temp, path);
            }
        }

        private static StoreState ReadState(string path)
        {
            try
            {
                return File.Exists(path) ? JsonUtility.FromJson<StoreState>(File.ReadAllText(path)) : null;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException)
            {
                return null;
            }
        }

        private SelectedRelease TryRead(ReleasePointer pointer)
        {
            if (pointer == null || IsRejected(pointer.Version, pointer.Hash))
            {
                return null;
            }

            try
            {
                string root = Path.GetFullPath(pointer.Root);
                if (root != _builtinRoot && !root.StartsWith(_cacheRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    return null;
                }

                UpdateManifest manifest = UpdateManifest.ReadVerified(root, _baseline, _platform);
                string hash = UpdateManifest.ComputeFileHash(Path.Combine(root, "version.json"));
                return manifest.ContentVersion == pointer.Version && hash == pointer.Hash ? new SelectedRelease(root, manifest, hash) : null;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException)
            {
                return null;
            }
        }

        private void AddRejected(ReleasePointer pointer)
        {
            if (pointer.Root == _builtinRoot)
            {
                return;
            }

            if (!IsRejected(pointer.Version, pointer.Hash))
            {
                _state.Rejected.Add(pointer);
            }
        }

        private static bool IsSameRelease(ReleasePointer first, ReleasePointer second) =>
            first != null && second != null && first.Version == second.Version && first.Hash == second.Hash;

        private static ReleasePointer CreatePointer(SelectedRelease release) => new ReleasePointer
        {
            Root = release.Root,
            Version = release.Manifest.ContentVersion,
            Hash = release.ManifestHash
        };

        private void Save() => AtomicWrite(_statePath, JsonUtility.ToJson(_state, true));

        [Serializable]
        public sealed class ReleasePointer
        {
            // Serialized names retain compatibility with existing JSON files.
            [SerializeField]
            private string root;

            [SerializeField]
            private long version;

            [SerializeField]
            private string hash;

            public string Root
            {
                get => root;
                set => root = value;
            }

            public long Version
            {
                get => version;
                set => version = value;
            }

            public string Hash
            {
                get => hash;
                set => hash = value;
            }
        }

        [Serializable]
        public sealed class StoreState
        {
            [SerializeField]
            private ReleasePointer pending;

            [SerializeField]
            private ReleasePointer confirmed;

            [SerializeField]
            private ReleasePointer previous;

            [SerializeField]
            private ReleasePointer booting;

            [SerializeField]
            private List<ReleasePointer> rejected = new List<ReleasePointer>();

            public ReleasePointer Pending
            {
                get => pending;
                set => pending = value;
            }

            public ReleasePointer Confirmed
            {
                get => confirmed;
                set => confirmed = value;
            }

            public ReleasePointer Previous
            {
                get => previous;
                set => previous = value;
            }

            public ReleasePointer Booting
            {
                get => booting;
                set => booting = value;
            }

            public List<ReleasePointer> Rejected
            {
                get => rejected;
                set => rejected = value;
            }
        }
    }
}
