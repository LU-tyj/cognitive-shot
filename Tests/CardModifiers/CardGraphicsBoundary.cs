// Rendering/tween boundary only. Pointer input and callback/reset logic run in the actual CardUIView.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public struct Vector2 { public float x,y; public Vector2(float x,float y) { this.x=x; this.y=y; } }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 one => new(1,1,1);
    }
    public struct Color { public Color(float r,float g,float b,float a=1) {} public static Color white => new(1,1,1); }
    public partial class Transform
    {
        public Vector3 localScale=Vector3.one;
        public void SetParent(Transform parent,bool worldPositionStays) {}
    }
    public class RectTransform:Transform
    {
        public GameObject gameObject=new();
        public Vector2 anchorMin,anchorMax,pivot,anchoredPosition,sizeDelta;
    }
    public partial class GameObject
    {
        public Transform transform=new();
        public GameObject(string name="",params Type[] components) { this.name=name; }
        public T GetComponent<T>() where T:new() => new();
    }
}
namespace UnityEngine.UI
{
    public class Image { public bool enabled=true; public UnityEngine.GameObject gameObject=new(); public UnityEngine.Color color; public UnityEngine.Sprite sprite; }
}
namespace TMPro
{
    public class TMP_FontAsset {}
    public class TMP_Text { public string text; public TMP_FontAsset font; public float fontSize; public UnityEngine.Color color; public bool raycastTarget; }
    public class TextMeshProUGUI:TMP_Text {}
    public static class TMP_Settings { public static TMP_FontAsset defaultFontAsset=new(); }
}
namespace UnityEngine.EventSystems
{
    public class PointerEventData { public enum InputButton {Left,Right,Middle} public InputButton button; public bool dragging; }
    public interface IPointerEnterHandler { void OnPointerEnter(PointerEventData data); }
    public interface IPointerExitHandler { void OnPointerExit(PointerEventData data); }
    public interface IPointerClickHandler { void OnPointerClick(PointerEventData data); }
}
namespace DG.Tweening
{
    public class Tween { public void Kill() {} }
    public static class DOTween { public static Tween To(Func<UnityEngine.Vector3> getter,Action<UnityEngine.Vector3> setter,UnityEngine.Vector3 target,float duration) => new(); }
}
namespace Gameplay.Card
{
    // Formatting belongs to the separate full card view; not part of selection behavior under test.
    public class CardView { public static string FormatCostSummary(int count,int hp,IReadOnlyList<global::Data.Card.CardSuit> suits,int gems) => ""; }
}
