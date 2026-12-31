# ClientStartup 0.1.0-preview.2

按注册顺序执行启动阶段。每次尝试独立管理资源，失败或取消时清理，成功后由宿主领取需要留给大厅的资源。

[`v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2) · [组合安装与回退](../Validation/README.md) · [Demo · 启动交接](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#启动时序与大厅交接) · [GGClient 总览](../README.md)

## 通过 Git 安装

最低 Unity `6000.7`。仅依赖 Core `0.4.0-preview.3`，可单独使用。把以下条目合并到宿主 `Packages/manifest.json` 的 `dependencies`，保留已有依赖。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.startup": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientStartup#v0.1.0-preview.2"
  }
}
```

Unity 解析后，在 `Packages/packages-lock.json` 核对 `source` 为 `git`，`version` 以所选标签结尾，ClientStartup 的 `hash` 为 [`74628d0`](https://github.com/gonglei007/GGFramework-GGClient/commit/74628d0aa0b03358f5da8c00f579762f3ce4746e)。清单与锁文件一起提交。

如果宿主脚本使用自定义程序集定义，在对应的 `.asmdef` 中引用 `GGFramework.GGClient.Startup`。

纯单机启动只需上述两个包。联机项目可按需挂载 [GGUser 启动适配包](https://github.com/gonglei007/GGFramework-GGUser/blob/a5af63f08d8e0991881077d2596774a21e53c51e/Startup/README.md)，由宿主提供会话工厂与认证传输。

## 最小启动流程

下面的代码放在主线程调用的 `async Task` 方法中。引入 `GGFramework.GGClient.Startup`，由宿主提供两个接受 `CancellationToken` 并返回 `Task` 的阶段函数，以及同步的 `EnterLobby()`。需要直接运行时，可复制[空场景示例](../README.md#跑通离线启动)。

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

<p align="center">
  <a href="../images/startup-sequence.png"><img src="../images/startup-sequence.png" width="480" alt="一次启动尝试的阶段执行、资源交接、失败和取消路径"></a>
</p>

[高清 PNG](../images/startup-sequence.png) · [SVG 源图](../images/startup-sequence.svg)

从 Unity 主线程创建、运行、取消和释放流程。阶段可读取 `CancellationToken` 终止实际工作，并应在主线程用 `IsCurrent` 检查迟到结果的归属，再发布状态或产生副作用。取消会立即让该阶段失去归属。忽略取消的阶段完成后，旧尝试返回 `Cancelled`，不会推进后续步骤或修改新尝试的进度。调用方若也会并发等待多个尝试，应在更新 UI 或切场景前确认结果仍属于其当前请求。

`Current` 提供当前阶段和已完成阶段数。失败返回阶段名与异常。需要中止当前尝试时先调用 `Cancel()`，再调用 `RunAsync()` 从第一个阶段重试，由产品适配器决定如何复用已完成的工作、何时回退，以及如何清理临时资源。流程的拥有者退出时调用 `Dispose()`。

宿主通过 `StartupStage` 注册有序阶段，并在成功后决定何时加载大厅。Demo 在创建流程前读取 `StartupSettings.json`，将更新源、下载超时、重试次数、回退策略和目标场景交给自己的适配器。[启动流程图](../README.md#启动与资源交接) · [Demo 配置示例](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#配置启动体验)

## 启动资源与大厅交接

阶段在 Unity 主线程取得资源后，使用 `context.TryOwn(resource)` 注册临时资源。失败、取消和成功都会释放临时资源。调用 `context.TryOwn(resource, transferOnSuccess: true)` 可保留大厅仍需使用的资源。失败或取消时也会释放这些资源。每个实例只登记一次，撤销持有后避免继续访问。过期阶段提交新取得的资源时，`TryOwn` 会立即释放它并返回 `false`。

下面是有保留资源时的另一条成功路径，用它替换上例从 `RunAsync()` 到进入大厅的部分。宿主维护本次请求编号 `request` 和最新编号 `currentRequest`，并在 `lobby` 上提供 `Task OpenAsync(StartupHandoff handoff)`。只有打开成功才把所有权交给大厅。使用 ClientRuntime 时可[登记到当前会话](../ClientRuntime/README.md#资源交接与切换账号)。

```csharp
var result = await startup.RunAsync();
if (request == currentRequest && result.State == StartupState.Succeeded &&
    startup.TryTakeHandoff(result, out var handoff))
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

只有最新成功结果能领取交接一次。没有登记保留资源时，流程仍可成功，`TryTakeHandoff` 返回 `false`。阶段把供大厅读取的数据引用放在本次请求上，`StartupHandoff` 负责这些资源的释放。开始新尝试或释放流程时，框架回收尚未领取的交接。已领取的资源由调用方负责。取消会在 `Cancel()` 返回前释放已登记资源，仍在运行的阶段可读取取消令牌。需要等待底层 I/O 才能安全释放的资源，由该阶段在操作结束后清理。清理按逆注册顺序执行。阶段失败会保留原异常，清理异常一起记录在结果中。成功路径的临时资源清理失败时，流程回收全部可交接资源并返回失败。取消时的清理异常通过被取消尝试的 `RunAsync()` 返回值中的 `Error` 查看。已经领取的 `StartupHandoff.Dispose()` 会尝试释放全部资源，最后汇总异常。

## 从 preview.1 升级或回退

升级时保留同一宿主、Core 依赖和 `packages-lock.json`，在项目 manifest 中将 ClientStartup 的 Git 引用从 [`#v0.1.0-preview.1`](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1) 改到 `#v0.1.0-preview.2`，让 Unity 重新解析。原有阶段、取消和重试 API 可以继续使用，资源交接由宿主按需接入。

回退前先检查可选适配器的依赖，GGUser Startup preview.2 要求 ClientStartup preview.2。先移除或回退依赖它的适配器，再恢复兼容 preview.1 的宿主代码，撤去对 `TryOwn`、`TryTakeHandoff` 和 `StartupHandoff` 的使用。将 Git 引用切回 `#v0.1.0-preview.1`，让 Unity 更新原锁文件，再核对旧标签解析到 `5f4b79b`。已经交接给大厅的资源，仍由其拥有者在退出时释放。

## 测试

在 `Packages/manifest.json` 顶层的 `testables` 列表中加入 `com.gonglei.ggframework.ggclient.startup`。安装 Unity Test Framework `1.6.0` 后，在 Test Runner 的 Edit Mode 选择 `GGFramework.GGClient.Startup.Tests`，当前包有 12 项测试。

测试覆盖执行顺序、阶段失败、重试、取消后迟到的成功和异常，以及释放中的请求失效。交接测试还覆盖一次领取、清理顺序、未领取交接的回收、取消时的资源释放和迟到资源隔离。
