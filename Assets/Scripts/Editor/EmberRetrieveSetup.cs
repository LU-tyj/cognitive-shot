using Gameplay.Battle;
using Gameplay.Card.CardUIShowPanel;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>在当前战斗场景添加并接线余烬按钮；不自动改动场景，不重复创建。</summary>
public static class EmberRetrieveSetup
{
    [MenuItem("Tools/Cognitive Shot/Setup Ember Retrieval")]
    public static void Setup()
    {
        var existing = Object.FindFirstObjectByType<EmberRetrieveController>();
        if (existing != null)
        {
            var existingRect = existing.GetComponent<RectTransform>();
            Undo.RecordObject(existingRect, "Position Ember Retrieval");
            existingRect.anchoredPosition = new Vector2(-40f, 340f);
            EditorSceneManager.MarkSceneDirty(existing.gameObject.scene);
            Selection.activeGameObject = existing.gameObject;
            return;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<CardUIShowPanelController>("Assets/Prefabs/UI/ShowCardPanel.prefab");
        Canvas canvas = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponentInParent<Canvas>() : null;
        if (canvas == null)
        {
            foreach (var candidate in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (candidate.isRootCanvas && (canvas == null || candidate.sortingOrder > canvas.sortingOrder))
                    canvas = candidate;
        }
        if (canvas == null || prefab == null)
        {
            Debug.LogError("[EmberRetrieveSetup] 请先打开战斗场景，确保场景有 Canvas，且 ShowCardPanel Prefab 存在。");
            return;
        }

        var buttonObject = new GameObject("EmberRetrieveButton", typeof(RectTransform),
            typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        Undo.RegisterCreatedObjectUndo(buttonObject, "Setup Ember Retrieval");
        buttonObject.layer = canvas.gameObject.layer;
        var rect = buttonObject.GetComponent<RectTransform>();
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-40f, 340f);
        rect.sizeDelta = new Vector2(220f, 60f);
        var image = buttonObject.GetComponent<UnityEngine.UI.Image>();
        image.color = new Color(0.33f, 0.23f, 0.10f, 1f);
        var button = buttonObject.GetComponent<UnityEngine.UI.Button>();
        button.targetGraphic = image;

        var labelObject = new GameObject("EmberText", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.layer = canvas.gameObject.layer;
        var labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.SetParent(rect, false);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        var label = labelObject.GetComponent<TextMeshProUGUI>();
        label.text = "Ember 0 / 4";
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 24f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;

        var controller = Undo.AddComponent<EmberRetrieveController>(buttonObject);
        var settings = new SerializedObject(controller);
        settings.FindProperty("_button").objectReferenceValue = button;
        settings.FindProperty("_panelPrefab").objectReferenceValue = prefab;
        settings.FindProperty("_canvas").objectReferenceValue = canvas;
        settings.FindProperty("_emberText").objectReferenceValue = label;
        settings.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(buttonObject.scene);
        Selection.activeGameObject = buttonObject;
        Debug.Log("[EmberRetrieveSetup] 余烬按钮已接线。保存场景即可；费用在 BattleManager 的 Retrieve Cost 设置。");
    }
}
