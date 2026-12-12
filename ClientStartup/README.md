# ClientStartup 0.1.0-preview.1

在 Unity 6000.7 项目的 `Packages/manifest.json` 中增加两项依赖。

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

## 测试

在宿主的 `testables` 添加 `com.gonglei.ggframework.ggclient.startup`，运行 Unity Test Runner 的 Edit Mode 测试。测试覆盖执行顺序、阶段失败、重试、取消后迟到的成功和异常，以及释放中的请求失效。
