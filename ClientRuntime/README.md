# ClientRuntime 0.1.0-preview.1

## 通过公开 Git 安装

Unity 6000.7 及以上。将下面的依赖合并到宿主的 `Packages/manifest.json`。只依赖 Core。独立注册模块，启动失败时回滚已经取得的资源。按模块顺序初始化和恢复，逆序挂起和停止。换账号时释放旧会话和子场景，保留全局服务。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.0-preview.1"
  }
}
```

核对 `packages-lock.json` 中各项的 `source` 为 `git`、`version` 以所选标签结尾，`hash` 对应标签指向的提交。将锁文件一同纳入版本控制。[版本变化](CHANGELOG.md) · [组合安装与回退](https://github.com/gonglei007/GGFramework-GGClient/blob/runtime-v0.1.0-preview.1/Validation/README.md)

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

`Root` 与 `Session` 由客户端管理。全局模块资源跨会话保留。可用 `client.Session.CreateChild("Level")` 建立提前结束的子作用域。整个子树先使代次令牌失效，再通知取消和逆序释放。

若同时安装 [ClientStartup](https://github.com/gonglei007/GGFramework-GGClient/blob/v0.1.0-preview.2/ClientStartup/README.md)，在确认目标大厅就绪、请求仍属于当前尝试后交接。

```csharp
if (startup.TryTakeHandoff(result, out var handoff))
    client.Session.Own(handoff);
```

交接只登记一次，使用交接会话的业务对象无需再次释放它。先按产品要求登出，再调用 ReplaceSession 释放旧会话和场景。新会话需要重新绑定流程与恢复协调器。即使旧会话清理抛错，新的空会话也已建立。

## 回归

把所安装的包名加入 manifest 的 testables，并在 Test Runner 运行 Edit Mode。包测试覆盖模块顺序、重入、失败回滚、停止中断、重复释放、换会话和迟到回调。
