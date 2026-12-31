# ClientRuntime 0.1.3

用 GameClient 注册全局模块，按顺序启动和恢复，按逆序挂起和停止。换账号时只替换会话，保留全局服务。

[`runtime-v0.1.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/runtime-v0.1.3) · [组合安装与回退](../Validation/README.md) · [Demo · 运行与换号](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#运行切场与恢复) · [GGClient 总览](../README.md)

## 通过公开 Git 安装

最低 Unity `6000.3.13f1`。仅依赖 Core `0.4.0-preview.3`，无需安装 ClientStartup。把以下条目合并到宿主 `Packages/manifest.json` 的 `dependencies`，保留已有依赖。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.3"
  }
}
```

Unity 解析后，在 `Packages/packages-lock.json` 核对 `source` 为 `git`，`version` 以所选标签结尾，ClientRuntime 的 `hash` 为 [`284b9b1`](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0)。清单与锁文件一起提交。 [版本变化](CHANGELOG.md)

如果宿主脚本使用自定义程序集定义，在对应的 `.asmdef` 中引用 `GGFramework.GGClient.Runtime`。

## 注册、运行与停止

下面的 `RunAsync` 演示完整的一轮生命周期。调用方在主线程传入日志函数，例如 `await RuntimeExample.RunAsync(message => Debug.Log(message))`。实际项目应在服务启动、切后台、恢复、换号和退出时分别调用这些方法。

```csharp
using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;

public static class RuntimeExample
{
    public static async Task RunAsync(Action<string> log)
    {
        using var client = new GameClient()
            .Use("Resources", scope =>
            {
                scope.Defer("Cache", () => log("释放全局缓存"));
                return Task.CompletedTask;
            })
            .Use("Audio", scope =>
            {
                scope.Defer("Player", () => log("释放播放器"));
                return Task.CompletedTask;
            }, () => log("暂停音频"), () => log("恢复音频"));

        await client.StartAsync();
        client.SessionContext.Defer("Profile", () => log("释放旧账号资料"));
        client.Suspend();
        client.Resume();
        client.ReplaceSession();
        client.Stop();
    }
}
```

换号时先看到「释放旧账号资料」。停止时依次看到「释放播放器」「释放全局缓存」。`Use` 的启动回调接收 `ClientScope`，模块作用域的释放权属于 GameClient。用 `Own(resource)` 登记可释放的引用类型，用 `Defer(name, release)` 登记同步清理动作。同一资源只登记一次。

- 只在主线程调用。首次启动前按依赖顺序注册唯一名称。启动按注册顺序逐个等待，挂起和停止按逆序执行，恢复按正序执行。挂起只通知模块，底层任务如何暂停由宿主决定。
- 启动失败时回滚当前模块的部分资源和此前的模块。停止可打断启动，宿主需将 `scope.Cancellation` 传给可取消的操作。无法取消的回调在主线程提交结果前检查 `scope.Token.IsCurrent`。关闭后交给 Own 的资源会立即释放并抛出 ObjectDisposedException。
- Stop 同步清理，可重复调用，完成后可以再次启动。Dispose 永久关闭。RestartAsync 先停止再启动，停止抛错时不继续启动。不要在生命周期通知或清理回调里重入生命周期操作。
- 可读取 State、StartingModule、StartedCount、ModuleCount 和 LastError。单项清理失败仍执行后续清理，最后抛出 AggregateException。异步场景卸载由宿主发起并等待完成。

## 资源交接与切换账号

<p align="center">
  <a href="../images/runtime-scopes.png"><img src="../images/runtime-scopes.png" width="480" alt="全局模块、会话及场景、页面与单局子作用域的归属和清理顺序"></a>
</p>

[高清 PNG](../images/runtime-scopes.png) · [SVG 源图](../images/runtime-scopes.svg)

优先通过 `RootContext` 和 `SessionContext` 借用 `IClientContext`。旧 `Root`、`Session` 仍兼容 Flow 和 Recovery。直接释放活动根或会话会抛出 InvalidOperationException，请调用 Stop 或 ReplaceSession。全局模块资源跨会话保留。可用 `client.SessionContext.CreateChild("Level")` 建立提前结束的子作用域。整个子树先使代次令牌失效，再通知取消和逆序释放。

使用自定义程序集时，为这个可选示例额外引用 `GGFramework.GGClient.Startup`。下面的异步方法片段适用于已启动 `client` 并接入 [ClientStartup](../ClientStartup/README.md#启动资源与大厅交接) 的宿主。`startup` 是本次的 `StartupFlow`。发出请求时保存会话和请求编号 `request`，完成时检查该会话仍有效且编号与 `currentRequest` 一致，避免把旧资源交给新账号。

```csharp
var session = client.SessionContext;
var result = await startup.RunAsync();
if (request == currentRequest && session.IsCurrent &&
    startup.TryTakeHandoff(result, out var handoff))
    session.Own(handoff);
```

若已换号，宿主应结束旧的启动流程，释放未领取的交接。交接只登记一次，使用交接会话的业务对象无需再次释放它。先按产品要求登出，再调用 ReplaceSession 释放旧会话和场景。新会话需要重新绑定流程与恢复协调器。即使旧会话清理抛错，新的空会话也已建立。

## 短期任务与播放

| 机制 | 应用策略 | 兼容约束 |
| --- | --- | --- |
| ClientTaskSlot.Begin 创建或替换任务，父作用域释放时子任务失效 | 宿主选择父作用域和发起时机，完成时释放返回的作用域 | 主线程使用。清理可重入，使用返回值前检查 IsCurrent。旧任务清理抛错时可用 Current 检查新任务 |
| ClientScope.Run 绑定 Unity 协程，取消时停止 | 宿主决定何时结束作用域 | 协程结束后作用域仍有效，可继续持有播放结果 |
| `ScopedPlayback<TClip>` 管理单路播放的替换、焦点及取消 | 由宿主注入播放、释放与焦点回调，每帧传入 Update(playing) | 每个独立播放器使用一个实例。TryPlay 返回 false 时调用方回收迟到资源。正常播完只恢复焦点，Cancel 释放资源。释放回调应能处理尚未加载的情况 |

## 回归

在 `Packages/manifest.json` 顶层的 `testables` 列表中加入 `com.gonglei.ggframework.ggclient.runtime`。安装 Unity Test Framework `1.6.0` 后，在 Test Runner 的 Edit Mode 选择 `GGFramework.GGClient.Runtime.Tests`，当前包有 16 项测试。

包测试覆盖模块顺序、重入、失败回滚、停止中断、重复释放、换会话和迟到回调。

搭配 [ClientFlow](../ClientFlow/README.md) 时，只有流程能结束它创建的场景作用域。
