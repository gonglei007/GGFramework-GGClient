# ClientFlow 0.1.0-preview.3

为同一会话内的场景或页面切换准备候选资源。准备成功后提交新值，再清理原流程。准备失败或取消时保留原流程。

[`flow-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/flow-v0.1.0-preview.3) · [组合安装与回退](../Validation/README.md) · [Demo · 切场回滚](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#场景资源预加载) · [GGClient 总览](../README.md)

## 通过公开 Git 安装

最低 Unity `6000.7`。直接依赖 ClientRuntime `0.1.3`，可独立于 ClientRecovery 使用。把以下条目合并到宿主 `Packages/manifest.json` 的 `dependencies`，保留已有依赖。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.3",
    "com.gonglei.ggframework.ggclient.flow": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientFlow#flow-v0.1.0-preview.3"
  }
}
```

Unity 解析后，在 `Packages/packages-lock.json` 核对 `source` 为 `git`，`version` 以所选标签结尾，ClientFlow 的 `hash` 为 [`284b9b1`](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0)。清单与锁文件一起提交。 [版本变化](CHANGELOG.md)

如果宿主脚本使用自定义程序集定义，在对应的 `.asmdef` 中引用 `GGFramework.GGClient.Flow` 和 `GGFramework.GGClient.Runtime`。

## 接入

在 `GameClient.StartAsync()` 完成后，为当前会话创建一次 `RoomFlow`。切场时复用实例，换号后绑定新会话。宿主的加载函数返回本次独占的资源句柄，并把取消令牌传给实际加载操作。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Flow;
using GGFramework.GGClient.Runtime;

public sealed class RoomFlow : IDisposable
{
    private readonly ClientFlow<string> flow;

    public RoomFlow(GameClient client)
    {
        flow = new ClientFlow<string>(client.SessionContext);
    }

    public string Current => flow.CurrentName;
    public Exception LastExitError => flow.LastExitError;

    public Task<string> EnterAsync(string name,
        Func<CancellationToken, Task<IDisposable>> load)
    {
        return flow.SwitchAsync(name, async stage =>
        {
            stage.Report(0.2f);
            var lease = await load(stage.Context.Cancellation);
            stage.Context.Own(lease);
            stage.Report(0.9f);
            return name;
        });
    }

    public void Cancel() => flow.Cancel();
    public void Dispose() => flow.Dispose();
}
```

先成功进入训练场，再让补给站加载函数抛出异常。调用方捕获异常后，`Current` 仍为训练场。宿主负责 Unity 场景的加载、可见性和卸载。等 `EnterAsync` 成功且会话仍有效后再切换画面。

## 提交与清理

- **准备中**　`stage.Previous` 是原流程的值。`Report` 接受 0 到 1 的值，单次准备的进度只增不减。可用 `IsSwitching` 和 `Progress` 更新界面。重复进入当前流程或重叠切换会抛出 `InvalidOperationException`。
- **取消或失败**　`Cancel()` 使候选作用域失效，可立即重试。旧加载若忽略取消，返回时 `Own` 会释放迟到的句柄并抛出异常。加载函数应自行清理尚未交给作用域的资源。
- **成功**　先发布 `Current` 和 `CurrentName`，再逆序清理旧场景。退出清理异常记录在 `LastExitError`，不会恢复旧场景。若在退出回调中换号，本次切换以取消结束。
- **结束会话**　当前与候选作用域都会失效。旧 `ClientScope` 构造函数仍可用。`stage.Scope` 已标记过时，请借用 `stage.Context`。主动释放框架持有的活动作用域会抛出 `InvalidOperationException`。如需提前释放部分资源，调用 `stage.Context.CreateChild("Preview")` 并释放自己创建的子作用域。

<p align="center">
  <a href="../images/runtime-scopes.png"><img src="../images/runtime-scopes.png" width="480" alt="候选场景、当前页面和单局资源随账号会话释放"></a>
</p>

[高清 PNG](../images/runtime-scopes.png) · [SVG 源图](../images/runtime-scopes.svg) · [会话与资源归属](../ClientRuntime/README.md#资源交接与切换账号)

## 测试

在 `Packages/manifest.json` 顶层的 `testables` 列表中加入 `com.gonglei.ggframework.ggclient.flow`。安装 Unity Test Framework `1.6.0` 后，在 Test Runner 的 Edit Mode 选择 `GGFramework.GGClient.Flow.Tests`，当前包有 9 项测试。
