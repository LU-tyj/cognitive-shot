using Cysharp.Threading.Tasks;

namespace Gameplay.Card.ActionSteps
{
    /// <summary>交互步骤：进入 → 等待输入 → 退出。OnEnter/OnExit 对称由链执行器 finally 保证。</summary>
    public interface IActionStep<T>
    {
        void OnEnter(ActionContext ctx);
        UniTask<T> ExecuteAsync();
        void OnExit();
    }
}
