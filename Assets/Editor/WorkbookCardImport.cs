using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Data.Buff;
using Data.Card;
using Data.Effect;
using Gameplay.Card;
using Gameplay.Card.Zones;
using Gameplay.Target;
using UnityEditor;
using UnityEngine;
using SelectionMode = Gameplay.Card.SelectionMode;

/// <summary>One focused import of the eight approved workbook rows. Uses AssetDatabase to preserve GUIDs.</summary>
public static class WorkbookCardImport
{
    public static readonly string[] CardPaths = {
        "Assets/Data/Cards/c1-blind-shot.asset", "Assets/Data/Cards/c2-probe.asset",
        "Assets/Data/Cards/c3-glance.asset", "Assets/Data/Cards/c4-aim.asset",
        "Assets/Data/Cards/c5-smoke.asset", "Assets/Data/Cards/c6-mine.asset",
        "Assets/Data/Cards/c7-flare.asset", "Assets/Data/Cards/c8-rush.asset"
    };
    private static readonly string[] Names = { "盲击", "探风", "扫视", "瞄准", "烟雾", "地雷", "照明弹", "急袭" };
    private static readonly string[] Descriptions = {
        "随机攻击 1 个节点", "随机侦察 2 个节点（Ephemeral）", "探查田字网格（2×2，4 节点），返回核心总数",
        "探查 1 个节点后，攻击 1 个节点", "移动 1 个己方核心至相邻节点",
        "放置 1 个红色假核心。被摧毁时：对随机 1 个相邻节点（4 方向十字）造成轰炸",
        "放置 1 个蓝色假核心。被摧毁时：探查相邻节点（4 方向十字，≤4 节点）", "攻击 2 个节点"
    };
    private static readonly int[] Counts = { 2, 2, 2, 3, 2, 1, 1, 2 };
    private static readonly CardSuit[] Suits = { CardSuit.Red, CardSuit.Blue, CardSuit.Blue, CardSuit.Red | CardSuit.Blue,
        CardSuit.Green, CardSuit.Red | CardSuit.Green, CardSuit.Blue | CardSuit.Green, CardSuit.Red };
    private static readonly int[] Costs = { 0, 0, 1, 2, 1, 1, 1, 2 };

    [MenuItem("Tools/Cognitive Shot/Import Workbook Cards")]
    public static void Import()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play mode before importing card assets.");
        MoveExisting("Assets/Data/Cards/TestDamageCard.asset", CardPaths[0]);
        MoveExisting("Assets/Data/Cards/TestScanCard.asset", CardPaths[2]);
        var visualSource = AssetDatabase.LoadAssetAtPath<CardDataSo>(CardPaths[0]);
        var icon = visualSource != null ? visualSource.CardIcon : null;
        var back = visualSource != null ? visualSource.CardBack : null;
        var mineBuff = DeathBuff("Assets/Data/Buff/MineDeath.asset", "地雷反击", CoreDeathEffectKind.BombardRandomAdjacent);
        var flareBuff = DeathBuff("Assets/Data/Buff/FlareDeath.asset", "照明弹探查", CoreDeathEffectKind.ScanAdjacent);
        // Validation fixture only. It is never added to the formal card pool.
        var drawBuff = Asset<BuffDataSo>("Assets/Data/Buff/CoreTurnDrawValidation.asset");
        drawBuff.BuffName = "核心存活抽牌（验证）";
        drawBuff.BuffDescription = "绑定核心存在期间，每个归属玩家回合开始抽 1 张。验证用，无正式卡牌引用。";
        drawBuff.MaxStack = -1;
        drawBuff.TriggerResponder = new BuffResponder { Event = BuffEvent.PlayerTurnStarted, Every = 1, Count = -1, OnlyCarrierPlayer = true };
        drawBuff.TickResponder = null;
        drawBuff.Effects = new List<IEffect> { Effect<DrawCardPayload>(TargetType.None, SelectionMode.None, 0) };
        EditorUtility.SetDirty(drawBuff);
        var cards = new List<CardDataSo>();
        for (int i = 0; i < CardPaths.Length; i++)
        {
            var card = Asset<CardDataSo>(CardPaths[i]);
            card.name = "c" + (i + 1) + " " + Names[i];
            Set(card, "_cardId", "c" + (i + 1));
            Set(card, "_cardName", Names[i]);
            Set(card, "_cardDescription", Descriptions[i] + (i < 2 ? "。[弃牌触发]：被弃置时触发此效果" : ""));
            Set(card, "_type", i == 0 || i == 1 || i == 3 || i == 7 ? CardType.Attack : CardType.Skill);
            Set(card, "_suits", Suits[i]);
            Set(card, "_rarity", CardRarity.None); // workbook intentionally leaves this field blank.
            Set(card, "_isTransient", false);
            Set(card, "_emberBudget", i < 2 ? 0.5f : 2f);
            Set(card, "_cardIcon", icon);
            Set(card, "_cardBack", back);
            var cost = new CostData();
            Set(cost, "_discardCount", Costs[i]);
            Set(cost, "_hpCost", 0);
            Set(cost, "_requiredSuits", i == 5 || i == 7 ? new List<CardSuit> { CardSuit.Red }
                : i == 6 ? new List<CardSuit> { CardSuit.Blue } : new List<CardSuit>());
            Set(card, "_cost", cost);
            IEffect effect;
            switch (i)
            {
                case 0:
                case 1:
                    var random = Effect<RandomNodePayload>(TargetType.None, SelectionMode.None, 0);
                    Set(random, "_scan", i == 1); Set(random, "_count", i == 1 ? 2 : 1); effect = random; break;
                case 2:
                    var scan = Effect<ScanPayload>(TargetType.AnyNode, SelectionMode.Targeted, 1);
                    Set(scan, "_areaShape", AreaShape.Grid2x2); effect = scan; break;
                case 3:
                    effect = Effect<ScanThenAttackPayload>(TargetType.AnyNode, SelectionMode.Targeted, 1); break;
                case 4:
                    var move = Effect<MoveCorePayload>(TargetType.SelfCore, SelectionMode.Targeted, 1);
                    Set(move, "_areaShape", AreaShape.Cross); effect = move; break;
                case 5:
                case 6:
                    var place = Effect<PlaceCorePayload>(TargetType.AnyNode, SelectionMode.Targeted, 1);
                    Set(place, "_isReal", false); Set(place, "_color", i == 5 ? CardSuit.Red : CardSuit.Blue);
                    Set(place, "_buffs", new List<BuffDataSo> { i == 5 ? mineBuff : flareBuff }); effect = place; break;
                default:
                    effect = Effect<DamagePayload>(TargetType.AnyNode, SelectionMode.Targeted, 2); break;
            }
            Set(card, "_effects", new List<IEffect> { effect });
            Set(card, "_discardEffects", i < 2 ? new List<IEffect> { effect.Clone() } : new List<IEffect>());
            EditorUtility.SetDirty(card);
            cards.Add(card);
        }
        var config = AssetDatabase.LoadAssetAtPath<CardManagerConfig>("Assets/Data/Configs/DefaultCardManagerConfig.asset");
        if (config == null) throw new InvalidOperationException("DefaultCardManagerConfig missing");
        var entries = new List<CardCountEntry>();
        for (int i = 0; i < cards.Count; i++)
        {
            var entry = new CardCountEntry(); Set(entry, "_card", cards[i]); Set(entry, "_count", Counts[i]); entries.Add(entry);
        }
        Set(config, "_initialDeck", entries);
        EditorUtility.SetDirty(config);
        // Existing generated bullet is not one of the workbook's starter cards. Preserve its GUID and reference.
        var bullet = config.BulletCard;
        if (bullet != null) { Set(bullet, "_isTransient", true); EditorUtility.SetDirty(bullet); }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Verify();
    }

    public static void Verify()
    {
        var config = AssetDatabase.LoadAssetAtPath<CardManagerConfig>("Assets/Data/Configs/DefaultCardManagerConfig.asset");
        if (config == null || config.InitialDeck.Count != 8 || config.InitialDeck.Sum(e => e.Count) != 15)
            throw new Exception("Workbook deck must contain 8 definitions / 15 copies");
        for (int i = 0; i < CardPaths.Length; i++)
        {
            var c = AssetDatabase.LoadAssetAtPath<CardDataSo>(CardPaths[i]);
            if (c == null || c.CardId != "c" + (i + 1) || c.CardName != Names[i] || c.Suits != Suits[i] ||
                c.Cost.DiscardCount != Costs[i] || c.Rarity != CardRarity.None || c.Effects.Count != 1 ||
                c.DiscardEffects.Count != (i < 2 ? 1 : 0) || c.IsTransient || config.InitialDeck[i].Card != c ||
                config.InitialDeck[i].Count != Counts[i]) throw new Exception("Workbook mismatch at " + CardPaths[i]);
            foreach (var effect in c.Effects.Concat(c.DiscardEffects))
                if (effect is not EffectPayload p || !p.ValidateConfiguration()) throw new Exception("Invalid effect: " + c.CardId);
            var model = c.ToModel();
            if (ReferenceEquals(model.Effects[0], c.Effects[0])) throw new Exception("Shared mutable payload: " + c.CardId);
            if (i < 2 && ReferenceEquals(model.DiscardEffects[0], c.DiscardEffects[0])) throw new Exception("Shared discard payload");
            if (i == 5 || i == 6)
            {
                var place = (PlaceCorePayload)c.Effects[0];
                if (place.IsReal || place.Color != (i == 5 ? CardSuit.Red : CardSuit.Blue) || place.Buffs.Count != 1 ||
                    place.Buffs[0].Effects[0] is not CoreDeathPayload death ||
                    death.Kind != (i == 5 ? CoreDeathEffectKind.BombardRandomAdjacent : CoreDeathEffectKind.ScanAdjacent))
                    throw new Exception("Broken core references: " + c.CardId);
            }
        }
        var deathBuffs = new[] {
            AssetDatabase.LoadAssetAtPath<BuffDataSo>("Assets/Data/Buff/MineDeath.asset"),
            AssetDatabase.LoadAssetAtPath<BuffDataSo>("Assets/Data/Buff/FlareDeath.asset") };
        foreach (var b in deathBuffs)
        {
            if (b == null || b.TickResponder != null ||
                b.TriggerResponder == null || b.TriggerResponder.Event != BuffEvent.NodeDestroyed ||
                !b.TriggerResponder.OnlyDestroyedByOpponent || !b.TriggerResponder.OnlyCarrierPlayer ||
                b.TriggerResponder.Count != 1 || b.Effects.Count != 1 || b.Effects[0] is not CoreDeathPayload)
                throw new Exception("Broken death buff: " + b);
        }
        var draw = AssetDatabase.LoadAssetAtPath<BuffDataSo>("Assets/Data/Buff/CoreTurnDrawValidation.asset");
        if (draw == null || draw.TickResponder != null ||
            draw.TriggerResponder == null || draw.TriggerResponder.Event != BuffEvent.PlayerTurnStarted ||
            !draw.TriggerResponder.OnlyCarrierPlayer || draw.Effects.Count != 1 || draw.Effects[0] is not DrawCardPayload)
            throw new Exception("Broken validation draw buff");
        Debug.Log("[WorkbookCardImport] VERIFIED: 8 workbook cards, 15 initial copies, discard triggers and core Buff references.");
    }

    private static BuffDataSo DeathBuff(string path, string name, CoreDeathEffectKind kind)
    {
        var buff = Asset<BuffDataSo>(path);
        buff.BuffName = name; buff.BuffDescription = name + "：核心被摧毁时结算。"; buff.MaxStack = -1;
        buff.Priority = 0;
        // GDD §4.6 假核心说明：地雷/照明弹的被动仅“被敌方摧毁时”触发；工作簿表格简化写为“被摧毁时”，
        // 工作簿说明页声明 GDD 为权威，故启用 OnlyDestroyedByOpponent（攻击方身份经 NodeDestroyedEvent 传递）。
        buff.TriggerResponder = new BuffResponder { Event = BuffEvent.NodeDestroyed, Every = 1, Count = 1, OnlyCarrierPlayer = true, OnlyDestroyedByOpponent = true };
        buff.TickResponder = null;
        var payload = Effect<CoreDeathPayload>(TargetType.None, SelectionMode.None, 0);
        Set(payload, "_kind", kind);
        buff.Effects = new List<IEffect> { payload };
        EditorUtility.SetDirty(buff);
        return buff;
    }
    private static T Effect<T>(TargetType type, SelectionMode selection, int count) where T : EffectPayload, new()
    {
        var effect = new T(); Set(effect, "_targetSpec", new TargetSpec(type, selection, count)); return effect;
    }
    private static T Asset<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        asset = ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(asset, path); return asset;
    }
    private static void MoveExisting(string oldPath, string newPath)
    {
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(newPath) != null ||
            AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(oldPath) == null) return;
        string error = AssetDatabase.MoveAsset(oldPath, newPath);
        if (!string.IsNullOrEmpty(error)) throw new Exception(error);
    }
    private static void Set(object target, string field, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var info = type.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (info == null) continue;
            info.SetValue(target, value); return;
        }
        throw new MissingFieldException(target.GetType().Name, field);
    }
}
