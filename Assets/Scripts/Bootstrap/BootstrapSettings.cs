using System;
using UnityEngine;

namespace CognitiveShot.Bootstrap
{
    [Serializable]
    public sealed class BootstrapSettings
    {
        // Keep serialized names stable; public properties follow the naming convention.
        [SerializeField]
        private string packageBaseline = "macos-v1";

        [SerializeField]
        private string platform = "macos";

        [SerializeField]
        private string manifestUrl = "http://127.0.0.1:8000/macos/version.json";

        [SerializeField]
        private int timeoutSeconds = 5;

        [SerializeField]
        private bool checkUpdatesAfterReady = true;

        [SerializeField]
        private bool allowLocalHttp = true;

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

        public string ManifestUrl
        {
            get => manifestUrl;
            set => manifestUrl = value;
        }

        public int TimeoutSeconds
        {
            get => timeoutSeconds;
            set => timeoutSeconds = value;
        }

        public bool CheckUpdatesAfterReady
        {
            get => checkUpdatesAfterReady;
            set => checkUpdatesAfterReady = value;
        }

        public bool AllowLocalHttp
        {
            get => allowLocalHttp;
            set => allowLocalHttp = value;
        }
    }
}
