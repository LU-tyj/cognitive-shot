using System;
using System.Collections.Generic;
using System.Reflection;
using Data.Card;
using Gameplay.Card;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.AddressableAssets;
class Tests {
 static int count;
 static void Check(bool ok){if(!ok)throw new Exception("Assertion failed");}
 static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
 static void Reset()=>typeof(CardDataBase).GetMethod("Reset",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
 static void Test(string name,Action test){Reset();test();count++;Console.WriteLine("PASS "+name);}
 static void Main(){
 Test("Loads Card once and indexes CardId rather than name",()=>{
  int loads=Addressables.Loads;var h=CardDataBase.LoadAsync();CardDataBase.LoadAsync();Check(Addressables.Loads==loads+1 && (string)Addressables.Label=="Card");
  Throws<InvalidOperationException>(()=>CardDataBase.Get("c1"));
  var card=new CardDataSo{CardId="c1",name="Different name"};Addressables.Complete(h,new List<CardDataSo>{card});
  Check(CardDataBase.IsReady && CardDataBase.Get("c1")==card);Throws<KeyNotFoundException>(()=>CardDataBase.Get("Different name"));
 });
 Test("Duplicate ids reject the complete index",()=>{var h=CardDataBase.LoadAsync();Addressables.Complete(h,new List<CardDataSo>{new(){CardId="c1"},new(){CardId="c1"}});Check(CardDataBase.IsDone && !CardDataBase.IsReady && CardDataBase.Error!=null);Throws<InvalidOperationException>(()=>CardDataBase.Get("c1"));});
 Test("Empty ids reject the complete index",()=>{var h=CardDataBase.LoadAsync();Addressables.Complete(h,new List<CardDataSo>{new(){CardId=" "}});Check(!CardDataBase.IsReady && CardDataBase.Error!=null);});
 Test("Failed loads never become ready",()=>{var h=CardDataBase.LoadAsync();Addressables.Complete(h,null,false);Check(CardDataBase.IsDone && !CardDataBase.IsReady && CardDataBase.Error!=null);});
 Test("Reset releases an in-flight database handle",()=>{var h=CardDataBase.LoadAsync();int releases=Addressables.Releases;Reset();Check(!h.IsValid() && Addressables.Releases==releases+1);Addressables.Complete(h,new List<CardDataSo>{new(){CardId="late"}});Check(!CardDataBase.IsReady);});
 Test("Rebinding cannot apply a late previous sprite",()=>{var loader=new CardSpriteLoader();var image=new Image();loader.Bind(image,new AssetReferenceSprite("old"));var old=Addressables.Sprites[^1];loader.Bind(image,new AssetReferenceSprite("new"));var next=Addressables.Sprites[^1];var sprite=new Sprite();Addressables.Complete(next,sprite);Addressables.Complete(old,new Sprite());Check(image.sprite==sprite && image.enabled);loader.Release();Check(image.sprite==null && !image.enabled);});
 Test("Recycling during load ignores late completion",()=>{var loader=new CardSpriteLoader();var image=new Image();loader.Bind(image,new AssetReferenceSprite("icon"));var h=Addressables.Sprites[^1];loader.Release();Addressables.Complete(h,new Sprite());Check(image.sprite==null && !image.enabled && !h.IsValid());loader.Release();});
 Test("Two views own independent loads of the same reference",()=>{var a=new CardSpriteLoader();var b=new CardSpriteLoader();var reference=new AssetReferenceSprite("shared");a.Bind(new Image(),reference);var ha=Addressables.Sprites[^1];var image=new Image();b.Bind(image,reference);var hb=Addressables.Sprites[^1];a.Release();var sprite=new Sprite();Addressables.Complete(hb,sprite);Check(!ha.IsValid() && hb.IsValid() && image.sprite==sprite);b.Release();});
 Test("Failed and missing icons remain hidden",()=>{var loader=new CardSpriteLoader();var image=new Image();loader.Bind(image,new AssetReferenceSprite("icon"));Addressables.Complete(Addressables.Sprites[^1],null,false);Check(image.sprite==null&&!image.enabled);loader.Bind(image,null);Check(image.sprite==null&&!image.enabled);loader.Release();});
 Reset();Console.WriteLine($"{count} passed");
 }
}
