using DG.Tweening;
using UnityEngine.InputSystem;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// 卡牌动画与输入工具类。纯 C# 类，由 CardView 持有。
    /// 职责：动画执行（Move / Rotate / Scale）+ 鼠标位置查询。
    /// 不持有任何游戏逻辑，不访问 BattleManager。
    ///
    /// - 通过 GetMouseWorldPosition() 获取鼠标在世界空间中的位置，方便 CardView 在 Update 里实现跟随鼠标的拖动效果。
    /// - 通过 MoveTo() / RotateTo() / ScaleTo() 等方法执行动画，内部自动管理 Tween 的生命周期（Kill 打断），外部只需调用即可。
    /// </summary>
    public class CardHandler
    {
        // ── 引用 ────────────────────────────────────────────────
        private readonly Transform _transform;
        private readonly Camera    _camera;

        // ── 当前运行中的 Tween（用于 Kill 打断） ─────────────────
        private Tween _moveTween;
        private Tween _rotateTween;
        private Tween _scaleTween;

        // ── 全局操作锁 ───────────────────────────────────────────
        // 任意一张卡处于 Hover / Drag / Choosing 时置 true。
        // CardView 监听此值来关闭其他卡的 Collider，
        // 从根源上防止重叠卡牌的射线穿透。
        public static bool IsOperating { get; private set; }

        /// <summary>本实例是否是当前占用全局锁的那张卡。</summary>
        public bool IsThisOperating { get; private set; }

        /// <summary>
        /// 进入 Hover / Drag / Choosing 时传 true，退出时传 false。
        /// 同时维护全局锁和实例标记。
        /// </summary>
        public void SetOperating(bool value)
        {
            IsThisOperating = value;
            IsOperating     = value;
        }

        // ── 构造 ────────────────────────────────────────────────
        /// <param name="transform">卡牌的 Transform</param>
        /// <param name="camera">用于屏幕→世界坐标转换，传 null 则自动取 Camera.main</param>
        public CardHandler(Transform transform, Camera camera = null)
        {
            _transform = transform;
            _camera    = camera != null ? camera : Camera.main;
        }

        // ════════════════════════════════════════════════════════
        //  输入查询
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// 返回鼠标在世界空间中的位置（保持 Z 轴与卡牌一致）。
        /// </summary>
        public Vector3 GetMouseWorldPosition()
        {
            Vector2 screenPos2D = Mouse.current.position.ReadValue();
            Vector3 screenPos   = new Vector3(screenPos2D.x, screenPos2D.y,
                _camera.WorldToScreenPoint(_transform.position).z);
            return _camera.ScreenToWorldPoint(screenPos);
        }

        public static Vector2 GetMouseScreenPosition()
        {
            return Mouse.current.position.ReadValue();
        }

        // ════════════════════════════════════════════════════════
        //  位移
        // ════════════════════════════════════════════════════════

        /// <summary>
        /// 以固定时长移动到目标世界坐标。
        /// </summary>
        /// <param name="target">目标位置（世界空间）</param>
        /// <param name="duration">动画时长（秒）</param>
        /// <param name="ease">缓动曲线，默认 OutQuart</param>
        public void MoveTo(Vector3 target, float duration, Ease ease = Ease.OutQuart)
        {
            _moveTween?.Kill();
            _moveTween = _transform
                .DOMove(target, duration)
                .SetEase(ease);
        }

        // ════════════════════════════════════════════════════════
        //  旋转
        // ════════════════════════════════════════════════════════

        /// <summary>旋转到目标欧拉角（世界空间）。</summary>
        public void RotateTo(Vector3 eulerAngles, float duration, Ease ease = Ease.OutQuart)
        {
            _rotateTween?.Kill();
            _rotateTween = _transform
                .DORotate(eulerAngles, duration)
                .SetEase(ease);
        }

        

        // ════════════════════════════════════════════════════════
        //  缩放
        // ════════════════════════════════════════════════════════

        /// <summary>缩放到目标 localScale。</summary>
        public void ScaleTo(Vector3 targetScale, float duration, Ease ease = Ease.OutBack)
        {
            _scaleTween?.Kill();
            _scaleTween = _transform
                .DOScale(targetScale, duration)
                .SetEase(ease);
        }

        
        // ════════════════════════════════════════════════════════
        //  组合 / 工具
        // ════════════════════════════════════════════════════════
        
        /// <summary>
        /// Kill 所有正在运行的 Tween（状态机切换时调用以避免动画冲突）。
        /// </summary>
        public void KillAll()
        {
            _moveTween?.Kill();
            _rotateTween?.Kill();
            _scaleTween?.Kill();
        }

        /// <summary>
        /// 检查是否有动画正在播放（可用作 FSM transition condition）。
        /// </summary>
        public bool IsAnimating =>
            (_moveTween   != null && _moveTween.IsActive()   && _moveTween.IsPlaying())   ||
            (_rotateTween != null && _rotateTween.IsActive() && _rotateTween.IsPlaying()) ||
            (_scaleTween  != null && _scaleTween.IsActive()  && _scaleTween.IsPlaying());
    }
}