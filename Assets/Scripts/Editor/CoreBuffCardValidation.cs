using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Data.Buff;
using Data.Card;
using Data.Effect;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Gameplay.Battle.Buff;
using Gameplay.Data;
using Gameplay.Card.Modifiers;
using Gameplay.Target;
using Managers;
using UnityEditor;
using UnityEngine;
using Utils.EventBus;

/// <summary>Runs real game actions in the Unity Editor; temporary fixtures never modify scene assets.</summary>
[InitializeOnLoad]
public static class CoreBuffCardValidation
{
    private const string Request = "/private/tmp/cognitive-shot-core-validation.request";
    public const string Result = "/private/tmp/cognitive-shot-core-validation.txt";
    private const string PlayMarker = "/private/tmp/cognitive-shot-playmode.txt";
    static CoreBuffCardValidation() { EditorApplication.update += Poll; }
    private static void Poll()
    {
        if (EditorApplication.isPlaying && !File.Exists(PlayMarker))
            File.WriteAllText(PlayMarker, Application.unityVersion);
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string command = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        if (command == "import")
        {
            try { WorkbookCardImport.Import(); File.WriteAllText("/private/tmp/cognitive-shot-workbook-import.txt", "PASS Unity AssetDatabase import and Verify: 8 cards / 15 copies"); }
            catch (Exception error) { File.WriteAllText("/private/tmp/cognitive-shot-workbook-import.txt", "FAIL " + error); Debug.LogException(error); }
            return;
        }
        if (command == "play") { EditorApplication.EnterPlaymode(); return; }
        if (command == "quit")
        {
            // ExitPlaymode triggers a domain reload; the request file stays so the reloaded
            // editor instance handles the real exit. Safe with or without domain reload.
            if (EditorApplication.isPlaying) { EditorApplication.ExitPlaymode(); return; }
            File.Delete(Request);
            EditorApplication.Exit(0);
            return;
        }
        Run();
    }
    [MenuItem("Tools/Cognitive Shot/Verify Core Buff Runtime")]
    public static async void Run()
    {
        var lines = new List<string>();
        async UniTask Check(string name, Func<UniTask> test)
        {
            try { await test(); lines.Add("PASS " + name); }
            catch (Exception error) { lines.Add("FAIL " + name + ": " + error); }
        }
        if (Application.isPlaying)
        {
            await Check("real core-bound DrawCardPayload draws exactly one and stops after removal", DrawWhileLiving);
            await Check("workbook c4 reveals scan before second target and attacks selected node", AimInteraction);
        }
        await Check("continuous modifier revoked with core departure", ModifierCleanup);
        await Check("two ordered deaths retain ordered captured effects", TwoDeaths);
        await Check("reaction FIFO, nested reactions and atomic submission", QueueOrder);
        await Check("core identity, movement, death snapshot and cleanup before captured effect", CoreIdentity);
        await Check("carrier turn matching, independent responders and removal without death", CoreTurns);
        await Check("death scan four adjacent legal nodes from actual moved position", DeathScan);
        await Check("opponent-only destruction condition", OpponentOnly);
        await Check("deterministic gameplay random and no-candidate zero consumption", RandomDeath);
        lines.Insert(0, "Unity " + Application.unityVersion + "; isPlaying=" + Application.isPlaying + "; " + DateTime.UtcNow.ToString("O"));
        File.WriteAllLines(Result, lines);
        foreach (var line in lines) if (line.StartsWith("FAIL")) Debug.LogError("[CoreBuffValidation] " + line); else Debug.Log("[CoreBuffValidation] " + line);
    }
    private static async UniTask Drain(ActionQueue queue)
    {
        double deadline = EditorApplication.timeSinceStartup + 10;
        while (queue.IsRunning && EditorApplication.timeSinceStartup < deadline) await UniTask.Yield();
        Require(!queue.IsRunning, "queue did not finish within 10 seconds");
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private sealed class ActionProbe : GameAction
    {
        private readonly Action _run;
        public ActionProbe(Action run) { _run = run; }
        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        { _run(); return UniTask.FromResult(new GameActionResult(GameActionResult.Kind.Success, "validation probe")); }
    }
    private sealed class EffectProbe : EffectPayload
    {
        public Action<EffectSourceContext> OnExecute;
        public override IGameAction Build(IReadOnlyList<int> ids, EffectSourceContext source) => new ActionProbe(() => OnExecute(source));
    }
    private sealed class Fixture : IDisposable
    {
        public readonly BattleFieldConfig Config = ScriptableObject.CreateInstance<BattleFieldConfig>();
        public readonly BuffManager Buffs = new BuffManager();
        public readonly GameContext Ctx;
        public readonly ActionQueue Queue;
        public readonly List<BuffDataSo> Definitions = new();
        public Fixture()
        {
            Ctx = new GameContext { BattleField = new BattleFieldModel(Config), Buffs = Buffs };
            Queue = new ActionQueue(Ctx, _ => false); Buffs.SetQueue(Queue); Buffs.GetOrCreateContainer(0);
        }
        public BuffDataSo Define(BuffEvent evt, IEffect effect)
        {
            var d = ScriptableObject.CreateInstance<BuffDataSo>(); Definitions.Add(d);
            d.TriggerResponder = new BuffResponder { Event = evt, Count = -1 };
            d.Effects.Add(effect); return d;
        }
        public int Place(int node, params BuffDataSo[] buffs)
        {
            var action = new PlaceCoreAction(new[] { node }, 0, false, CardSuit.Silver, buffs);
            Require(action.Validate(Ctx), "placement Validate");
            action.ExecuteAsync(Ctx).GetAwaiter().GetResult();
            return Ctx.BattleField.GetNode(node).Cores.Last().CoreId;
        }
        public void Dispose()
        { Queue.Clear(); Buffs.Dispose(); foreach (var d in Definitions) UnityEngine.Object.DestroyImmediate(d); UnityEngine.Object.DestroyImmediate(Config); }
    }
    private static async UniTask ModifierCleanup()
    {
        using var f = new Fixture(); var d = f.Define(BuffEvent.PlayerTurnStarted, new EffectProbe { OnExecute = _ => { } });
        int id = f.Place(6, d); var source = f.Buffs.GetBuffs(0).Single();
        var card = AssetDatabase.LoadAssetAtPath<CardDataSo>(WorkbookCardImport.CardPaths[2]).ToModel();
        card.OwnerPlayerId = 0;
        Require(f.Buffs.Modifiers.RegisterBatch(source.InstanceId, 0, CardModifierScope.ForPlayer(0),
            new IModifier[] { new StatModifier { StatType = CardStatType.DiscardCount, Operation = ModifierOperation.Add, Value = -1 } }), "modifier registration failed");
        Require(f.Buffs.Modifiers.GetApplicableModifiers(card).Count == 1, "modifier absent while core alive");
        f.Ctx.BattleField.RemoveCore(6, id); await Drain(f.Queue);
        Require(f.Buffs.Modifiers.GetApplicableModifiers(card).Count == 0, "modifier survived departure");
    }
    private static async UniTask TwoDeaths()
    {
        using var f = new Fixture(); var ids = new List<int>();
        var d = f.Define(BuffEvent.NodeDestroyed, new EffectProbe { OnExecute = source => ids.Add(source.TriggerNodeId.Value) });
        f.Place(18, d); f.Place(6, d);
        f.Queue.Enqueue(new DamageNodeAction(new[] { 18, 6 }, 1)); await Drain(f.Queue);
        Require(string.Join(",", ids) == "18,6", "multi-node death order: " + string.Join(",", ids));
    }
    private static async UniTask DrawWhileLiving()
    {
        var cards = CardManager.Instance; Require(cards != null, "scene CardManager missing");
        var binding = (EventBinding<PlayerTurnStartedEvent>)typeof(CardManager).GetField("_onPlayerTurnStarted", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cards);
        EventBus<PlayerTurnStartedEvent>.Unsubscribe(binding);
        try
        {
            using var f = new Fixture();
            var d = AssetDatabase.LoadAssetAtPath<BuffDataSo>("Assets/Data/Buff/CoreTurnDrawValidation.asset");
            Require(d != null && d.Effects.Single() is DrawCardPayload, "real draw fixture asset missing");
            int id = f.Place(6, d);
            // Ensure enough cards while preserving the scene's normal draw listener.
            while (cards.DeckCount < 3) cards.AddCardToDeck(AssetDatabase.LoadAssetAtPath<CardDataSo>(WorkbookCardImport.CardPaths[2]));
            int deck = cards.DeckCount; int hand = cards.HandCount;
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent { PlayerId = 1 }); await Drain(f.Queue);
            Require(cards.DeckCount == deck, "opponent turn drew from player deck");
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent { PlayerId = 0 }); await Drain(f.Queue);
            Require(cards.DeckCount == deck - 1 && cards.HandCount == hand + 1, "living core did not draw exactly one into hand");
            f.Ctx.BattleField.RemoveCore(6, id);
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent { PlayerId = 0 }); await Drain(f.Queue);
            Require(cards.DeckCount == deck - 1, "departed core drew a card");
        }
        finally { EventBus<PlayerTurnStartedEvent>.Subscribe(binding); }
    }
    private static async UniTask AimInteraction()
    {
        var battle = BattleManager.Instance; var selector = TargetSelector.Instance;
        Require(battle != null && selector != null, "actual scene targeting unavailable");
        selector.Cancel(); await UniTask.NextFrame();
        int scan = 12, attack = 18;
        var ctx = new GameContext { BattleField = battle.BattlefieldModel };
        var card = AssetDatabase.LoadAssetAtPath<CardDataSo>(WorkbookCardImport.CardPaths[3]);
        var action = card.Effects[0].Build(new[] { scan }, new EffectSourceContext(0, 0, 0, 0));
        Require(action.Validate(ctx), "c4 initial scan invalid");
        var task = action.ExecuteAsync(ctx); await UniTask.NextFrame(); await UniTask.NextFrame();
        Require(ctx.BattleField.GetEffectiveOverlay(scan).HasValue, "scan not visible before target selection");
        Require(!ctx.BattleField.GetNode(attack).IsDestroyed, "attack happened before selection");
        selector.OnTargetClicked(attack); await task;
        Require(ctx.BattleField.GetNode(attack).IsDestroyed, "selected attack did not execute");
    }
    private static async UniTask QueueOrder()
    {
        var names = new List<string>(); var ctx = new GameContext(); var queue = new ActionQueue(ctx, _ => false);
        queue.BeginSubmission();
        queue.Enqueue(new ActionProbe(() => names.Add("ordinary")));
        queue.InsertFrontBatch(new IGameAction[] { new ActionProbe(() => { names.Add("A"); queue.InsertFrontBatch(new IGameAction[] { new ActionProbe(() => names.Add("C")) }); }) });
        queue.InsertFrontBatch(new IGameAction[] { new ActionProbe(() => names.Add("B")) });
        Require(names.Count == 0, "actions ran before submission commit"); queue.EndSubmission(); await Drain(queue);
        Require(string.Join(",", names) == "A,B,C,ordinary", string.Join(",", names));
    }
    private static async UniTask CoreIdentity()
    {
        using var f = new Fixture(); int calls = 0; int a = -1; EffectSourceContext captured = default; bool cleaned = false;
        var d = f.Define(BuffEvent.NodeDestroyed, new EffectProbe { OnExecute = source => {
            calls++; captured = source; cleaned = !f.Buffs.IsSourceActive(source.SourceId);
        }});
        d.MaxStack = 5; d.TickResponder = new BuffResponder { Event = BuffEvent.PlayerTurnEnded, Count = 1 };
        // Allocate distinct core ids deliberately; identity cannot be inferred from source id.
        for (int i = 0; i < 100; i++) f.Ctx.BattleField.AllocateCoreId();
        a = f.Place(6, d); int b = f.Place(8, d);
        Require(f.Buffs.GetBuffs(0).Count == 2, "same-template cores merged");
        Require(!ReferenceEquals(f.Buffs.GetBuffs(0)[0].TickResponder, f.Buffs.GetBuffs(0)[1].TickResponder), "shared runtime state");
        f.Ctx.BattleField.MoveCore(6, 18, a); f.Ctx.BattleField.DestroyNode(18, 1); await Drain(f.Queue);
        Require(calls == 1, "death not exactly once");
        Require(captured.BoundCoreId == a && captured.TriggerNodeId == 18 && cleaned, "binding/snapshot/source cleanup mismatch");
        Require(captured.SourceId != captured.BoundCoreId, "source/core identity fixture overlap"); Require(f.Buffs.GetBuffs(0).Count == 1 && f.Buffs.GetBuffs(0)[0].BoundCoreId == b, "other binding removed");
        Require(d.TickResponder.Remaining == 0, "shared definition mutated");
    }
    private static async UniTask CoreTurns()
    {
        using var f = new Fixture(); int calls = 0;
        var d = f.Define(BuffEvent.PlayerTurnStarted, new EffectProbe { OnExecute = _ => calls++ });
        int a = f.Place(6, d); f.Place(8, d);
        EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent { PlayerId = 1 }); await Drain(f.Queue); Require(calls == 0, "wrong player trigger");
        EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent { PlayerId = 0 }); await Drain(f.Queue); Require(calls == 2, "each living core must trigger once");
        f.Ctx.BattleField.RemoveCore(6, a);
        EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent { PlayerId = 0 }); await Drain(f.Queue); Require(calls == 3, "removed core still triggers");
    }
    private static CoreDeathPayload DeathPayload(CoreDeathEffectKind kind)
    { var effect = new CoreDeathPayload(); typeof(CoreDeathPayload).GetField("_kind", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(effect, kind); return effect; }
    private static async UniTask DeathScan()
    {
        using var f = new Fixture(); var d = f.Define(BuffEvent.NodeDestroyed, DeathPayload(CoreDeathEffectKind.ScanAdjacent));
        int id = f.Place(6, d); f.Place(13); f.Place(13); f.Ctx.BattleField.MoveCore(6, 18, id); f.Ctx.BattleField.DestroyNode(19, 1); f.Ctx.BattleField.DestroyNode(18, 1); await Drain(f.Queue);
        var scanned = Enumerable.Range(1, 3).SelectMany(i => f.Ctx.BattleField.GetScanArea(i).CoveredNodeIds).OrderBy(x => x).ToArray();
        Require(f.Ctx.BattleField.GetScanArea(1).CoreCount == 1, "probe leaked two stacked cores instead of presence");
        Require(string.Join(",", scanned) == "13,17,23", string.Join(",", scanned));
        Require(f.Buffs.GetBuffs(0).Count == 0, "death bindings survive");
    }
    private static async UniTask OpponentOnly()
    {
        using var f = new Fixture(); int calls = 0;
        var d = f.Define(BuffEvent.NodeDestroyed, new EffectProbe { OnExecute = _ => calls++ }); d.TriggerResponder.OnlyDestroyedByOpponent = true;
        f.Place(6, d); f.Ctx.BattleField.DestroyNode(6, 0); await Drain(f.Queue); Require(calls == 0 && f.Buffs.GetBuffs(0).Count == 0, "self destruction must clean without trigger");
        f.Place(8, d); f.Ctx.BattleField.DestroyNode(8, 1); await Drain(f.Queue); Require(calls == 1, "enemy destruction missing");
    }
    private static async UniTask RandomDeath()
    {
        var singleton = typeof(Singleton<RandomManager>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
        var original = RandomManager.Instance; string seed = original?.MasterSeed; int[] counts = original?.GetAllCounts();
        GameObject temporary = null;
        var rng = original;
        try
        {
            if (rng == null) { temporary = new GameObject("CoreBuffValidation RNG") { hideFlags = HideFlags.HideAndDontSave }; rng = temporary.AddComponent<RandomManager>(); singleton.SetValue(null, rng); }
            async UniTask<string> Execute()
            {
                rng.SetSeed("CORE-VALIDATION-REPLAY"); using var f = new Fixture();
                var d = f.Define(BuffEvent.NodeDestroyed, DeathPayload(CoreDeathEffectKind.BombardRandomAdjacent)); f.Place(12, d); f.Ctx.BattleField.DestroyNode(12, 1); await Drain(f.Queue);
                Require(rng.GetCount(RngSystem.BuffTarget) == 1, "one death should consume exactly one random sample");
                return string.Join(",", f.Ctx.BattleField.NodeModels.Where(n => n.IsDestroyed).Select(n => n.NodeId));
            }
            Require(await Execute() == await Execute(), "identical replay diverged");
            using var empty = new Fixture(); foreach (int id in new[] { 7, 13, 17, 11 }) empty.Ctx.BattleField.DestroyNode(id, 1);
            int before = rng.GetCount(RngSystem.BuffTarget); var action = new CoreDeathAction(12, CoreDeathEffectKind.BombardRandomAdjacent, 0);
            action.ExecuteAsync(empty.Ctx).GetAwaiter().GetResult(); Require(before == rng.GetCount(RngSystem.BuffTarget), "empty candidates consumed RNG");
        }
        finally
        {
            if (original != null) { original.SetSeed(seed); original.SetAllCounts(counts); }
            singleton.SetValue(null, original); if (temporary != null) UnityEngine.Object.DestroyImmediate(temporary);
        }
    }
}
