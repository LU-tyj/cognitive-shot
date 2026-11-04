using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace CognitiveShot.Bootstrap
{
    public sealed class UpdateService
    {
        private readonly BootstrapSettings _settings;

        private readonly PatchStore _store;

        private readonly string _downloadRoot;

        private bool _isBusy;

        public UpdateService(BootstrapSettings settings, PatchStore store, string cacheRoot)
        {
            _settings = settings;
            _store = store;
            _downloadRoot = cacheRoot;
        }

        public async Task<UpdateManifest> CheckAsync(long runningVersion, CancellationToken cancellation, bool isExplicitRetry = false)
        {
            byte[] raw = await FetchAsync(new Uri(_settings.ManifestUrl), cancellation);
            UpdateManifest manifest = JsonUtility.FromJson<UpdateManifest>(System.Text.Encoding.UTF8.GetString(raw));
            if (manifest == null)
            {
                throw new InvalidDataException("Empty server manifest.");
            }

            manifest.Validate(_settings.PackageBaseline, _settings.Platform);
            string hash = UpdateManifest.ComputeBytesHash(raw);
            if (manifest.ContentVersion <= runningVersion || (!isExplicitRetry && _store.IsRejected(manifest.ContentVersion, hash)))
            {
                return null;
            }

            return manifest;
        }

        public async Task<SelectedRelease> DownloadAsync(long runningVersion, Action<float> progress, CancellationToken cancellation, bool isExplicitRetry = false)
        {
            if (_isBusy)
            {
                throw new InvalidOperationException("An update download is already running.");
            }

            _isBusy = true;
            string staging = Path.Combine(_downloadRoot, "download-" + Guid.NewGuid().ToString("N"));
            try
            {
                byte[] raw = await FetchAsync(new Uri(_settings.ManifestUrl), cancellation);
                UpdateManifest manifest = JsonUtility.FromJson<UpdateManifest>(System.Text.Encoding.UTF8.GetString(raw));
                if (manifest == null)
                {
                    throw new InvalidDataException("Empty server manifest.");
                }

                manifest.Validate(_settings.PackageBaseline, _settings.Platform);
                string hash = UpdateManifest.ComputeBytesHash(raw);
                if (manifest.ContentVersion <= runningVersion || (!isExplicitRetry && _store.IsRejected(manifest.ContentVersion, hash)))
                {
                    return null;
                }

                Directory.CreateDirectory(staging);
                var manifestUri = new Uri(_settings.ManifestUrl);
                var releaseUri = new Uri(manifestUri, "releases/" + manifest.ContentVersion + "/");
                for (int i = 0; i < manifest.Files.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    UpdateFile file = manifest.Files[i];
                    string target = UpdateManifest.GetSafePath(staging, file.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    await FetchFileAsync(new Uri(releaseUri, file.Path), target, cancellation);
                    await Task.Run(() => UpdateManifest.VerifyFile(staging, file), cancellation);
                    progress?.Invoke((i + 1f) / manifest.Files.Count);
                }

                File.WriteAllBytes(Path.Combine(staging, "version.json"), raw);
                cancellation.ThrowIfCancellationRequested();
                return await Task.Run(() => _store.Stage(staging, isExplicitRetry), cancellation);
            }
            finally
            {
                _isBusy = false;
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
        }

        private void ValidateUri(Uri uri)
        {
            if (uri.Scheme == "https")
            {
                return;
            }

            if (uri.Scheme == "http" && _settings.AllowLocalHttp && uri.IsLoopback)
            {
                return;
            }

            throw new InvalidOperationException("Updates require HTTPS or explicitly enabled loopback HTTP.");
        }

        private async Task<byte[]> FetchAsync(Uri uri, CancellationToken cancellation)
        {
            ValidateUri(uri);
            using (UnityWebRequest request = UnityWebRequest.Get(uri))
            {
                await SendAsync(request, cancellation);
                return request.downloadHandler.data;
            }
        }

        private async Task FetchFileAsync(Uri uri, string path, CancellationToken cancellation)
        {
            ValidateUri(uri);
            using (var request = new UnityWebRequest(uri.AbsoluteUri, "GET"))
            {
                request.downloadHandler = new DownloadHandlerFile(path)
                {
                    removeFileOnAbort = true
                };
                await SendAsync(request, cancellation);
            }
        }

        private async Task SendAsync(UnityWebRequest request, CancellationToken cancellation)
        {
            request.timeout = Math.Max(1, _settings.TimeoutSeconds);
            request.redirectLimit = 0;
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            try
            {
                while (!operation.isDone)
                {
                    cancellation.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
            }
            catch
            {
                request.Abort();
                throw;
            }

            cancellation.ThrowIfCancellationRequested();
            if (request.result != UnityWebRequest.Result.Success)
            {
                throw new IOException("Update request failed: " + request.error);
            }
        }
    }
}
