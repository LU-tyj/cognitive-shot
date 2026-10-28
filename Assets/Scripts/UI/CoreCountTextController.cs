using System.Collections;
using Gameplay.Data;
using Managers;
using TMPro;
using UnityEngine;

public class CoreCountTextController : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _enemyCoreCountText;
    [SerializeField] private TextMeshProUGUI _playerCoreCountText;
    
    [SerializeField] private BattleManager _battleManager;

    private BattleFieldModel _battlefieldModel;
    
    private IEnumerator Start()
    {
        if (_battleManager == null) _battleManager = BattleManager.Instance;
        if (_battleManager == null)
        {
            Debug.LogError("[CoreCountTextController] BattleManager not found in scene, cannot display core counts", this);
            yield break;
        }

        // BattleManager 在 Start 中创建模型，不能依赖不同组件的 Start 执行顺序。
        while (_battleManager != null && _battleManager.BattlefieldModel == null)
            yield return null;

        if (_battleManager == null) yield break;

        _battlefieldModel = _battleManager.BattlefieldModel;
        _battlefieldModel.NodesChanged += OnNodeChanged;
        UpdateText();
    }

    private void OnDestroy()
    {
        if (_battlefieldModel != null)
            _battlefieldModel.NodesChanged -= OnNodeChanged;
    }

    private void OnNodeChanged(int[] idxs)
    {
        UpdateText();
    }

    private void UpdateText()
    {
        Debug.Log($"Updating core count text: Enemy Cores = {_battleManager.EnemyRemainingCores}, Player Cores = {_battleManager.PlayerRemainingCores}");
        _enemyCoreCountText.text = $"Enemy Cores: {_battleManager.EnemyRemainingCores}";
        _playerCoreCountText.text = $"Player Cores: {_battleManager.PlayerRemainingCores}";
    }
}
