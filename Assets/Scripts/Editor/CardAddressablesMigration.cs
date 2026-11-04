using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Data.Card;
using Gameplay.Card;
using Gameplay.Card.CardUIShowPanel;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.AddressableAssets;

/// <summary>Migrates legacy serialized sprite pointers using AssetDatabase, preserving sub-sprite identity.</summary>
[InitializeOnLoad]
public static class CardAddressablesMigration
{
    static CardAddressablesMigration()
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode &&
                Directory.GetFiles("Assets/Data/Cards", "*.asset").Any(p => Regex.IsMatch(File.ReadAllText(p), @"_cardIcon: \{fileID:")))
                Migrate();
        };
    }

    [MenuItem("Tools/Cognitive Shot/Migrate Card Addressables")]
    public static void Migrate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode before migrating cards.");
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) throw new InvalidOperationException("Addressables settings are missing.");
        var group = settings.FindGroup("Data") ?? settings.DefaultGroup;
        settings.AddLabel(CardDataBase.Label);
        foreach (var path in Directory.GetFiles("Assets/Data/Cards", "*.asset"))
        {
            string raw = File.ReadAllText(path);
            var card = AssetDatabase.LoadAssetAtPath<CardDataSo>(path);
            if (card == null) continue;
            MigrateSprite(card, raw, "_cardIcon", settings, group);
            MigrateSprite(card, raw, "_cardBack", settings, group);
            var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group);
            entry.SetLabel(CardDataBase.Label, true);
            EditorUtility.SetDirty(card);
        }
        ClearPrefabArt("Assets/Prefabs/Card.prefab", typeof(CardView));
        ClearPrefabArt("Assets/Prefabs/UI/CardUI.prefab", typeof(CardUIView));
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log("[CardAddressablesMigration] Card references, labels and prefabs migrated.");
    }

    private static void MigrateSprite(CardDataSo card, string raw, string field,
        AddressableAssetSettings settings, UnityEditor.AddressableAssets.Settings.AddressableAssetGroup group)
    {
        var match = Regex.Match(raw, Regex.Escape(field) + @": \{fileID: (-?\d+), guid: ([a-f0-9]+), type: \d+\}");
        AssetReferenceSprite reference;
        if (match.Success)
        {
            string guid = match.Groups[2].Value;
            long fileId = long.Parse(match.Groups[1].Value);
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var sprite = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().FirstOrDefault(s =>
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s, out string _, out long id) && id == fileId);
            if (sprite == null) throw new InvalidOperationException($"Cannot resolve legacy sprite {guid}:{fileId}.");
            reference = new AssetReferenceSprite(guid);
            if (!reference.SetEditorAsset(sprite)) throw new InvalidOperationException($"Cannot assign {sprite.name}.");
            // AssetReferenceSprite uses the sprite name for a sliced texture's sub-asset key.
            if (AssetDatabase.IsSubAsset(sprite)) reference.SetEditorSubObject(sprite);
            typeof(CardDataSo).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(card, reference);
        }
        else reference = field == "_cardIcon" ? card.CardIcon : card.CardBack;
        if (reference == null || !reference.RuntimeKeyIsValid()) return;

        string assetPath = AssetDatabase.GUIDToAssetPath(reference.AssetGUID);
        if (assetPath.Contains("/Resources/"))
        {
            if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
            var destination = "Assets/Art/" + Path.GetFileName(assetPath);
            string error = AssetDatabase.MoveAsset(assetPath, destination);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        }
        settings.CreateOrMoveEntry(reference.AssetGUID, group);
    }

    private static void ClearPrefabArt(string path, Type viewType)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var view = root.GetComponentInChildren(viewType, true);
            if (view == null) throw new InvalidOperationException($"{path} has no {viewType.Name}.");
            var serialized = new SerializedObject(view);
            var image = serialized.FindProperty("_artImage").objectReferenceValue as UnityEngine.UI.Image;
            if (image != null)
            {
                image.sprite = null;
                image.enabled = false;
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
