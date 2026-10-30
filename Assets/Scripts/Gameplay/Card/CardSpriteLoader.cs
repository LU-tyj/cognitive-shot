using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

namespace Gameplay.Card
{
    /// <summary>One image binding owns one Addressables handle, including while a load is pending.</summary>
    public sealed class CardSpriteLoader
    {
        private AsyncOperationHandle<Sprite> _handle;
        private Image _image;
        private int _version;

        public void Bind(Image image, AssetReferenceSprite reference)
        {
            Release();
            _image = image;
            if (_image == null) return;
            _image.sprite = null;
            _image.enabled = false;
            if (reference == null || !reference.RuntimeKeyIsValid()) return;

            int version = _version;
            // Load through Addressables: one shared AssetReference can be used by several views concurrently.
            _handle = Addressables.LoadAssetAsync<Sprite>(reference.RuntimeKey);
            _handle.Completed += operation =>
            {
                if (version != _version || _image == null) return;
                if (operation.Status != AsyncOperationStatus.Succeeded)
                {
                    Debug.LogWarning($"[CardSpriteLoader] Failed to load '{reference.RuntimeKey}': {operation.OperationException}");
                    return;
                }
                _image.sprite = operation.Result;
                _image.enabled = operation.Result != null;
            };
        }

        public void Release()
        {
            ++_version;
            if (_image != null)
            {
                _image.sprite = null;
                _image.enabled = false;
            }
            _image = null;
            if (_handle.IsValid()) Addressables.Release(_handle);
            _handle = default;
        }
    }
}
