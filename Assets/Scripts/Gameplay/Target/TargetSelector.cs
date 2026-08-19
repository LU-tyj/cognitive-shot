using System;
using System.Collections.Generic;
using Kalkatos.DottedArrow;
using UnityEngine;

namespace Gameplay.Target
{
    public class TargetSelector : MonoBehaviour
    {
        public static TargetSelector Instance { get; private set; }

        public event Action<TargetResult> OnConfirmed;
        public event Action OnCancelled;

        [SerializeField] private Arrow _arrow;

        private readonly Dictionary<int, ITarget> _allTargets = new();
        private readonly Dictionary<int, ITargetView> _views = new();

        private ITargetSource _currentSource;
        private HashSet<ITarget> _validTargets = new(new TargetEqualityComparer());
        private readonly List<ITarget> _selectedTargets = new(); // 存储一选择的Targets
        
        private void Awake()
        {
            Instance = this;
        }

        public void RegisterTarget(ITarget target)
        {
            // TODO: 将 target 加入 _allTargets，key 为 target.EntityId
            _allTargets[target.EntityId] = target;
        }

        public void UnregisterTarget(int entityId)
        {
            // TODO: 从 _allTargets 移除 entityId
            _allTargets.Remove(entityId);
        }

        public void RegisterView(int entityId, ITargetView view)
        {
            _views[entityId] = view;
        }

        public void UnregisterView(int entityId)
        {
            _views.Remove(entityId);
        }

        public void BeginTargeting(ITargetSource source)
        {
            // TODO: 1. _isSelecting 守卫（已有会话则 return）
            //       2. 调 TargetingFilter.GetValidTargets 得到 _validTargets
            //       3. 遍历 _validTargets，查 _views 调 SetHighlight(Valid)
            if (_currentSource != null) return;
            _currentSource = source;
            _selectedTargets.Clear();

            _validTargets = TargetingFilter.GetValidTargets(source, _allTargets.Values);
            foreach (var target in _validTargets)
            {
                if (_views.TryGetValue(target.EntityId, out var view))
                {
                    view.SetHighlight(HighlightState.Valid);
                }
            }
        }

        /// <summary>
        /// 目标选择箭头：由卡牌 ChoosingState 进出场驱动，场景中唯一的 Arrow 实例（Kalkatos.DottedArrow）。
        /// </summary>
        public void ShowArrow(Transform origin)
        {
            if (_arrow != null)
                _arrow.SetupAndActivate(origin);
        }

        public void HideArrow()
        {
            if (_arrow != null)
                _arrow.Deactivate();
        }

        public void OnTargetHovered(int entityId)
        {
            if (_currentSource == null) return;
            if (!_allTargets.TryGetValue(entityId, out var target)) return;
            if (!_validTargets.Contains(target)) return;
            if (IsSelected(entityId)) return;

            if (_views.TryGetValue(entityId, out var currView))
                currView.SetHighlight(HighlightState.Focused);
        }
        
        public void OnTargetExited(int entityId)
        {
            if (_currentSource == null) return;

            if (IsSelected(entityId)) return;

            if (_views.TryGetValue(entityId, out var view))
                view.SetHighlight(HighlightState.Valid);
        }

        public void OnTargetClicked(int entityId)
        {
            if (_currentSource == null) return;
            if (!_allTargets.TryGetValue(entityId, out var target)) return;
            if (!_validTargets.Contains(target)) { Cancel(); return; }

            if (_views.TryGetValue(entityId, out var view) && IsSelected(entityId))
            {
                view.SetHighlight(HighlightState.Valid);
                _selectedTargets.Remove(target);
                return;
            }

            _selectedTargets.Add(target);
            // TODO: 已选中的目标用独立的高亮状态

            if (_selectedTargets.Count >= _currentSource.RequiredCount)
            {
                var result = new TargetResult(_currentSource, _selectedTargets);
                Finish();
                OnConfirmed?.Invoke(result);
            }
        }

        public void Cancel()
        {
            // TODO: 1. Finish() + OnCancelled?.Invoke()
            if (_currentSource == null) return;
            Finish();
            OnCancelled?.Invoke();
        }

        private bool IsSelected(int entityId)
        {
            foreach (var t in _selectedTargets)
                if (t.EntityId == entityId) return true;
            return false;
        }

        private void Finish()
        {
            // TODO: 1. 遍历 _validTargets → SetHighlight(None)
            //       2. 清空 _validTargets、_hoveredEntityId、_currentSource
            foreach (var target in _validTargets)
            {
                if (_views.TryGetValue(target.EntityId, out var view))
                {
                    view.SetHighlight(HighlightState.None);
                }
            }

            _validTargets.Clear();
            _selectedTargets.Clear();
            _currentSource = null;
        }
    }
}
