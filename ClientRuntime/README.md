# ClientRuntime 0.1.2

当前源码支持 Unity 6000.3.13f1 起，依赖 Core 0.4.0-preview.3。可从本地 package.json 安装。其他 GGClient 包各自声明最低版本。

## 短期任务与播放

| 机制 | 应用策略 | 兼容约束 |
| --- | --- | --- |
| ClientTaskSlot.Begin 创建或替换任务，父作用域释放时子任务失效 | 宿主选择父作用域和发起时机，完成时释放返回的作用域 | 主线程使用。清理可重入，使用返回值前检查 IsCurrent。旧任务清理抛错时可用 Current 检查新任务 |
| ClientScope.Run 绑定 Unity 协程，取消时停止 | 宿主决定何时结束作用域 | 协程结束后作用域仍有效，可继续持有播放结果 |
| ScopedPlayback<TClip> 管理单路播放的替换、焦点及取消 | 由宿主注入播放、释放与焦点回调，每帧传入 Update(playing) | 每个独立播放器使用一个实例。TryPlay 返回 false 时调用方回收迟到资源。正常播完只恢复焦点，Cancel 释放资源。释放回调应能处理尚未加载的情况 |

在项目 manifest 的 testables 中加入本包，安装 Unity Test Framework 1.6.0，运行 Edit Mode 的 GGFramework.GGClient.Runtime.Tests。当前版本包含 16 个测试。

## 通过公开 Git 安装

Unity 6000.3.13f1 及以上。将下面的依赖合并到宿主的 `Packages/manifest.json`。只依赖 Core。模块初始化收到的作用域由 GameClient 持有，直接 Dispose 会抛出 InvalidOperationException。可自行释放 CreateChild 返回的子作用域。独立注册模块，启动失败时回滚已经取得的资源。按模块顺序初始化和恢复，逆序挂起和停止。换账号时释放旧会话和子场景，保留全局服务。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.2"
  }
}
```

核对 `packages-lock.json` 中各项的 `source` 为 `git`、`version` 以所选标签结尾，`hash` 对应标签指向的提交。将锁文件一同纳入版本控制。[版本变化](CHANGELOG.md) · [组合安装与回退](https://github.com/gonglei007/GGFramework-GGClient/blob/runtime-v0.1.2/Validation/README.md)

## 注册、运行与停止

```csharp
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;

using var client = new GameClient()
    .Use("Resources", scope =>
    {
        scope.Defer("cache", ClearCache);
        return Task.CompletedTask;
    })
    .Use("Audio", StartAudioAsync, PauseAudio, ResumeAudio);

await client.StartAsync();
client.Suspend();
client.Resume();
client.ReplaceSession();
await client.RestartAsync();
client.Stop();
```

宿主提供上述缓存和音频回调。`StartAudioAsync(ClientScope scope)` 每次启动重新创建实例，取得资源后立即用 `scope.Own(resource)` 或 `scope.Defer(name, release)` 登记清理。前者用于引用类型的 IDisposable，后者用于同步停止操作。不要重复登记同一资源或在多个作用域共享所有权。

- 只在主线程调用。首次启动前按依赖顺序注册唯一名称。启动按注册顺序逐个等待，挂起和停止按逆序执行，恢复按正序执行。挂起只通知模块，底层任务如何暂停由宿主决定。
- 启动失败时回滚当前模块的部分资源和此前的模块。停止可打断启动，宿主需将 `scope.Cancellation` 传给可取消的操作。无法取消的回调在主线程提交结果前检查 `scope.Token.IsCurrent`。关闭后交给 Own 的资源会立即释放并抛出 ObjectDisposedException。
- Stop 同步清理，可重复调用，完成后可以再次启动。Dispose 永久关闭。RestartAsync 先停止再启动，停止抛错时不继续启动。不要在生命周期通知或清理回调里重入生命周期操作。
- 可读取 State、StartingModule、StartedCount、ModuleCount 和 LastError。单项清理失败仍执行后续清理，最后抛出 AggregateException。异步场景卸载由宿主发起并等待完成。

## 资源交接与切换账号

优先通过 `RootContext` 和 `SessionContext` 借用 `IClientContext`。旧 `Root`、`Session` 仍兼容 Flow 和 Recovery。直接释放活动根或会话会抛出 InvalidOperationException，请调用 Stop 或 ReplaceSession。全局模块资源跨会话保留。可用 `client.SessionContext.CreateChild("Level")` 建立提前结束的子作用域。整个子树先使代次令牌失效，再通知取消和逆序释放。

若同时安装 [ClientStartup](https://github.com/gonglei007/GGFramework-GGClient/blob/v0.1.0-preview.2/ClientStartup/README.md)，在确认目标大厅就绪、请求仍属于当前尝试后交接。

```csharp
if (startup.TryTakeHandoff(result, out var handoff))
    client.SessionContext.Own(handoff);
```

交接只登记一次，使用交接会话的业务对象无需再次释放它。先按产品要求登出，再调用 ReplaceSession 释放旧会话和场景。新会话需要重新绑定流程与恢复协调器。即使旧会话清理抛错，新的空会话也已建立。

## 回归

把所安装的包名加入 manifest 的 testables，并在 Test Runner 运行 Edit Mode。包测试覆盖模块顺序、重入、失败回滚、停止中断、重复释放、换会话和迟到回调。

Runtime 0.1.3 将场景作用域的释放权限交给 ClientFlow。
