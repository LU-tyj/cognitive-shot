using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Kalkatos.DottedArrow;
using Managers;
using UnityEngine;
using UnityEngine.InputSystem;
using Utils.EventBus;

namespace Gameplay.Target
{
    /// <summary>目标选择会话指挥中心。唯一入口 BeginTargetingAsync；合法性经 TargetResolver，
    /// 渲染与输入经视图适配器。选择变化后重解析 ValidIds 并通知活动适配器。</summary>
    public class TargetSelector : SceneSingleton<TargetSelector>
    {
        [SerializeField] private Arrow _arrow;
        [SerializeField] private SelectionMask _selectionMask;

        private readonly Dictionary<TargetType, ITargetingViewAdapter> _adapters = new();
        private ITargetingViewAdapter _activeAdapter;
        private TargetingSessionContext _context;
        private UniTaskCompletionSource<TargetResult> _tcs;
        private bool _isFinishing;

        // 已选组（一次点选展开为一组）；SelectedIds 是组的扁平投影供视图读取
        private readonly List<List<int>> _groups = new();

        private void Update()
        {
            if (_context == null) return;
            if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
                Cancel();
        }

        public void RegisterAdapter(TargetType type, ITargetingViewAdapter adapter)
            => _adapters[type] = adapter;

        public void UnregisterAdapter(TargetType type)
            => _adapters.Remove(type);

        /// <summary>会话唯一入口。已有会话或无对应适配器时警告并返回已取消任务。</summary>
        public UniTask<TargetResult> BeginTargetingAsync(TargetingSessionRequest request)
        {
            if (_context != null)
            {
                Debug.LogWarning("[TargetSelector] A targeting session is already in progress, rejecting new session");
                return UniTask.FromCanceled<TargetResult>();
            }
            if (!_adapters.TryGetValue(request.Source.TargetType, out var adapter))
            {
                Debug.LogWarning($"[TargetSelector] No view adapter registered for {request.Source.TargetType}, rejecting session");
                return UniTask.FromCanceled<TargetResult>();
            }

            _context = new TargetingSessionContext(request.Reason, request.Source);
            _activeAdapter = adapter;
            _tcs = new UniTaskCompletionSource<TargetResult>();

            foreach (var id in TargetResolver.Resolve(request.Source, _context.SelectedIds))
                _context.ValidIds.Add(id);

            EventBus<TargetingSessionStarted>.Publish(new TargetingSessionStarted { Context = _context });

            if (ShouldEnableMask(request.Reason, request.HasCost))
            {
                ShowMask();
                Debug.Log("[TargetSelector] Showing selection overlay");
            }

            if (ShouldShowArrow(request.Reason, request.Source))
            {
                ShowArrow(request.ArrowOrigin);
                Debug.Log("[TargetSelector] Showing arrows");
            }

            return _tcs.Task;
        }

        /// <summary>输入汇聚（悬停不经此通道）。视图交互态即合法性：非 Highlighted 不会上报。</summary>
        public void OnTargetClicked(int entityId)
        {
            if (_context == null) return;
            if (!_context.ValidIds.Contains(entityId)) return;

            if (_context.SelectedIds.Contains(entityId))
            {
                RemoveGroup(entityId);
            }
            else
            {
                var expanded = ExpandClick(entityId);
                if (expanded == null) return;
                if (_context.Source.RequiredCount == 1)
                    ClearGroups();
                _groups.Add(expanded);
                _context.SelectedIds.AddRange(expanded);
            }

            Revalidate();

            if (_groups.Count >= _context.Source.RequiredCount)
                Finish();
        }

        public void Cancel()
        {
            if (_context == null) return;
            Finish(true);
        }

        // 显示方案判定——纯函数
        public static bool ShouldShowArrow(TargetingReason reason, ITargetSource source)
            => reason == TargetingReason.Effect && source.RequiredCount == 1;

        public static bool ShouldEnableMask(TargetingReason reason, bool hasCost)
            => reason == TargetingReason.Cost || hasCost;

        /// <summary>点击展开：无扩展器 → 单点组；有扩展器 → 输出必须全部 ⊆ ValidIds，任一不合法按无效点击处理。</summary>
        private List<int> ExpandClick(int entityId)
        {
            var expander = _context.Source.Expander;
            if (expander == null)
                return new List<int> { entityId };

            var area = expander.Expand(entityId);
            var result = new List<int>(area.Count);
            foreach (var id in area)
            {
                if (!_context.ValidIds.Contains(id)) continue;
                result.Add(id);
            }
            return result;
        }

        private void Revalidate()
        {
            _context.ValidIds.Clear();
            foreach (var id in TargetResolver.Resolve(_context.Source, _context.SelectedIds))
                _context.ValidIds.Add(id);
            _activeAdapter?.OnValidSetChanged(_context);
        }

        private void RemoveGroup(int entityId)
        {
            for (int i = 0; i < _groups.Count; i++)
            {
                if (!_groups[i].Contains(entityId)) continue;
                foreach (var id in _groups[i])
                    _context.SelectedIds.Remove(id);
                _groups.RemoveAt(i);
                return;
            }
        }

        private void ClearGroups()
        {
            _groups.Clear();
            _context.SelectedIds.Clear();
        }

        // 顺序约定：Ended 广播 → 清理 + 关 Mask/箭头 → 完成 TCS（await 方收到结果或取消异常）
        private void Finish(bool canceled = false)
        {
            if (_context == null || _isFinishing) return;
            _isFinishing = true;
            try
            {
                // End notifications can invalidate fees/resources and request cancellation again.
                // Keep the existing notification order while making that re-entry harmless.
                EventBus<TargetingSessionEnded>.Publish(new TargetingSessionEnded());
                var context = _context;
                var tcs = _tcs;
                _context = null;
                _activeAdapter = null;
                _tcs = null;
                _groups.Clear();
                HideArrow();
                HideMask();
                // Completion may synchronously enter the next step and start a new session.
                _isFinishing = false;
                if (canceled) tcs.TrySetCanceled();
                else tcs.TrySetResult(new TargetResult(context.Source,
                    TargetResolver.ResolveTargets(context.Source, context.SelectedIds)));
            }
            finally { _isFinishing = false; }
        }

        private void ShowMask()
        {
            if (_selectionMask != null)
                _selectionMask.Show();
        }

        private void HideMask()
        {
            if (_selectionMask != null)
                _selectionMask.Hide();
        }

        public void ShowArrow(Transform origin)
        {
            if (_arrow != null && origin != null)
                _arrow.SetupAndActivate(origin);
        }

        public void HideArrow()
        {
            if (_arrow != null)
                _arrow.Deactivate();
        }
    }
}
