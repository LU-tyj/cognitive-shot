using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Data.Buff;
using Data.Card;
using Data.Effect;
using Gameplay.Card;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Cost;
using Gameplay.Card.Modifiers;
using Gameplay.Card.Zones;
using Gameplay.Battle.Buff;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Managers;
using Utils.EventBus;

class Tests
{
    static int _passed, _failed, _id = 100;
    static void Main()
    {
        Test("CardManager waits for the database before building the configured deck", () => {
            typeof(CardDataBase).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            UnityEngine.AddressableAssets.Addressables.DeferCardLoads = true;
            var data = Template(0, 0, Array.Empty<CardSuit>()); Set(data, "_cardId", "startup-card");
            var entry = new CardCountEntry(); Set(entry, "_card", data); Set(entry, "_count", 2);
            var config = new CardManagerConfig(); Set(config, "_initialDeck", new List<CardCountEntry>{entry});
            var cards = new CardManager(); Set(cards, "_config", config); InvokeLifecycle(cards, "Awake");
            Check(!cards.IsReady && !cards.IsInitializationComplete && cards.DeckCount == 0);
            Check(!cards.DrawCard());
            UnityEngine.AddressableAssets.Addressables.Complete(UnityEngine.AddressableAssets.Addressables.Cards, new List<CardDataSo>{data});
            Check(cards.IsReady && cards.IsInitializationComplete && cards.DeckCount == 2);
            InvokeLifecycle(cards, "OnDestroy");
            UnityEngine.AddressableAssets.Addressables.DeferCardLoads = false;
            typeof(CardDataBase).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        });
        Test("Failed card database prevents a partially initialized deck", () => {
            typeof(CardDataBase).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            UnityEngine.AddressableAssets.Addressables.DeferCardLoads = true;
            var cards = new CardManager(); Set(cards, "_config", new CardManagerConfig()); InvokeLifecycle(cards, "Awake");
            UnityEngine.AddressableAssets.Addressables.Complete(UnityEngine.AddressableAssets.Addressables.Cards, null, false);
            Check(cards.IsInitializationComplete && !cards.IsReady && cards.DeckCount == 0 && !cards.DrawCard());
            InvokeLifecycle(cards, "OnDestroy");
            UnityEngine.AddressableAssets.Addressables.DeferCardLoads = false;
            typeof(CardDataBase).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        });
        Test("Count 0 and negative are unlimited", () => {
            foreach(int count in new[]{0,-1}) { var r = Responder(BuffEvent.CardPlayed,count); for(int i=0;i<4;i++) Check(r.TryRespond(BuffEvent.CardPlayed) && r.Remaining==count && !r.IsExhausted); }
        });
        Test("Finite exhausted responders never fire again", () => { var r=Responder(BuffEvent.CardPlayed,1); Check(r.TryRespond(BuffEvent.CardPlayed)); Check(r.IsExhausted && !r.TryRespond(BuffEvent.CardPlayed)); });
        Test("Conditions do not advance Every", () => { var r=Responder(BuffEvent.CardPlayed,2,2); Check(!r.TryRespond(BuffEvent.CardPlayed,false)); Check(!r.TryRespond(BuffEvent.CardPlayed)); Check(r.TryRespond(BuffEvent.CardPlayed) && r.Remaining==1); });
        Test("Every rejects zero", () => Throws<ArgumentOutOfRangeException>(()=>Responder(BuffEvent.OnAdd,0,0)));
        Test("Add aggregates before multiplication and ceil", () => { using var f = new Fixture(); var card=Card(3); f.Register(Rule(ModifierOperation.Mul,.5f), Rule(ModifierOperation.Add,-1)); Equal(1,f.Buffs.Resolver.GetFinalStat(card,CardStatType.DiscardCount)); });
        Test("Half rounds up once", () => { using var f=new Fixture(); f.Register(Rule(ModifierOperation.Mul,.5f)); Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); });
        Test("Negative add clamps only final result", () => { using var f=new Fixture(); f.Register(Rule(ModifierOperation.Add,-10)); Equal(0,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); });
        Test("Zero multiplier does not remove HP", () => { using var f=new Fixture(); f.Register(Rule(ModifierOperation.Mul,0)); var c=Card(3,7); Equal(0,f.Buffs.Resolver.GetFinalStat(c,CardStatType.DiscardCount)); Equal(7,f.Buffs.Resolver.GetFinalStat(c,CardStatType.HpCost)); });
        Test("NaN infinity negative mul reject entire batch", () => { foreach(float value in new[]{float.NaN,float.PositiveInfinity,-1f}) { using var f=new Fixture(); var b=f.Attach(); Check(!f.Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),new IModifier[]{Rule(ModifierOperation.Add,-1),Rule(ModifierOperation.Mul,value)})); Equal(3,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); } });
        Test("Infinite add rejected", () => { using var f=new Fixture(); var b=f.Attach(); Check(!f.Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,float.NegativeInfinity)})); });
        Test("Resolved overflow never becomes free", () => { using var f=new Fixture(); f.Register(Rule(ModifierOperation.Mul,float.MaxValue)); Throws<OverflowException>(()=>f.Buffs.Resolver.GetFinalStat(Card(2),CardStatType.DiscardCount)); });
        Test("Positive product underflow must not become free", () => { using var f=new Fixture(); f.Register(Enumerable.Repeat<IModifier>(Rule(ModifierOperation.Mul,float.Epsilon),8).ToArray()); Throws<OverflowException>(()=>f.Buffs.Resolver.GetFinalStat(Card(2),CardStatType.DiscardCount)); });
        Test("Legal zero multiplier wins product overflow", () => { using var f=new Fixture(); f.Register(Enumerable.Repeat<IModifier>(Rule(ModifierOperation.Mul,float.MaxValue),10).Append(Rule(ModifierOperation.Mul,0)).ToArray()); Equal(0,f.Buffs.Resolver.GetFinalStat(Card(2),CardStatType.DiscardCount)); });
        Test("Float rounding boundary is not rounded per rule", () => { using var f=new Fixture(); f.Register(Rule(ModifierOperation.Add,.25f),Rule(ModifierOperation.Add,.25f),Rule(ModifierOperation.Mul,2)); Equal(3,f.Buffs.Resolver.GetFinalStat(Card(1),CardStatType.DiscardCount)); });
        Test("Instance cost and original suits do not follow template edits", () => { var data=Template(2,4,new[]{CardSuit.Red,CardSuit.Red}); var a=new CardModel(data); Set(data.Cost,"_discardCount",9); ((List<CardSuit>)Field(data.Cost,"_requiredSuits")).Clear(); Equal(2,a.GetBaseStat(CardStatType.DiscardCount)); Equal(2,a.RequiredSuits.Count); Check(a.RequiredSuits is not CardSuit[]); });
        Test("Registration copies rules and is idempotent", () => { using var f=new Fixture(); var source=f.Attach(); var rule=Rule(ModifierOperation.Add,-1); Check(f.Buffs.Modifiers.RegisterBatch(source.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{rule})); rule.Value=-50; Check(f.Buffs.Modifiers.RegisterBatch(source.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1)})); Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); var exposed=(StatModifier)f.Buffs.Modifiers.GetApplicableModifiers(Card(3))[0].Modifier; exposed.Value=0; Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); });
        Test("Conflicting idempotency key leaves original group intact", () => { using var f=new Fixture(); var source=f.Attach(); Check(f.Buffs.Modifiers.RegisterBatch(source.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1)})); Check(!f.Buffs.Modifiers.RegisterBatch(source.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-2)})); Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); });
        Test("Shorter duplicate batch is rejected", () => { using var f=new Fixture(); var b=f.Attach(); Check(f.Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1),Rule(ModifierOperation.Mul,.5f)})); Check(!f.Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1)})); });
        Test("Equivalent next-card sources choose first only including zero fee", () => { using var f=new Fixture(); var first=f.RegisterNext(); var second=f.RegisterNext(); var ctx=f.Context(Card(0)); Equal(1,ctx.UsedModifierSourceIds.Count); Check(ctx.UsedModifierSourceIds.Contains(first.InstanceId)); f.Buffs.ConsumeUsedSources(Played(ctx))(); Check(!f.Buffs.IsSourceActive(first.InstanceId) && f.Buffs.IsSourceActive(second.InstanceId)); });
        Test("Persistent rules stack even when identical", () => { using var f=new Fixture(); f.Register(Rule(ModifierOperation.Add,-1)); f.Register(Rule(ModifierOperation.Add,-1)); Equal(1,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); });
        Test("Attack scope preserves Skill and HP", () => { using var f=new Fixture(); var b=f.Attach(); f.Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForCardType(0,CardType.Attack),new[]{Rule(ModifierOperation.Mul,0)}); Equal(0,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); Equal(3,f.Buffs.Resolver.GetFinalStat(Card(3,type:CardType.Skill),CardStatType.DiscardCount)); });
        Test("Specific instance binding cannot be missing", () => Throws<ArgumentException>(()=>CardModifierScope.ForCard(0,0)));
        Test("OnAdd mounts before immediate registration and merge never repeats it", () => { using var f=new Fixture(); var payload=Payload(); var data=BuffDefinition(new[]{payload}); var first=data.CreateRuntime(0,0); f.Buffs.AddBuff(first,BuffScope.Battle); Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); f.Buffs.AddBuff(data.CreateRuntime(0,0),BuffScope.Battle); Equal(1,f.Buffs.GetBuffs(0).Count); Equal(2,first.TickResponder.Remaining); Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); });
        Test("Merge keeps Every progress", () => { using var f=new Fixture(); var data=BuffDefinition(Array.Empty<IEffect>()); data.TickResponder.Every=2; var first=data.CreateRuntime(0,0); f.Buffs.AddBuff(first,BuffScope.Battle); var evt=new CardPlayedEvent{PlayerId=0,UsedModifierSourceIds=new[]{first.InstanceId}}; f.Buffs.ConsumeUsedSources(evt)(); f.Buffs.AddBuff(data.CreateRuntime(0,0),BuffScope.Battle); f.Buffs.ConsumeUsedSources(evt)(); Equal(1,first.TickResponder.Remaining); });
        Test("All removal paths clear source rules", () => { foreach(int path in new[]{0,1,2,3,4}) { using var f=new Fixture(); var b=f.RegisterNext(); switch(path) { case 0:f.Buffs.RemoveBuff(b);break;case 1:f.Buffs.ClearScope(BuffScope.Battle);break;case 2:f.Buffs.ClearAll();break;case 3:f.Buffs.ConsumeUsedSources(new CardPlayedEvent{PlayerId=0,UsedModifierSourceIds=new[]{b.InstanceId}})();break;case 4:f.Buffs.Dispose();break;} Check(!f.Buffs.IsSourceActive(b.InstanceId)); Equal(3,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); } });
        Test("Scope clear retains Run rules and container identity", () => { using var f=new Fixture(); var container=f.Buffs.GetOrCreateContainer(0); var b=f.Attach(scope:BuffScope.Run); f.Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1)}); f.RegisterNext(); f.Buffs.ClearScope(BuffScope.Battle); Check(ReferenceEquals(container,f.Buffs.GetOrCreateContainer(0))); Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount)); });
        Test("Late AddModifier action cannot resurrect removed source", () => { using var f=new Fixture(); var b=f.Attach(); var action=new AddModifierAction(f.Buffs,new EffectSourceContext(b.InstanceId,0,0,0),CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1)}); f.Buffs.RemoveBuff(b); Check(!action.Validate(f.Game)); Equal(GameActionResult.Kind.Failed,action.ExecuteAsync(f.Game).GetAwaiter().GetResult().ResultKind); });
        Test("Old Run source ids never alias a new Run", () => { using var a=new Fixture(); var source=a.Attach(); a.Buffs.Dispose(); using var b=new Fixture(); var next=b.Attach(); Check(source.InstanceId!=next.InstanceId && !b.Buffs.IsSourceActive(source.InstanceId)); });
        Test("Cancel and failed prepare never consume sources", () => { using var f=new Fixture(); var source=f.RegisterNext(); var ctx=f.Context(Card(3,30)); ctx.Payment.Cancel(); Check(!f.Costs.TryPreparePayment(ctx,out _)); Equal(1,source.TickResponder.Remaining); Equal(25,f.Run.CurrentHp); });
        Test("Source replacement with identical price invalidates existing context", () => { using var f=new Fixture(); var first=f.RegisterNext(); f.RegisterNext(); var ctx=f.Context(Card(0)); f.Buffs.RemoveBuff(first); Check(!f.Costs.TryPreparePayment(ctx,out _)); });
        Test("Context initializes cost once and preview leaves it independent", () => { using var f=new Fixture(); var ctx=f.Context(Card(0)); Throws<InvalidOperationException>(()=>ctx.InitializeCost(f.Buffs.Resolver)); var original=ctx.ResolvedCost; f.Buffs.Resolver.GetFinalStat(ctx.PlayedCard,CardStatType.DiscardCount); Check(ReferenceEquals(original,ctx.ResolvedCost)); });
        Test("N=0 ignores suits but still pays actual HP", () => { using var f=new Fixture(); var ctx=f.Context(Card(0,7,new[]{CardSuit.Red,CardSuit.Red})); Check(f.Costs.TryPreparePayment(ctx,out var p)); f.Costs.ApplyPayment(p); Equal(18,f.Run.CurrentHp); Equal(0,ctx.Payment.ReservedIds.Count); });
        Test("HP can be paid exactly to zero", () => { using var f=new Fixture(); var ctx=f.Context(Card(0,25)); Check(f.Costs.TryPreparePayment(ctx,out var p)); f.Costs.ApplyPayment(p); Equal(0,f.Run.CurrentHp); });
        Test("N<M can choose later original slots", () => CheckPayment(1,new[]{CardSuit.Red,CardSuit.Blue},new[]{CardSuit.Blue},true));
        Test("N=M matches all slots with repeated suits", () => CheckPayment(2,new[]{CardSuit.Red,CardSuit.Red},new[]{CardSuit.Red,CardSuit.Red},true));
        Test("Repeated slots reject mismatched second card", () => CheckPayment(2,new[]{CardSuit.Red,CardSuit.Red},new[]{CardSuit.Red,CardSuit.Blue},false));
        Test("N>M preserves all slots then allows arbitrary extra", () => CheckPayment(3,new[]{CardSuit.Red,CardSuit.Blue},new[]{CardSuit.Red,CardSuit.Blue,CardSuit.Green},true));
        Test("Dual-suit card can fill only one slot", () => CheckPayment(2,new[]{CardSuit.Red,CardSuit.Blue},new[]{CardSuit.Red|CardSuit.Blue,CardSuit.Green},false));
        Test("Silver substitutes one slot", () => CheckPayment(2,new[]{CardSuit.Red,CardSuit.Blue},new[]{CardSuit.Silver,CardSuit.Blue},true));
        Test("Augmenting match avoids greedy dual-suit failure", () => CheckPayment(2,new[]{CardSuit.Red,CardSuit.Blue},new[]{CardSuit.Red|CardSuit.Blue,CardSuit.Red},true));
        Test("Candidate must remain completable", () => { using var f=new Fixture(); var ctx=f.Context(Card(2,0,new[]{CardSuit.Red,CardSuit.Blue})); var red=Card(0,suit:CardSuit.Red); var green=Card(0,suit:CardSuit.Green); f.Hand.AddRange(new[]{red,green}); Check(!f.Costs.CanCompletePayment(ctx,Array.Empty<int>(),red.CardId)); var blue=Card(0,suit:CardSuit.Blue); f.Hand.Add(blue); Check(f.Costs.CanCompletePayment(ctx,Array.Empty<int>(),red.CardId)); Check(!f.Costs.CanCompletePayment(ctx,Array.Empty<int>(),green.CardId)); });
        Test("Exact count duplicates self wrong owner wrong zone rejected", () => { using var f=new Fixture(); var ctx=f.Context(Card(2)); var a=Card(0); var b=Card(0); f.Hand.AddRange(new[]{a,b}); foreach(var ids in new[]{new[]{a.CardId},new[]{a.CardId,a.CardId},new[]{ctx.PlayedCard.CardId,a.CardId}}) {ctx.Payment.Reserve(ids);Check(!f.Costs.ValidatePayment(ctx));} ctx.Payment.Reserve(new[]{a.CardId,b.CardId}); Check(f.Costs.ValidatePayment(ctx)); b.OwnerPlayerId=1; Check(!f.Costs.ValidatePayment(ctx)); b.OwnerPlayerId=0;b.CurrentZone=CardZone.Deck;Check(!f.Costs.ValidatePayment(ctx)); });
        Test("Matching preview and payment agree exhaustively on small hands", () => { using var f=new Fixture(); foreach(var suits in new[]{new[]{CardSuit.Red,CardSuit.Blue},new[]{CardSuit.Red,CardSuit.Red}}) for(int n=0;n<=3;n++) { var cards=new[]{Card(0,suit:CardSuit.Red),Card(0,suit:CardSuit.Blue|CardSuit.Red),Card(0,suit:CardSuit.Silver)}; bool exists=false; for(int mask=0;mask<8;mask++){var ids=cards.Where((c,i)=>(mask&(1<<i))!=0).Select(c=>c.CardId).ToArray(); exists |= CostSystem.ValidatePayment(n,suits,cards,ids,-1,0);} Check(exists==CostSystem.CanPlay(n,0,suits,cards,25,-1,0)); } });
        Test("Both responders fire once before source unload, final effect survives", () => { using var f=new Fixture(); var trace=new List<string>(); var data=BuffDefinition(new[]{new TraceEffect(trace,"last")}); data.TriggerResponder=Responder(BuffEvent.CardPlayed,1); var b=data.CreateRuntime(0,0); f.Buffs.AddBuff(b,BuffScope.Battle); f.Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1)}); var ctx=f.Context(Card(0)); var evt=Played(ctx); var notify=f.Buffs.ConsumeUsedSources(evt); Check(!f.Buffs.IsSourceActive(b.InstanceId)); Equal(0,trace.Count); notify(); Equal("last",string.Join(",",trace)); f.Buffs.Dispatch(BuffEvent.CardPlayed,evt); Equal(1,trace.Count); });
        Test("CardPlayed notification does not advance the same Every twice", () => { using var f=new Fixture(); var data=BuffDefinition(Array.Empty<IEffect>()); data.TickResponder.Every=2; var b=data.CreateRuntime(0,0); f.Buffs.AddBuff(b,BuffScope.Battle); var evt=new CardPlayedEvent{PlayerId=0,UsedModifierSourceIds=new[]{b.InstanceId},ProcessedBy=f.Buffs}; f.Buffs.ConsumeUsedSources(evt)(); f.Buffs.Dispatch(BuffEvent.CardPlayed,evt); Equal(1,b.TickResponder.Remaining); f.Buffs.ConsumeUsedSources(evt)(); Check(!f.Buffs.IsSourceActive(b.InstanceId)); });
        Test("Wrong player/type/unused events do not tick sources", () => { using var f=new Fixture(); var b=f.RegisterNext(); b.TickResponder.FilterCardType=true;b.TickResponder.RequiredCardType=CardType.Attack; foreach(var e in new[]{new CardPlayedEvent{PlayerId=1,CardType=CardType.Attack,UsedModifierSourceIds=new[]{b.InstanceId}},new CardPlayedEvent{PlayerId=0,CardType=CardType.Skill,UsedModifierSourceIds=new[]{b.InstanceId}},new CardPlayedEvent{PlayerId=0,CardType=CardType.Attack,UsedModifierSourceIds=Array.Empty<long>()}}) f.Buffs.ConsumeUsedSources(e)();Equal(1,b.TickResponder.Remaining); });
        Test("Submission collects reactions in order before card effects", () => { using var f=new Fixture(); var trace=new List<string>(); f.Queue.BeginSubmission(); f.Queue.InsertFrontBatch(new[]{new TraceAction(trace,"payment")}); f.Queue.InsertFrontBatch(new[]{new TraceAction(trace,"played")}); f.Queue.Enqueue(new TraceAction(trace,"card")); Equal(0,trace.Count); f.Queue.EndSubmission(); Equal("payment,played,card",string.Join(",",trace)); });
        Test("CardPlayer failed payment stops without moving card or consuming source", () => {using var f=new Fixture();var source=f.RegisterNext();var ctx=f.Context(Card(3));var player=f.Player(out var view);Check(!Commit(player,ctx,view,f));Equal(CardZone.Hand,ctx.PlayedCard.CurrentZone);Equal(0,f.Cards.PlayedCount);Equal(1,source.TickResponder.Remaining);Equal(25,f.Run.CurrentHp);});
        Test("CardPlayer commits once before animation and notifications see consistent state", () => {using var f=new Fixture();var source=f.RegisterNext();var ctx=f.Context(Card(2,7));var pay=Card(0);f.Hand.Add(pay);ctx.Payment.Reserve(new[]{pay.CardId});var player=f.Player(out var view);var binding=new EventBinding<CardZoneChangedEvent>(_=>{Equal(CardZone.Played,ctx.PlayedCard.CurrentZone);Equal(CardZone.Discard,pay.CurrentZone);Equal(18,f.Run.CurrentHp);Check(!f.Buffs.IsSourceActive(source.InstanceId));});EventBus<CardZoneChangedEvent>.Subscribe(binding);try{Check(Commit(player,ctx,view,f));}finally{EventBus<CardZoneChangedEvent>.Unsubscribe(binding);}Equal(1,f.Cards.PlayedCount);Check(ctx.IsCommitted);Check(!Commit(player,ctx,view,f));Equal(18,f.Run.CurrentHp);Check(view.AnimationCallback!=null);});
        Test("CardPlayer reacts to changed fees by cancelling before any resource changes", () => {using var f=new Fixture();var ctx=f.Context(Card(0,3));f.Register(Rule(ModifierOperation.Add,1));var player=f.Player(out var view);Check(!Commit(player,ctx,view,f));Equal(25,f.Run.CurrentHp);Equal(CardZone.Hand,ctx.PlayedCard.CurrentZone);});
        Test("CardPlayer frees submission gate after animation exception", () => {using var f=new Fixture();var ctx=f.Context(Card(0));var player=f.Player(out var view);view.FailAnimation=true;Throws<TargetInvocationException>(()=>Commit(player,ctx,view,f));Check(ctx.IsCommitted && !f.Queue.IsCollectingSubmission && !player.IsBusy);});
        Test("Throwing notification listener cannot swallow a committed card effect", () => {using var f=new Fixture();var trace=new List<string>();var template=Template(0,0,Array.Empty<CardSuit>());Set(template,"_effects",new List<IEffect>{new TraceEffect(trace,"card")});var ctx=f.Context(new CardModel(template){CardId=++_id,CurrentZone=CardZone.Hand,OwnerPlayerId=0});var player=f.Player(out var view);var binding=new EventBinding<CardPlayedEvent>(_=>throw new Exception("subscriber failed"));EventBus<CardPlayedEvent>.Subscribe(binding);try{Commit(player,ctx,view,f);}catch(TargetInvocationException){}finally{EventBus<CardPlayedEvent>.Unsubscribe(binding);}Equal("card",string.Join(",",trace));Check(!f.Queue.IsCollectingSubmission);});
        Test("No legal movement destination rejects before HP or source consumption", () => {using var f=new Fixture();var source=f.RegisterNext();var move=new MoveCorePayload();Set(Field(move,"_targetSpec"),"_targetType",Gameplay.Target.TargetType.SelfCore);Set(Field(move,"_targetSpec"),"_selectionMode",SelectionMode.Targeted);var data=Template(0,3,Array.Empty<CardSuit>());Set(data,"_effects",new List<IEffect>{move});var ctx=f.Context(new CardModel(data){CardId=++_id,OwnerPlayerId=0,CurrentZone=CardZone.Hand});var node=new Gameplay.Data.Node.NodeModel{NodeId=1};node.Cores.Add(new Gameplay.Data.Node.CoreInfo{CoreId=10,OwnerPlayerId=0,IsReal=true});f.Battle.BattlefieldModel.NodeModels.Add(node);Gameplay.Target.TargetResolver.Universe.Add(10);ctx.StepResults.Add(new Gameplay.Target.TargetResult{Source=new Gameplay.Card.Runtime.CardTargetSource(0,move.TargetSpec,null),TargetIds=new[]{10}});var player=f.Player(out var view);Check(!Commit(player,ctx,view,f));Equal(25,f.Run.CurrentHp);Equal(1,source.TickResponder.Remaining);Equal(0,RandomManager.Instance.Calls);});
        Test("Missing random targets rejects before payment without drawing RNG", () => {using var f=new Fixture();var effect=new TraceEffect(new List<string>(),"card");Set(Field(effect,"_targetSpec"),"_targetType",Gameplay.Target.TargetType.AnyNode);Set(Field(effect,"_targetSpec"),"_selectionMode",SelectionMode.Random);Set(Field(effect,"_targetSpec"),"_targetCount",2);var data=Template(0,3,Array.Empty<CardSuit>());Set(data,"_effects",new List<IEffect>{effect});var ctx=f.Context(new CardModel(data){CardId=++_id,OwnerPlayerId=0,CurrentZone=CardZone.Hand});Gameplay.Target.TargetResolver.Universe.Add(1);var player=f.Player(out var view);Check(!Commit(player,ctx,view,f));Equal(25,f.Run.CurrentHp);Equal(0,RandomManager.Instance.Calls);});
        Test("Standard Buff events still route when Resources mapping is absent", () => {using var f=new Fixture();var data=BuffDefinition(Array.Empty<IEffect>());data.TickResponder.Event=BuffEvent.PlayerTurnEnded;var b=data.CreateRuntime(0,0);f.Buffs.AddBuff(b,BuffScope.Battle);EventBus<PlayerTurnEndedEvent>.Publish(new PlayerTurnEndedEvent());Check(!f.Buffs.IsSourceActive(b.InstanceId));});
        Test("Run HP initializes once and belongs to the registered player", () => {using var f=new Fixture();Check(f.Run.TryGetCurrentHp(0,out var hp));Equal(25,hp);Check(!f.Run.TryGetCurrentHp(1,out _));f.Run.ApplyHpCost(0,7);f.Run.InitializePlayer(0);Equal(18,f.Run.CurrentHp);});
        Test("Player initialization reuses Run buff container and HP", () => {using var f=new Fixture();var player=new Gameplay.Player.PlayerController();player.Initialize(0);var container=Field(player,"_buffContainer");var b=f.RegisterNext();f.Run.ApplyHpCost(0,3);player.Initialize(0);Check(ReferenceEquals(container,Field(player,"_buffContainer")));Check(f.Buffs.IsSourceActive(b.InstanceId));Equal(22,f.Run.CurrentHp);});
        Test("Rebuilt enemy controller reuses existing Run container", () => {using var f=new Fixture();for(int i=0;i<2;i++){var enemy=new Gameplay.Enemy.EnemyAI.EnemyController();Set(enemy,"_data",new Data.Enemy.EnemyAIDataSo());Check((bool)FindMethod(enemy.GetType(),"TryBuildRuntime").Invoke(enemy,Array.Empty<object>()));f.Buffs.ClearScope(BuffScope.Battle);}});
        Test("Asynchronous queue completion emits availability refresh", () => {using var f=new Fixture();var states=new List<bool>();var binding=new EventBinding<CardPlayStateChangedEvent>(_=>states.Add(f.Queue.IsRunning));EventBus<CardPlayStateChangedEvent>.Subscribe(binding);try{var action=new DelayedAction();f.Queue.Enqueue(action);Check(f.Queue.IsRunning);action.Complete();Check(System.Threading.SpinWait.SpinUntil(()=>!f.Queue.IsRunning,1000));Equal("True,False",string.Join(",",states));}finally{EventBus<CardPlayStateChangedEvent>.Unsubscribe(binding);}});
        Test("Positive final multiplication underflow never becomes free", () => {using var f=new Fixture();f.Register(Enumerable.Repeat<IModifier>(Rule(ModifierOperation.Mul,float.Epsilon),7).Append(Rule(ModifierOperation.Add,float.Epsilon)).ToArray());Throws<OverflowException>(()=>f.Buffs.Resolver.GetFinalStat(Card(0),CardStatType.DiscardCount));});
        Test("Owner-independent carrier rules keep prior cross-owner merge policy", () => {using var f=new Fixture();var data=BuffDefinition(new[]{Payload()});f.Buffs.AddBuff(data.CreateRuntime(0,0),BuffScope.Battle);f.Buffs.AddBuff(data.CreateRuntime(0,1),BuffScope.Battle);Equal(1,f.Buffs.GetBuffs(0).Count);Equal(2,f.Buffs.GetBuffs(0)[0].TickResponder.Remaining);});
        Test("Full card AddBuff to OnAdd Modifier pipeline grants next play only", () => {using var f=new Fixture();var definition=BuffDefinition(new[]{Payload()});var add=new AddBuffPayload();Set(add,"_buff",definition);Set(Field(add,"_targetSpec"),"_targetType",Gameplay.Target.TargetType.SelfPlayer);var data=Template(0,0,Array.Empty<CardSuit>());Set(data,"_effects",new List<IEffect>{add});var grant=f.Context(new CardModel(data){CardId=++_id,OwnerPlayerId=0,CurrentZone=CardZone.Hand});var player=f.Player(out var view);Check(Commit(player,grant,view,f));Equal(1,f.Buffs.GetBuffs(0).Count);var source=f.Buffs.GetBuffs(0)[0];Equal(1,source.TickResponder.Remaining);Equal(2,f.Buffs.Resolver.GetFinalStat(Card(3),CardStatType.DiscardCount));var next=f.Context(Card(0));Check(Commit(player,next,view,f));Check(!f.Buffs.IsSourceActive(source.InstanceId));});
        Test("AddBuff uses explicit grantor instead of local player", () => {using var f=new Fixture();var add=new AddBuffPayload();Set(add,"_buff",BuffDefinition(new[]{Payload()}));var action=add.Build(new[]{0},new EffectSourceContext(0,1,1,0));action.ExecuteAsync(f.Game).GetAwaiter().GetResult();Equal(1,f.Buffs.GetBuffs(0)[0].OwnerPlayerId);});
        Test("Owner-dependent effects never merge different grantors", () => {using var f=new Fixture();var nested=new AddBuffPayload();Set(nested,"_buff",BuffDefinition(Array.Empty<IEffect>()));Set(Field(nested,"_targetSpec"),"_targetType",Gameplay.Target.TargetType.SelfCarrier);var data=BuffDefinition(new[]{nested});f.Buffs.AddBuff(data.CreateRuntime(0,0),BuffScope.Battle);f.Buffs.AddBuff(data.CreateRuntime(0,1),BuffScope.Battle);Equal(2,f.Buffs.GetBuffs(0).Count(b=>ReferenceEquals(b.Data,data)));});
        Test("Candidates are not completable when actual HP became insufficient", () => {using var f=new Fixture();var ctx=f.Context(Card(1,7));var pay=Card(0);f.Hand.Add(pay);f.Run.ApplyHpCost(0,20);Check(!f.Costs.CanCompletePayment(ctx,Array.Empty<int>(),pay.CardId));});
        Test("Ember exactly equal to configured cost retrieves the original instance", () => {
            using var f=new Fixture(); using var ember=new Gameplay.Battle.EmberManager();
            ember.RetrieveCost=2; EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent());
            var a=Card(0); var b=Card(0); f.Hand.AddRange(new[]{a,b}); Check(f.Cards.ConsumeCards(new[]{a.CardId,b.CardId}));
            Check(ember.CanRetrieve && ember.TryRetrieve(a.CardId)); Equal(0,ember.Ember);
            Check(ReferenceEquals(a,f.Cards.HandModels.Single(c=>c.CardId==a.CardId))); Equal(CardZone.Hand,a.CurrentZone);
            Check(!ember.TryRetrieve(a.CardId)); Equal(0,ember.Ember);
        });
        Test("Ember insufficient funds and outside turn leave cards and funds unchanged", () => {
            using var f=new Fixture(); using var ember=new Gameplay.Battle.EmberManager();
            var card=Card(0); f.Hand.Add(card); Check(f.Cards.ConsumeCards(new[]{card.CardId}));
            ember.RetrieveCost=1; Check(!ember.CanRetrieve && !ember.TryRetrieve(card.CardId)); Equal(1,ember.Ember);
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent()); ember.RetrieveCost=2;
            Check(!ember.CanRetrieve && !ember.TryRetrieve(card.CardId)); Equal(CardZone.Discard,card.CurrentZone); Equal(1,ember.Ember);
        });
        Test("Ember runtime cost changes control both eligibility and payment", () => {
            using var f=new Fixture(); using var ember=new Gameplay.Battle.EmberManager();
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent()); var card=Card(0); f.Hand.Add(card); Check(f.Cards.ConsumeCards(new[]{card.CardId}));
            Check(!ember.CanRetrieve); ember.RetrieveCost=1; Check(ember.CanRetrieve && ember.TryRetrieve(card.CardId)); Equal(0,ember.Ember);
            ember.RetrieveCost=-3; Equal(1,ember.RetrieveCost);
        });
        Test("Ember failed stale selection and full hand never pay", () => {
            using var f=new Fixture(); using var ember=new Gameplay.Battle.EmberManager(); ember.RetrieveCost=1;
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent()); var card=Card(0); f.Hand.Add(card); Check(f.Cards.ConsumeCards(new[]{card.CardId}));
            Check(!ember.TryRetrieve(-1)); Equal(1,ember.Ember);
            while(f.Hand.Count<f.Cards.MaxHandSize) f.Hand.Add(Card(0));
            Check(!ember.TryRetrieve(card.CardId)); Equal(1,ember.Ember); Equal(CardZone.Discard,card.CurrentZone);
        });
        Test("Ember event reentry cannot spend the same balance twice", () => {
            using var f=new Fixture(); using var ember=new Gameplay.Battle.EmberManager(); ember.RetrieveCost=2;
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent()); var a=Card(0); var b=Card(0); f.Hand.AddRange(new[]{a,b}); Check(f.Cards.ConsumeCards(new[]{a.CardId,b.CardId}));
            bool reentered=false; var binding=new EventBinding<CardZoneChangedEvent>(e=>{if(e.ToZone==CardZone.Hand) reentered=ember.TryRetrieve(b.CardId);}); EventBus<CardZoneChangedEvent>.Subscribe(binding);
            try { Check(ember.TryRetrieve(a.CardId)); Check(!reentered); Equal(0,ember.Ember); Equal(CardZone.Discard,b.CurrentZone); }
            finally { EventBus<CardZoneChangedEvent>.Unsubscribe(binding); }
        });
        Test("Ember cancellation by turn end cannot retrieve or pay", () => {
            using var f=new Fixture(); using var ember=new Gameplay.Battle.EmberManager(); ember.RetrieveCost=1;
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent()); var card=Card(0); f.Hand.Add(card); Check(f.Cards.ConsumeCards(new[]{card.CardId}));
            EventBus<PlayerTurnEndedEvent>.Publish(new PlayerTurnEndedEvent()); Check(!ember.CanRetrieve && !ember.TryRetrieve(card.CardId)); Equal(1,ember.Ember);
        });
        Test("Selection panel snapshots candidates and forwards selected instance id", () => {
            var panel=new Gameplay.Card.CardUIShowPanel.CardUIShowPanelController(); var view=new Gameplay.Card.CardUIShowPanel.CardUIShowPanelView();
            Set(panel,"_view",view); Set(panel,"_visualRoot",new UnityEngine.GameObject()); InvokeLifecycle(panel,"Awake");
            var cards=new List<CardModel>{Card(0)}; int chosen=0; panel.Open(cards,id=>chosen=id); cards.Clear();
            Equal(1,view.Cards.Count); view.Selection(view.Cards[0].CardId); Equal(view.Cards[0].CardId,chosen);
            panel.Close(); InvokeLifecycle(panel,"OnDestroy");
        });
        Test("Panel close invalidates stale callbacks and ordinary browsing stays read only", () => {
            var panel=new Gameplay.Card.CardUIShowPanel.CardUIShowPanelController(); var view=new Gameplay.Card.CardUIShowPanel.CardUIShowPanelView();
            var root=new UnityEngine.GameObject(); root.SetActive(false); Set(panel,"_view",view); Set(panel,"_visualRoot",root); InvokeLifecycle(panel,"Awake");
            int clicks=0,closed=0; panel.Closed+=()=>closed++; var cards=new[]{Card(0)};
            panel.Open(cards,_=>clicks++); var old=view.Selection; panel.Close(); panel.Close(); old(cards[0].CardId); Equal(0,clicks); Equal(1,closed);
            panel.Open(cards); old(cards[0].CardId); Equal(0,clicks); Check(view.Selection==null); panel.Close(); InvokeLifecycle(panel,"OnDestroy");
        });
        Test("Card grid left click selects its bound id while right click and browsing do nothing", () => {
            var view=GridCard(Card(0)); int clicks=0,selected=0;
            view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left});
            view.SetSelectionHandler(id=>{clicks++;selected=id;});
            view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Right});
            view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Middle}); Equal(0,clicks);
            view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left}); Equal(1,clicks); Equal(view.CardId,selected);
        });
        Test("Recycled card grid clears callbacks and resets hover scale before reuse", () => {
            var view=GridCard(Card(0)); int oldClicks=0,newId=0,newClicks=0; view.SetSelectionHandler(_=>oldClicks++);
            view.transform.localScale=new UnityEngine.Vector3(1.5f,1.5f,1.5f); view.ResetInteraction();
            Equal(1f,view.transform.localScale.x); view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left}); Equal(0,oldClicks);
            var next=Card(0); view.ApplyCardData(next); view.SetSelectionHandler(id=>{newId=id;newClicks++;});
            view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left}); Equal(next.CardId,newId); Equal(0,oldClicks);
            InvokeLifecycle(view,"OnDisable"); view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left}); Equal(0,oldClicks); Equal(1,newClicks);
        });
        Test("Actual card click through panel moves original discard into hand and pays once", () => {
            using var f=new Fixture(); using var ember=new Gameplay.Battle.EmberManager(); ember.RetrieveCost=1;
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent()); var card=Card(0); f.Hand.Add(card); Check(f.Cards.ConsumeCards(new[]{card.CardId}));
            var panel=new Gameplay.Card.CardUIShowPanel.CardUIShowPanelController(); var grid=new Gameplay.Card.CardUIShowPanel.CardUIShowPanelView();
            Set(panel,"_view",grid); Set(panel,"_visualRoot",new UnityEngine.GameObject()); InvokeLifecycle(panel,"Awake");
            panel.Open(f.Cards.DiscardModels,id=>{if(ember.TryRetrieve(id))panel.Close();}); var view=GridCard(card); view.SetSelectionHandler(grid.Selection);
            view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left});
            Check(!panel.IsOpen); Equal(0,ember.Ember); Check(f.Cards.HandModels.Contains(card)); Equal(0,f.Cards.DiscardCount);
            view.OnPointerClick(new(){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left}); Equal(0,ember.Ember); InvokeLifecycle(panel,"OnDestroy");
        });
        Test("Same template core bindings never merge or cross-clean",()=>{
            using var f=new Fixture();var trace=new List<string>();var data=BuffDefinition(new[]{new TraceEffect(trace,"death")});
            data.TriggerResponder=Responder(BuffEvent.NodeDestroyed,0);data.TickResponder=Responder(BuffEvent.NodeDestroyed,1);
            var a=data.CreateRuntime(0,0,91);var b=data.CreateRuntime(0,0,92);f.Buffs.AddBuff(a,BuffScope.Battle);f.Buffs.AddBuff(b,BuffScope.Battle);
            Equal(2,f.Buffs.GetBuffs(0).Count);Check(a.InstanceId!=b.InstanceId);f.Queue.BeginSubmission();
            f.Buffs.Dispatch(BuffEvent.NodeDestroyed,new NodeDestroyedEvent{NodeId=17,DestroyedCores=new[]{new Gameplay.Data.Node.CoreInfo{CoreId=91}}});
            Check(!f.Buffs.IsSourceActive(a.InstanceId)&&f.Buffs.IsSourceActive(b.InstanceId));Equal(0,trace.Count);f.Queue.EndSubmission();Equal("death",string.Join(",",trace));
            Check(data.TriggerResponder.Remaining==0&&data.TickResponder.Remaining==1);
        });
        Test("Bound turn effects only match carrier player and stop on removal",()=>{
            using var f=new Fixture();var trace=new List<string>();var data=BuffDefinition(new[]{new TraceEffect(trace,"turn")});data.TriggerResponder=Responder(BuffEvent.PlayerTurnStarted,0);data.TickResponder=null;
            f.Buffs.GetOrCreateContainer(1);var a=data.CreateRuntime(1,0,50);f.Buffs.AddBuff(a,BuffScope.Battle);
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent{PlayerId=0});Equal(0,trace.Count);
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent{PlayerId=1});Equal(1,trace.Count);
            EventBus<CoreRemovedEvent>.Publish(new CoreRemovedEvent{CoreId=50});EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent{PlayerId=1});Equal(1,trace.Count);
        });
        Test("Buff reactions follow registration regardless of priority or instance id",()=>{
            using var f=new Fixture();var trace=new List<string>();foreach(var pair in new[]{("first",-100),("second",100)}){var data=BuffDefinition(new[]{new TraceEffect(trace,pair.Item1)});data.Priority=pair.Item2;data.TriggerResponder=Responder(BuffEvent.PlayerTurnStarted,0);data.TickResponder=null;f.Buffs.AddBuff(data.CreateRuntime(0,0),BuffScope.Battle);}
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent{PlayerId=0});Equal("first,second",string.Join(",",trace));
        });
        Test("One node resolves cores in placement order before buff registration order",()=>{
            using var f=new Fixture();var trace=new List<string>();foreach(var pair in new[]{("second-core",20),("first-core",30)}){var data=BuffDefinition(new[]{new TraceEffect(trace,pair.Item1)});data.TriggerResponder=Responder(BuffEvent.NodeDestroyed,0);data.TickResponder=null;f.Buffs.AddBuff(data.CreateRuntime(0,0,pair.Item2),BuffScope.Battle);}
            EventBus<NodeDestroyedEvent>.Publish(new NodeDestroyedEvent{NodeId=5,DestroyedCores=new[]{new Gameplay.Data.Node.CoreInfo{CoreId=30},new Gameplay.Data.Node.CoreInfo{CoreId=20}}});Equal("first-core,second-core",string.Join(",",trace));
        });
        Test("Opponent-only death filter requires explicit enemy attacker",()=>{
            using var f=new Fixture();var trace=new List<string>();var data=BuffDefinition(new[]{new TraceEffect(trace,"enemy")});data.TriggerResponder=Responder(BuffEvent.NodeDestroyed,0);data.TriggerResponder.OnlyDestroyedByOpponent=true;data.TickResponder=null;f.Buffs.AddBuff(data.CreateRuntime(0,0),BuffScope.Battle);
            foreach(int? attacker in new int?[]{null,0,1})EventBus<NodeDestroyedEvent>.Publish(new NodeDestroyedEvent{NodeId=7,AttackerPlayerId=attacker});Equal("enemy",string.Join(",",trace));
        });
        Console.WriteLine($"{_passed} passed; {_failed} failed");
        if(_failed>0) Environment.Exit(1);
    }
    static void InvokeLifecycle(object instance,string method) => FindMethod(instance.GetType(),method).Invoke(instance,Array.Empty<object>());
    static Gameplay.Card.CardUIShowPanel.CardUIView GridCard(CardModel card)
    {var view=new Gameplay.Card.CardUIShowPanel.CardUIView();Set(view,"_costGems",new List<UnityEngine.UI.Image>());Set(view,"_suitGems",new List<UnityEngine.UI.Image>());view.ApplyCardData(card);return view;}
    static MethodInfo FindMethod(Type type,string name) {for(var t=type;t!=null;t=t.BaseType){var method=t.GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance);if(method!=null)return method;}throw new Exception("Missing method "+name);}
    static bool Commit(Gameplay.Card.Runtime.CardPlayer player,ActionContext ctx,CardViewController view,Fixture f) =>
        (bool)typeof(Gameplay.Card.Runtime.CardPlayer).GetMethod("TryCommitPlay",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(player,new object[]{ctx,view,f.Costs,f.Battle,f.Run});
    static BuffResponder Responder(BuffEvent evt,int count,int every=1) { var r=new BuffResponder{Event=evt,Count=count,Every=every};r.Reset();return r; }
    static StatModifier Rule(ModifierOperation op,float value,CardStatType stat=CardStatType.DiscardCount) => new(){Operation=op,Value=value,StatType=stat};
    static FieldInfo FindField(Type type,string name) {for(var t=type;t!=null;t=t.BaseType){var field=t.GetField(name,BindingFlags.NonPublic|BindingFlags.Instance);if(field!=null)return field;}throw new Exception("Missing field "+name);}
    static void Set(object o,string field,object value) => FindField(o.GetType(),field).SetValue(o,value);
    static object Field(object o,string field) => FindField(o.GetType(),field).GetValue(o);
    static CardDataSo Template(int n,int hp,CardSuit[] suits,CardType type=CardType.Attack,CardSuit suit=CardSuit.Red)
    {var data=new CardDataSo();Set(data,"_type",type);Set(data,"_suits",suit);Set(data.Cost,"_discardCount",n);Set(data.Cost,"_hpCost",hp);Set(data.Cost,"_requiredSuits",new List<CardSuit>(suits));return data;}
    static CardModel Card(int n,int hp=0,CardSuit[] suits=null,CardType type=CardType.Attack,CardSuit suit=CardSuit.Red) => new(Template(n,hp,suits??Array.Empty<CardSuit>(),type,suit)){CardId=++_id,OwnerPlayerId=0,CurrentZone=CardZone.Hand};
    static AddModifierPayload Payload() {var p=new AddModifierPayload(); Set(p,"_modifiers",new List<IModifier>{Rule(ModifierOperation.Add,-1)});return p;}
    static BuffDataSo BuffDefinition(IEnumerable<IEffect> effects) => new(){MaxStack=0,Effects=effects.ToList(),TriggerResponder=Responder(BuffEvent.OnAdd,0),TickResponder=new(){Event=BuffEvent.CardPlayed,Count=1,RequireUsedModifierSource=true}};
    static CardPlayedEvent Played(ActionContext ctx) => new(){CardId=ctx.PlayedCard.CardId,PlayerId=ctx.PlayedCard.OwnerPlayerId,CardType=ctx.PlayedCard.Type,UsedModifierSourceIds=ctx.UsedModifierSourceIds,ProcessedBy=RunManager.Instance.BuffManager};
    static void CheckPayment(int n,CardSuit[] suits,CardSuit[] payment,bool expected)
    {var cards=payment.Select(s=>Card(0,suit:s)).ToArray();Equal(expected,CostSystem.ValidatePayment(n,suits,cards,cards.Select(c=>c.CardId).ToArray(),-1,0));}
    static void Test(string name,Action test){try{test();_passed++;Console.WriteLine("PASS "+name);}catch(Exception e){_failed++;Console.WriteLine("FAIL "+name+": "+e.Message);}}
    static void Check(bool result){if(!result)throw new Exception("Assertion failed");}
    static void Equal<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}");}
    static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    sealed class Fixture:IDisposable
    {
        public BuffManager Buffs; public RunManager Run=new(); public CardManager Cards=new();
        public List<CardModel> Hand => (List<CardModel>)Field(Cards,"_hand");
        public GameContext Game=new(); public ActionQueue Queue;
        public CostSystem Costs;
        public BattleManager Battle;
        public Fixture()
        {
            Gameplay.Target.TargetResolver.Universe.Clear();Gameplay.Data.BoardGeometry.Neighbors.Clear();RandomManager.Instance.Calls=0;
            InvokeLifecycle(Run,"Awake");Run.InitializePlayer(0);Buffs=Run.BuffManager;Buffs.GetOrCreateContainer(0);
            var config=new CardManagerConfig();Set(Cards,"_config",config);InvokeLifecycle(Cards,"Awake");
            Queue=new ActionQueue(Game,_=>false);Buffs.SetQueue(Queue);Costs=new CostSystem(Cards,Run,Buffs.Resolver);
            Battle=new BattleManager{ActionQueue=Queue};BattleManager.Instance=Battle;
        }

        public BuffRuntime Attach(BuffScope scope=BuffScope.Battle){var data=BuffDefinition(Array.Empty<IEffect>());data.TickResponder.Count=0;data.TickResponder.RequireUsedModifierSource=false;var b=data.CreateRuntime(0,0);Buffs.AddBuff(b,scope);return b;}
        public BuffRuntime Register(params IModifier[] rules){var b=Attach();Check(Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),rules));return b;}
        public BuffRuntime RegisterNext(){var data=BuffDefinition(Array.Empty<IEffect>());var b=data.CreateRuntime(0,0);Buffs.AddBuff(b,BuffScope.Battle);Check(Buffs.Modifiers.RegisterBatch(b.InstanceId,0,CardModifierScope.ForPlayer(0),new[]{Rule(ModifierOperation.Add,-1)}));return b;}
        public ActionContext Context(CardModel card){Hand.Add(card);var ctx=new ActionContext{PlayedCard=card};ctx.InitializeCost(Buffs.Resolver);return ctx;}
        public Gameplay.Card.Runtime.CardPlayer Player(out CardViewController view)
        {var player=new Gameplay.Card.Runtime.CardPlayer();var hand=new HandView();Set(player,"_handView",hand);view=hand.View;return player;}
        public void Dispose(){InvokeLifecycle(Cards,"OnDestroy");InvokeLifecycle(Run,"OnDestroy");}
    }
    [Serializable] sealed class TraceEffect:EffectPayload
    {readonly List<string> _trace;readonly string _name;public TraceEffect(List<string> trace,string name){_trace=trace;_name=name;} public override IGameAction Build(IReadOnlyList<int> ids,EffectSourceContext source)=>new TraceAction(_trace,_name);}
    sealed class DelayedAction:GameAction
    {
        readonly System.Threading.Tasks.TaskCompletionSource<GameActionResult> _completion=new();
        public void Complete()=>_completion.SetResult(new GameActionResult(GameActionResult.Kind.Success,"done"));
        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)=>new(){Task=_completion.Task};
    }
    sealed class TraceAction:GameAction
    {readonly List<string> _trace;readonly string _name;public TraceAction(List<string> trace,string name){_trace=trace;_name=name;}public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx){_trace.Add(_name);return UniTask.FromResult(new GameActionResult(GameActionResult.Kind.Success,_name));}}
}
