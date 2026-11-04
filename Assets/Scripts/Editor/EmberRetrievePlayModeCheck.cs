using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gameplay.Battle;
using Gameplay.Card.CardUIShowPanel;
using Gameplay.Card.Zones;
using Gameplay.Target;
using Managers;
using UnityEditor;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>在 Play Mode 手动运行的集成检查；只改变临时战斗数据，退出 Play 后不保留。</summary>
public static class EmberRetrievePlayModeCheck
{
    [MenuItem("Tools/Cognitive Shot/Verify Ember Retrieval (Play Mode)")]
    public static async void Verify()
    {
        if (!EditorApplication.isPlaying)
        { Debug.LogWarning("[EmberRetrieveCheck] 请先进入 Play Mode。"); return; }
        var battle = BattleManager.Instance;
        var cards = CardManager.Instance;
        var entry = UnityEngine.Object.FindFirstObjectByType<EmberRetrieveController>();
        if (battle == null || cards == null || entry == null)
        { Debug.LogError("[EmberRetrieveCheck] 当前场景缺少已接线的战斗取回组件。"); return; }
        int originalCost = battle.RetrieveCost;
        try
        {
            entry.OpenPanel();
            Assert.IsFalse(entry.IsOpen, "资源不足或部署阶段不得打开面板");
            TargetSelector.Instance?.Cancel();
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!battle.CanPlayerAct && Time.realtimeSinceStartup < deadline)
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Assert.IsTrue(battle.CanPlayerAct, "部署完成后应进入玩家回合");
            battle.RetrieveCost = 4;
            while (battle.Ember < battle.RetrieveCost)
            {
                Assert.IsTrue(cards.HandCount > 0, "测试需要可消耗的手牌");
                Assert.IsTrue(cards.ConsumeCards(new[] { cards.HandModels[0].CardId }));
            }
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var button = entry.GetComponent<UnityEngine.UI.Button>();
            Assert.IsTrue(button.interactable, "恰好达到费用时按钮应可用");
            button.onClick.Invoke();
            Assert.IsTrue(entry.IsOpen, "按钮应打开面板");
            var panel = UnityEngine.Object.FindFirstObjectByType<CardUIShowPanelController>();
            Assert.IsNotNull(panel);
            Assert.AreEqual(cards.DiscardCount, panel.GetComponentsInChildren<CardUIView>().Length);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Canvas.ForceUpdateCanvases();
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current)
                { position = new Vector2(Screen.width / 2f, Screen.height / 2f) }, hits);
            Assert.IsTrue(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(panel.transform.parent),
                "模态图形必须位于其他战斗 UI 之上并拦截射线；首命中=" + (hits.Count > 0 ? hits[0].gameObject.name : "none"));
            int before = battle.Ember;
            if (Mouse.current != null)
            {
                Vector2 position = Mouse.current.position.ReadValue();
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = position }.WithButton(MouseButton.Right));
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = position });
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                Assert.IsFalse(entry.IsOpen, "右键必须取消取回");
            }
            else entry.ClosePanel();
            Assert.AreEqual(before, battle.Ember, "取消不得扣费");
            button.onClick.Invoke();
            Assert.IsTrue(entry.IsOpen);
            Assert.AreEqual(panel, UnityEngine.Object.FindFirstObjectByType<CardUIShowPanelController>(), "再次打开应复用面板");
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var cardView = panel.GetComponentsInChildren<CardUIView>()[0];
            Canvas.ForceUpdateCanvases();
            var cardRect = cardView.GetComponent<RectTransform>();
            var cardCanvas = cardView.GetComponentInParent<Canvas>().rootCanvas;
            var camera = cardCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cardCanvas.worldCamera;
            var pointer = new PointerEventData(EventSystem.current)
            { position = RectTransformUtility.WorldToScreenPoint(camera, cardRect.TransformPoint(cardRect.rect.center)),
                button = PointerEventData.InputButton.Left };
            hits.Clear();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsTrue(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(cardView.transform),
                "选牌卡牌必须真实命中射线，不能被遮罩或其他 UI 拦截");
            int selected = cardView.CardId;
            int handBefore = cards.HandCount;
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Assert.IsFalse(entry.IsOpen, "成功选择后必须关闭");
            Assert.AreEqual(before - 4, battle.Ember);
            Assert.AreEqual(handBefore + 1, cards.HandCount);
            Assert.IsTrue(cards.HandModels.ContainsCard(selected), "所选实例应在手牌中");
            var hand = UnityEngine.Object.FindFirstObjectByType<HandView>();
            Assert.AreEqual(cards.HandCount, hand.CardCount, "手牌视图必须通过区域事件刷新");
            ExecuteEvents.Execute(cardView.gameObject, new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(before - 4, battle.Ember, "旧卡牌格重复点击不得重复扣费");
            battle.RetrieveCost = 1;
            Assert.IsTrue(cards.ConsumeCards(new[] { cards.HandModels[0].CardId }));
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            entry.OpenPanel();
            Assert.IsTrue(entry.IsOpen);
            before = battle.Ember;
            battle.RetrieveCost = before + 1;
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Assert.IsFalse(entry.IsOpen, "费用运行时升高导致不足时应关闭");
            Assert.AreEqual(before, battle.Ember);
            battle.RetrieveCost = 1;
            entry.OpenPanel();
            Assert.IsTrue(entry.IsOpen);
            entry.enabled = false;
            Assert.IsFalse(entry.IsOpen, "禁用入口必须清理弹层");
            Assert.AreEqual(before, battle.Ember);
            entry.enabled = true;
            entry.OpenPanel();
            Assert.IsTrue(entry.IsOpen);
            panel.Close();
            Assert.IsFalse(entry.IsOpen, "外部关闭面板必须清理遮罩");
            battle.ActionQueue.BeginSubmission();
            try { Assert.IsFalse(battle.CanRetrieveCards, "结算提交期间必须禁止取回"); }
            finally { battle.ActionQueue.EndSubmission(); }
            while (cards.HandCount < cards.MaxHandSize) cards.GainBullet();
            entry.OpenPanel();
            Assert.IsFalse(entry.IsOpen, "满手牌必须拒绝打开");
            Assert.AreEqual(before, battle.Ember);
            Debug.Log("[EmberRetrieveCheck] PASS: 按钮接线、恰好够费、真实Prefab、模态射线、右键取消、复用、点击入手牌、单次扣费、费用变化、禁用清理、外部关闭、结算门控和满手牌。");
        }
        catch (Exception error) { Debug.LogError("[EmberRetrieveCheck] FAIL: " + error); }
        finally
        {
            entry.enabled = true;
            entry.ClosePanel();
            battle.RetrieveCost = originalCost;
        }
    }

    private static bool ContainsCard(this IReadOnlyList<Gameplay.Card.CardModel> cards, int id)
    {
        foreach (var card in cards) if (card.CardId == id) return true;
        return false;
    }
}
