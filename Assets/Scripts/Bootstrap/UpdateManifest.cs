using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace CognitiveShot.Bootstrap
{
    [Serializable]
    public sealed class UpdateFile
    {
        // Serialized names retain compatibility with existing JSON files.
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
    public sealed class UpdateManifest
    {
        [SerializeField]
        private int schemaVersion = 1;

        [SerializeField]
        private string packageBaseline;

        [SerializeField]
        private string platform = "macos";

        [SerializeField]
        private long contentVersion;

        [SerializeField]
        private string entryType = "HotUpdate.GameEntry";

        [SerializeField]
        private string catalogPath;

        [SerializeField]
        private List<UpdateFile> files = new List<UpdateFile>();

        public const string AssemblyPath = "dll/HotUpdateAssembly.dll.bytes";

        public const string ContentRootToken = "{CognitiveShotContentRoot}";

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

        public List<UpdateFile> Files
        {
            get => files;
            set => files = value;
        }

        public void Validate(string baseline, string targetPlatform)
        {
            if (SchemaVersion != 1 || PackageBaseline != baseline || Platform != targetPlatform || ContentVersion <= 0)
            {
                throw new InvalidDataException("Incompatible update schema, package baseline, platform or version.");
            }

            if (EntryType != "HotUpdate.GameEntry" || Files == null || Files.Count == 0 || Files.Count > 10000)
            {
                throw new InvalidDataException("Missing or invalid update entry/files.");
            }

            GetSafePath(Path.GetTempPath(), CatalogPath);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasAssembly = false;
            bool hasCatalog = false;
            foreach (var file in Files)
            {
                if (file == null)
                {
                    throw new InvalidDataException("Null update file.");
                }

                GetSafePath(Path.GetTempPath(), file.Path);
                if (!paths.Add(file.Path) || file.Path.Equals("version.json", StringComparison.OrdinalIgnoreCase) || file.Size < 0 || !IsHash(file.Sha256))
                {
                    throw new InvalidDataException("Invalid or duplicate update file: " + file.Path);
                }

                if (file.Kind != "dll" && file.Kind != "metadata" && file.Kind != "catalog" && file.Kind != "bundle")
                {
                    throw new InvalidDataException("Unknown file kind: " + file.Kind);
                }

                if (file.Kind == "dll" && file.Path != AssemblyPath)
                {
                    throw new InvalidDataException("Only one hot-update assembly is supported.");
                }

                if (file.Kind == "metadata" && (!file.Path.StartsWith("metadata/", StringComparison.Ordinal) || !file.Path.EndsWith(".dll.bytes", StringComparison.Ordinal)))
                {
                    throw new InvalidDataException("Invalid AOT metadata path.");
                }

                hasAssembly |= file.Path == AssemblyPath && file.Kind == "dll";
                hasCatalog |= file.Path == CatalogPath && file.Kind == "catalog";
            }

            if (!hasAssembly || !hasCatalog)
            {
                throw new InvalidDataException("Release requires its business assembly and catalog.");
            }
        }

        public static bool IsHash(string value)
        {
            if (value == null || value.Length != 64)
            {
                return false;
            }

            foreach (char c in value)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                {
                    return false;
                }
            }

            return true;
        }

        public static string GetSafePath(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.IndexOfAny(new[] { '\\', ':', '%', '?', '#', '\0' }) >= 0)
            {
                throw new InvalidDataException("Unsafe update path: " + relative);
            }

            foreach (string part in relative.Split('/'))
            {
                if (part == "." || part == ".." || string.IsNullOrWhiteSpace(part))
                {
                    throw new InvalidDataException("Unsafe update path: " + relative);
                }
            }

            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(fullRoot, relative));
            if (!full.StartsWith(fullRoot, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Update path escapes release directory.");
            }

            string current = full.TrimEnd(Path.DirectorySeparatorChar);
            while (current.Length >= fullRoot.Length)
            {
                if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException("Symbolic links are not valid update files.");
                }

                current = Path.GetDirectoryName(current);
            }

            return full;
        }

        public static string ComputeBytesHash(byte[] bytes)
        {
            using (SHA256 hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        public static string ComputeFileHash(string path)
        {
            using (SHA256 hash = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        public static void VerifyFile(string root, UpdateFile file)
        {
            string path = GetSafePath(root, file.Path);
            if (!File.Exists(path) || new FileInfo(path).Length != file.Size || !string.Equals(ComputeFileHash(path), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Update file failed integrity verification: " + file.Path);
            }
        }

        public static UpdateManifest ReadVerified(string root, string baseline, string platform)
        {
            UpdateManifest manifest = JsonUtility.FromJson<UpdateManifest>(File.ReadAllText(GetSafePath(root, "version.json")));
            if (manifest == null)
            {
                throw new InvalidDataException("Empty release manifest.");
            }

            manifest.Validate(baseline, platform);
            foreach (var file in manifest.Files)
            {
                VerifyFile(root, file);
            }

            return manifest;
        }
    }
}
