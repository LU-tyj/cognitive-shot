using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Splines;

namespace Util.Tools
{
    /// <summary>
    /// 世界空间贝塞尔箭头。纯 3D，不依赖 Canvas / RectTransform。
    ///
    /// ── 工作原理 ──────────────────────────────────────────────────────
    /// 1. 每帧用起点（卡牌世界坐标）和终点（鼠标世界坐标）构造 4 个控制点。
    /// 2. 将控制点写入内部 <see cref="Spline"/>，通过 SplineUtility.Evaluate
    ///    采样出每个节点的位置和切线方向。
    /// 3. 每个节点是一个持有 SpriteRenderer 的子 GameObject，
    ///    通过位置 + 旋转 + 缩放呈现箭头效果。
    ///
    /// ── 使用方式 ─────────────────────────────────────────────────────
    ///   // 进入 ChoosingState 时：
    ///   BezierArrows.Instance.Show(cardTransform);
    ///
    ///   // 退出 ChoosingState 时：
    ///   BezierArrows.Instance.Hide();
    ///
    /// ── Inspector 配置 ────────────────────────────────────────────────
    ///   • arrowHeadPrefab  — 含 SpriteRenderer 的箭头头部预制体（朝右为0°）
    ///   • arrowNodePrefab  — 含 SpriteRenderer 的节点预制体（朝右为0°）
    ///   • arrowNodeNum     — 节点总数（不含箭头头部），建议 10~20
    ///   • arrowZ           — 箭头在世界空间的 Z 轴深度（置于卡牌前方）
    ///   • arcHeight        — 曲线向上弓起的世界单位高度，建议 1~3
    ///   • scaleFactor      — 基础缩放
    ///   • scaleGrowth      — 节点从尾到头的缩放增长幅度（0 = 均匀）
    /// </summary>
    public class BezierArrows : MonoBehaviour
    {
        // ── Inspector ────────────────────────────────────────────────
        [Header("预制体")]
        [SerializeField] private GameObject arrowHeadPrefab;
        [SerializeField] private GameObject arrowNodePrefab;

        [Header("节点数量")]
        [SerializeField] [Range(4, 40)] private int arrowNodeNum = 12;

        [Header("空间参数")]
        [Tooltip("箭头在世界空间的固定 Z 深度（摄像机朝 -Z 时，值越小越靠前）")]
        [SerializeField] private float arrowZ = -1f;
        [Tooltip("曲线顶点向上弓起的世界单位高度")]
        [SerializeField] private float arcHeight = 2f;

        [Header("缩放参数")]
        [SerializeField] private float scaleFactor = 0.3f;
        [Tooltip("尾部节点相对头部节点的缩放比例（0 = 全部相同大小）")]
        [SerializeField] [Range(0f, 1f)] private float scaleGrowth = 0.5f;

        [Header("Sprite 方向校正")]
        [Tooltip("若 prefab 默认朝上（+Y）填 -90；默认朝右（+X）填 0")]
        [SerializeField] private float spriteRotationOffset = 0f;

        // ── 单例 ──────────────────────────────────────────────────────
        public static BezierArrows Instance { get; private set; }

        // ── 内部状态 ──────────────────────────────────────────────────
        private readonly List<Transform>         _nodes       = new();
        private readonly List<SpriteRenderer>    _renderers   = new();
        private          Spline                  _spline;
        private          Transform               _originTransform; // 由 Show() 注入
        private          bool                    _isActive;
        private          Camera                  _cam;

        // ── 屏幕边缘偏移量（避免箭头头部完全贴在鼠标上） ──────────────
        private static readonly Vector3 HidePosition = new(0f, -9999f, 0f);

        // ════════════════════════════════════════════════════════════
        //  生命周期
        // ════════════════════════════════════════════════════════════

        private void Awake()
        {
            // 单例
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            _cam    = Camera.main;
            _spline = new Spline();

            // 只需 2 个 Knot 定义一段三次贝塞尔曲线（见 UpdateSpline 注释）
            _spline.Add(new BezierKnot(), TangentMode.Broken);
            _spline.Add(new BezierKnot(), TangentMode.Broken);

            // 实例化节点（arrowNodeNum 个普通节点 + 1 个箭头头部）
            for (int i = 0; i < arrowNodeNum; i++)
                CreateNode(arrowNodePrefab);
            CreateNode(arrowHeadPrefab); // 最后一个 = 箭头头部

            SetNodesVisible(false);
        }

        private void Update()
        {
            if (!_isActive) return;

            Vector3 startWorld = _originTransform.position;
            Vector3 endWorld   = GetMouseWorldPosition();

            UpdateSpline(startWorld, endWorld);
            UpdateNodes();
        }

        // ════════════════════════════════════════════════════════════
        //  公开接口
        // ════════════════════════════════════════════════════════════

        /// <summary>
        /// 激活箭头，起点跟随 <paramref name="origin"/> 的世界坐标。
        /// 由 ChoosingState.OnEnter() 调用。
        /// </summary>
        public void Show(Transform origin)
        {
            _originTransform = origin;
            _isActive        = true;
            SetNodesVisible(true);
        }

        /// <summary>
        /// 隐藏箭头并清除起点引用。
        /// 由 ChoosingState.OnExit() 调用。
        /// </summary>
        public void Hide()
        {
            _isActive        = false;
            _originTransform = null;
            SetNodesVisible(false);
        }

        // ════════════════════════════════════════════════════════════
        //  Spline 更新
        // ════════════════════════════════════════════════════════════

        /// <summary>
        /// 每帧根据起点 / 终点重新计算贝塞尔曲线并写入 Spline。
        ///
        /// ── 为什么用 2 个 Knot，而不是 4 个 ─────────────────────────
        /// Unity Spline 的每一段曲线由相邻两个 BezierKnot 定义：
        ///   Knot[0].TangentOut → Knot[1].TangentIn 共同决定这段曲线的弯曲。
        /// 4 个 Knot 会产生 3 段曲线，形状完全不对。
        /// 一段标准三次贝塞尔只需 2 个 Knot：
        ///   Knot[0] = P0，TangentOut = P1 - P0
        ///   Knot[1] = P3，TangentIn  = P2 - P3（注意方向：指向前驱控制点）
        ///
        /// ── 控制点布局（向上弓起）─────────────────────────────────
        ///   P0 = 起点（卡牌位置）
        ///   P1 = 起点正上方 arcHeight，产生"向上飞出"的切线
        ///   P2 = 终点正上方 arcHeight，产生"向下落入"的切线
        ///   P3 = 终点（鼠标位置）
        /// </summary>
        private void UpdateSpline(Vector3 p0, Vector3 p3)
        {
            p0.z = arrowZ;
            p3.z = arrowZ;

            float   topY = Mathf.Max(p0.y, p3.y) + arcHeight;
            Vector3 p1   = new Vector3(p0.x, topY, arrowZ);
            Vector3 p2   = new Vector3(p3.x, topY, arrowZ);

            // Knot[0]：起点，TangentOut 指向控制点 P1
            // Knot[1]：终点，TangentIn  从控制点 P2 射入（Unity 约定：TangentIn 指向前驱，所以取 P2 - P3）
            _spline[0] = new BezierKnot(
                (float3)(Vector3)p0,
                float3.zero,                        // TangentIn 不影响（起点没有入切线段）
                (float3)(p1 - p0)                   // TangentOut
            );
            _spline[1] = new BezierKnot(
                (float3)(Vector3)p3,
                (float3)(p2 - p3),                  // TangentIn（指向 P2 方向）
                float3.zero                         // TangentOut 不影响（终点没有出切线段）
            );
        }

        // ════════════════════════════════════════════════════════════
        //  节点更新
        // ════════════════════════════════════════════════════════════

        private void UpdateNodes()
        {
            int total = _nodes.Count; // arrowNodeNum + 1（头部）

            for (int i = 0; i < total; i++)
            {
                // t：线性均匀分布
                float t = (float)i / (total - 1);

                // 从 Spline 采样位置和切线
                SplineUtility.Evaluate(_spline, t,
                    out float3 pos,
                    out float3 tangent,
                    out float3 _);       // up vector 不需要，丢弃

                _nodes[i].position = (Vector3)pos;

                // 旋转：切线方向 + sprite 朝向校正，绕 Z 轴（2D 视角）
                if (math.lengthsq(tangent) > 0.001f)
                {
                    float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg + spriteRotationOffset;
                    _nodes[i].rotation = Quaternion.Euler(0f, 0f, angle);
                }

                // 缩放：尾部小、头部大
                float scaleMul = Mathf.Lerp(1f - scaleGrowth, 1f, t);
                float s        = scaleFactor * scaleMul;
                _nodes[i].localScale = new Vector3(s, s, 1f);
            }
        }

        // ════════════════════════════════════════════════════════════
        //  工具方法
        // ════════════════════════════════════════════════════════════

        /// <summary>鼠标屏幕坐标 → 世界坐标（Z 固定为 arrowZ）。</summary>
        private Vector3 GetMouseWorldPosition()
        {
            Vector2 screenPos = Mouse.current.position.ReadValue();
            Vector3 screen3   = new Vector3(screenPos.x, screenPos.y,
                _cam.WorldToScreenPoint(new Vector3(0f, 0f, arrowZ)).z);
            return _cam.ScreenToWorldPoint(screen3);
        }

        private void CreateNode(GameObject prefab)
        {
            GameObject go = Instantiate(prefab, HidePosition, Quaternion.identity, transform);
            _nodes.Add(go.transform);
            _renderers.Add(go.GetComponent<SpriteRenderer>());
        }

        private void SetNodesVisible(bool visible)
        {
            foreach (var sr in _renderers)
            {
                if (sr != null) sr.enabled = visible;
            }

            // 隐藏时把节点移到屏幕外，避免 SortingGroup 残影
            if (!visible)
            {
                foreach (var node in _nodes)
                    node.position = HidePosition;
            }
        }

    }
}