# ClientStartup

在 Unity 6000.7 项目的 `Packages/manifest.json` 中增加两项依赖。下面是已发布的 `v0.1.0-preview.1`。体验资源交接时，从包含本次改动的 GGClient 检出安装 `ClientStartup/package.json`，保留相同的 Core 依赖。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.startup": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientStartup#v0.1.0-preview.1"
  }
}
```

```csharp
using var startup = new StartupFlow(new[]
{
    new StartupStage("Update", context => UpdateAsync(context.CancellationToken)),
    new StartupStage("Initialize", context => InitializeAsync(context.CancellationToken))
});
var result = await startup.RunAsync();
if (result.State == StartupState.Succeeded)
    EnterLobby();
```

## 生命周期与宿主职责

从 Unity 主线程创建、运行、取消和释放流程。阶段可读取 `CancellationToken` 终止实际工作，并应在主线程用 `IsCurrent` 检查迟到结果的归属，再发布状态或产生副作用。取消会立即让该阶段失去归属。忽略取消的阶段完成后，旧尝试返回 `Cancelled`，不会推进后续步骤或修改新尝试的进度。调用方若也会并发等待多个尝试，应在更新 UI 或切场景前确认结果仍属于其当前请求。

`Current` 提供当前阶段和已完成阶段数。失败返回阶段名与异常。重试从第一个阶段开始，由产品适配器决定如何复用已完成的工作、何时回退，以及如何清理临时资源。流程的拥有者退出时调用 `Dispose()`。

宿主通过 `StartupStage` 注册有序阶段，并在成功后决定何时加载大厅。Demo 在创建流程前读取 `StartupSettings.json`，将更新源、下载超时、重试次数、回退策略和目标场景交给自己的适配器。[启动流程图](../README.md#clientstartup-启动流程) · [Demo 配置示例](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#配置启动体验)

## 启动资源与大厅交接（preview.2 开发版）

阶段在 Unity 主线程取得资源后，使用 `context.TryOwn(resource)` 注册临时资源。失败、取消和成功都会释放临时资源。调用 `context.TryOwn(resource, transferOnSuccess: true)` 可保留大厅仍需使用的资源。失败或取消时也会释放这些资源。每个实例只登记一次，撤销持有后避免继续访问。过期阶段提交新取得的资源时，`TryOwn` 会立即释放它并返回 `false`。

```csharp
var result = await startup.RunAsync();
if (request == currentRequest && startup.TryTakeHandoff(result, out var handoff))
{
    try
    {
        await lobby.OpenAsync(handoff); // 成功时大厅接管，并在关闭时 Dispose。
    }
    catch
    {
        handoff.Dispose();
        throw;
    }
}
```

只有最新成功结果能领取交接一次。没有登记保留资源时，流程仍可成功，`TryTakeHandoff` 返回 `false`。阶段把供大厅读取的数据引用放在本次请求上，`StartupHandoff` 负责这些资源的释放。开始新尝试或释放流程时，框架回收尚未领取的交接。已领取的资源由调用方负责。取消会在 `Cancel()` 返回前释放已登记资源，仍在运行的阶段可读取取消令牌；需要等待底层 I/O 才能安全释放的资源，由该阶段在操作结束后清理。清理按逆注册顺序执行。阶段失败会保留原异常，清理异常一起记录在结果中。成功路径的临时资源清理失败时，流程回收全部可交接资源并返回失败。

## 测试

在宿主的 `testables` 添加 `com.gonglei.ggframework.ggclient.startup`，运行 Unity Test Runner 的 Edit Mode 测试。测试覆盖执行顺序、阶段失败、重试、取消后迟到的成功和异常，以及释放中的请求失效。交接测试还覆盖一次领取、清理顺序、未领取交接的回收、取消时的资源释放和迟到资源隔离。
