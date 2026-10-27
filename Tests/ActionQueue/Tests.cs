using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gameplay.Battle.ActionQueue;
class Tests {
 static int passed;
 static void Main(){
  Run("Separate event batches remain FIFO",()=>{
   var trace=new List<string>(); var q=Queue();
   q.Enqueue(new Act("root",trace,()=>{q.InsertFrontBatch(new[]{new Act("A",trace)});q.InsertFrontBatch(new[]{new Act("B",trace)});}));
   Equal("root,A,B",trace);
  });
  Run("Children append after existing reactions before normal actions",()=>{
   var trace=new List<string>();var q=Queue();q.BeginSubmission();
   q.Enqueue(new Act("root",trace,()=>q.InsertFrontBatch(new[]{new Act("A",trace,()=>q.InsertFront(new Act("C",trace))),new Act("B",trace)})));
   q.Enqueue(new Act("normal",trace));q.EndSubmission(); Equal("root,A,B,C,normal",trace);
  });
  Run("Submission is atomic and preserves event list order",()=>{
   var trace=new List<string>();var q=Queue();q.BeginSubmission();q.BeginSubmission();
   q.InsertFrontBatch(new[]{new Act("A",trace)});q.InsertFrontBatch(new[]{new Act("B",trace)});q.Enqueue(new Act("normal",trace));q.EndSubmission();Equal("",trace);q.EndSubmission();Equal("A,B,normal",trace);
  });
  Run("Battle ends only after all FIFO reactions have settled",()=>{
   var trace=new List<string>();var q=new ActionQueue(new GameContext(),_=>{trace.Add("settle");return true;});q.BeginSubmission();
   q.Enqueue(new Act("root",trace,()=>q.InsertFrontBatch(new[]{new Act("A",trace,()=>q.InsertFront(new Act("C",trace))),new Act("B",trace)})));q.Enqueue(new Act("normal",trace));q.EndSubmission();Equal("root,A,B,C,settle",trace);
  });
  Run("Chain depth protection terminates an infinite reaction",()=>{
   var trace=new List<string>();var q=Queue();Action spawn=null;spawn=()=>q.InsertFront(new Act("chain",trace,spawn));q.Enqueue(new Act("root",trace,spawn)); if(trace.Count!=ActionQueue.MaxReactionDepth+1)throw new Exception("Unexpected depth count "+trace.Count);
  });
  Run("Clearing a pending reaction does not leave an invalid insertion marker",()=>{
   var trace=new List<string>();var q=Queue();q.Enqueue(new Act("root",trace,()=>{q.InsertFront(new Act("drop",trace));q.Clear();q.InsertFront(new Act("keep",trace));}));Equal("root,keep",trace);
  });
  Run("Skipped last reaction still checks battle boundary",()=>{
   var trace=new List<string>();var q=new ActionQueue(new GameContext(),_=>{trace.Add("settle");return true;});q.BeginSubmission();
   q.Enqueue(new Act("root",trace,()=>q.InsertFrontBatch(new IGameAction[]{new Act("A",trace),new Invalid()})));q.Enqueue(new Act("normal",trace));q.EndSubmission();Equal("root,A,settle",trace);
  });
  Console.WriteLine(passed+" queue checks passed");
 }
 static ActionQueue Queue()=>new(new GameContext(),_=>false);
 static void Equal(string e,List<string> a){var actual=string.Join(",",a);if(e!=actual)throw new Exception("Expected "+e+" actual "+actual);}
 static void Run(string name,Action test){test();passed++;Console.WriteLine("PASS "+name);}
 sealed class Invalid:GameAction { public override bool Validate(GameContext c)=>false; public override UniTask<GameActionResult> ExecuteAsync(GameContext c)=>throw new Exception("Invalid executed"); }
 sealed class Act:GameAction {readonly string name;readonly List<string> trace;readonly Action next; public Act(string n,List<string> t,Action a=null){name=n;trace=t;next=a;} public override UniTask<GameActionResult> ExecuteAsync(GameContext c){trace.Add(name);next?.Invoke();return UniTask.FromResult(new GameActionResult(GameActionResult.Kind.Success,name));}}
}
