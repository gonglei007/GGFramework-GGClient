# ClientFlow 0.1.0-preview.1

依赖 ClientRuntime，按[安装说明](../ClientRuntime/README.md)添加 Core、Runtime 和 Flow。每次用户会话创建自己的流程实例。类型 T 是业务交接值，可使用场景句柄、关卡数据或页面标识。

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
