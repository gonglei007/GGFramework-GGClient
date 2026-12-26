# ClientFlow 0.1.0-preview.2

推荐传入 GameClient.SessionContext，保留 ClientScope 构造函数以兼容现有调用。准备资源时使用 stage.Context。旧场景退出中触发换号时，已失效的切换以取消结束。

## 通过公开 Git 安装

Unity 6000.7 及以上。将下面的依赖合并到宿主的 `Packages/manifest.json`。依赖 ClientRuntime，可独立于 ClientRecovery 使用。准备阶段提供上一流程数据、进度和资源作用域。失败或取消时保持原场景，成功后提交新场景并报告旧场景的清理异常。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.2",
    "com.gonglei.ggframework.ggclient.flow": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientFlow#flow-v0.1.0-preview.2"
  }
}
```

核对 `packages-lock.json` 中各项的 `source` 为 `git`、`version` 以所选标签结尾，`hash` 对应标签指向的提交。将锁文件一同纳入版本控制。[版本变化](CHANGELOG.md) · [组合安装与回退](https://github.com/gonglei007/GGFramework-GGClient/blob/flow-v0.1.0-preview.2/Validation/README.md)

## 接入

每次会话创建一个流程实例。以下示例中的 `client` 是已启动的 [GameClient](https://github.com/gonglei007/GGFramework-GGClient/blob/runtime-v0.1.2/ClientRuntime/README.md)。

```csharp
using GGFramework.GGClient.Flow;

var flow = new ClientFlow<string>(client.Session);
await flow.SwitchAsync("Lobby", async stage =>
{
    stage.Report(0.2f);
    var lease = await LoadLobbyAsync(stage.Scope.Cancellation);
    stage.Scope.Own(lease);
    stage.Report(0.9f);
    return "Lobby";
});
```

宿主提供加载函数，返回可释放的租约。准备阶段可读取 Previous，不要提前销毁旧场景。用 CurrentName、Current、Progress、IsSwitching 更新展示。进度值为 0 到 1，按单次准备单调递增。

同名或重叠切换会被拒绝。Cancel 使准备中的作用域失效，可立即重试。准备失败只释放候选资源，旧流程继续有效。成功后先发布新值，再逆序清理旧作用域，退出错误保存在 LastExitError。会话销毁时，准备中和当前的阶段都会结束。宿主负责 Unity 场景加载、卸载和可见性，提交前请检查作用域有效性。

Flow preview.3 通过 Context 借用场景。旧 Scope 仅用于兼容，主动 Dispose 会抛出 InvalidOperationException。业务可独立释放 CreateChild 返回的子作用域。
