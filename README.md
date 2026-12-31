# GGFramework-GGClient

[![ClientStartup v0.1.0-preview.2](https://img.shields.io/badge/ClientStartup-v0.1.0--preview.2-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2) [![ClientRuntime v0.1.3](https://img.shields.io/badge/ClientRuntime-v0.1.3-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/tree/runtime-v0.1.3) [![ClientFlow v0.1.0-preview.3](https://img.shields.io/badge/ClientFlow-v0.1.0--preview.3-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/tree/flow-v0.1.0-preview.3) [![ClientRecovery v0.1.0-preview.3](https://img.shields.io/badge/ClientRecovery-v0.1.0--preview.3-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/tree/recovery-v0.1.0-preview.3)

GGClient 帮你组织游戏从启动、进入大厅、切换场景到退出的全过程。你可以只用 ClientStartup 跑通离线启动，也可以按需加入会话管理、切场和断线恢复。具体加载哪些资源、如何登录、何时进入游戏，由宿主决定。

[选择模块](#核心能力与模块职责) · [快速开始](#快速开始) · [单机与联机](#单机与联机接入) · [体验 Demo](#demo-体验入口) · [统一内存监控](#统一内存监控) · [验收记录](#运行期独立验收) · [迭代计划](#迭代计划)

## 客户端全生命周期

以 Demo 的「云海航线」为例，沿图从上往下读。离线和联机共用一个大厅，联机路径多一次认证。切换账号时可以保留全局服务，退出游戏时再停止整个客户端。

<p align="center">
  <a href="images/client-lifecycle.svg"><img src="images/client-lifecycle.png" width="600" alt="从离线或联机启动到大厅、闯关、恢复、换号与退出"></a>
</p>

<p align="center"><a href="images/client-lifecycle.png">PNG 原图</a> · <a href="images/client-lifecycle.svg">SVG 源图</a></p>

## 核心能力与模块职责

| 想解决的问题 | 选择的包 | 宿主负责 |
| --- | --- | --- |
| 启动失败后如何清理，成功后哪些资源留给大厅？ | [ClientStartup](ClientStartup/README.md) 按顺序执行阶段，隔离每次尝试 | 注册阶段，决定重试或回退，领取交接 |
| 换号时如何释放账号资源并保留全局服务？ | [ClientRuntime](ClientRuntime/README.md#注册运行与停止) 管理模块、前后台事件和资源作用域 | 注册模块，将资源登记在合适的作用域 |
| 新场景没准备好时如何保留原场景？ | [ClientFlow](ClientFlow/README.md#接入) 管理候选流程、进度和提交 | 实际加载、展示和卸载 Unity 场景 |
| 回到前台又收到重连通知时如何避免重复恢复？ | [ClientRecovery](ClientRecovery/README.md#接入) 合并并发请求并限制重试次数 | 验证会话、恢复订阅、补拉数据，决定是否回到登录页 |

## 模块依赖与安装选择

箭头指向被依赖的包。ClientStartup 和 ClientRuntime 可分别安装。已有启动流程的项目可以直接从 ClientRuntime 开始，按需加装 ClientFlow 或 ClientRecovery。

<p align="center">
  <a href="images/client-packages.svg"><img src="images/client-packages.png" width="600" alt="四个客户端包对 Core 的依赖与可选的 GGUser 和内存监控接入"></a>
</p>

<p align="center"><a href="images/client-packages.png">PNG 原图</a> · <a href="images/client-packages.svg">SVG 源图</a></p>

**版本选择**　ClientRuntime 单独使用时最低支持 Unity `6000.3.13f1`。ClientStartup、ClientFlow 和 ClientRecovery 要求 Unity `6000.7`。ClientRuntime 已发布补丁版本，其他三个包处于公开预览阶段。各包版本见[发布状态](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/package-status.md#ggclient)。无前缀的 `v0.1.0-preview.1` 和 `v0.1.0-preview.2` 标签只对应 ClientStartup。

## 快速开始

### 跑通离线启动

在 Unity `6000.7` 项目的 `Packages/manifest.json` 中，将下面两项合并到已有的 `dependencies`。保留项目的其他依赖。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.startup": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientStartup#v0.1.0-preview.2"
  }
}
```

把下面的组件保存为 `StartupExample.cs`，挂到空场景中的 GameObject 上，点击 Play。在 Console 中依次看到「检查本地数据」「初始化大厅」「进入大厅」即可确认阶段顺序。把两个示例阶段替换为项目实际的异步操作。

```csharp
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using UnityEngine;

public sealed class StartupExample : MonoBehaviour
{
    private async void Start()
    {
        using var flow = new StartupFlow(new[]
        {
            new StartupStage("Check", _ => LogStage("检查本地数据")),
            new StartupStage("Init", _ => LogStage("初始化大厅"))
        });

        var result = await flow.RunAsync();
        if (result.State == StartupState.Succeeded)
            Debug.Log("进入大厅");
    }

    private static Task LogStage(string message)
    {
        Debug.Log(message);
        return Task.CompletedTask;
    }
}
```

### 加入运行期能力

保留 [Core](https://github.com/gonglei007/GGFramework-Core)，按需合并下面的条目。只做会话管理时保留 Runtime 一项即可。Flow 和 Recovery 均依赖 Runtime `0.1.3`，两者可独立选装。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.3",
    "com.gonglei.ggframework.ggclient.flow": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientFlow#flow-v0.1.0-preview.3",
    "com.gonglei.ggframework.ggclient.recovery": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRecovery#recovery-v0.1.0-preview.3"
  }
}
```

Unity 完成解析后，在 `Packages/packages-lock.json` 中核对各包的 `source` 和 `hash`。以上三个运行期标签都指向 [284b9b1](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0)。在[安装与验证指南](Validation/README.md#安装与锁文件)查看完整清单、各包提交和[升级与回退步骤](Validation/README.md#升级与回退)。

## 单机与联机接入

| 路径 | 启动阶段 | 大厅接收 |
| --- | --- | --- |
| 离线探索 | 检查本地数据 → 更新与加载 → 预加载大厅资源 → 初始化 | 启动数据和已预加载的资源 |
| 联机探索 | 在数据加载后、预加载大厅资源前，通过 `GameServerStartup.CreateStage` 插入登录阶段 | 同样的资源，另加已登录的 `GameServerSession` |

单机启动可省去 GGUser 和网络适配器。联机宿主按需安装 [GGUser 启动适配包](https://github.com/gonglei007/GGFramework-GGUser/blob/a6ace652db0fbdc1a70ddab696833a858312f079/Startup/README.md)，提供渠道票据、认证传输和会话工厂。大厅用交接的会话请求受保护资料，无需再次登录。

Demo 在创建流程前读取 `StartupSettings.json`，配置更新来源、超时、下载重试、回退策略和目标大厅。启用回退后，更新校验失败时，Demo 的热更适配器可以读取本次已安装的 v1 继续启动。[Demo 启动指南](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md)

## 启动与资源交接

从 Unity 主线程运行 `StartupFlow`。`Current` 提供当前阶段和已完成阶段数。每个阶段把 `CancellationToken` 交给实际的异步操作，写回结果前检查 `StartupContext.IsCurrent`。

<p align="center">
  <a href="images/startup-sequence.svg"><img src="images/startup-sequence.png" width="600" alt="宿主调用 StartupFlow 执行阶段、释放临时资源并领取交接"></a>
</p>

<p align="center"><a href="images/startup-sequence.png">PNG 原图</a> · <a href="images/startup-sequence.svg">SVG 源图</a></p>

- **登记资源**　`context.TryOwn(resource)` 登记临时资源。需要留给大厅时传入 `transferOnSuccess: true`。过期尝试登记的新资源会被立即释放。
- **领取交接**　宿主确认结果仍属于当前请求后，调用 `flow.TryTakeHandoff(result, out var handoff)`。只有成功且有保留资源时才能领取一次。上面的最小示例没有保留资源，启动成功时该方法也会返回 `false`。
- **取消或失败**　取消时调用 `Cancel()`，旧尝试失效并清理资源。失败时检查失败阶段和异常。需要重试时重新调用 `RunAsync()`，从第一个阶段开始。

<details>
<summary>展开查看启动失败、取消和重试的分支</summary>

```mermaid
flowchart TD
    Start["调用 RunAsync<br/>创建本次尝试和 Core 代次令牌"] --> Stage["按注册顺序运行当前阶段<br/>Current 报告阶段名和进度"]
    Stage --> Returned["阶段完成或抛出异常"]
    Returned --> IsCurrent{"仍属于当前尝试？"}
    IsCurrent -->|否| Stale["旧尝试返回 Cancelled<br/>丢弃迟到结果"]
    IsCurrent -->|是| FailedStage{"阶段抛出异常？"}
    FailedStage -->|是| Failed["Failed<br/>释放本次资源并报告异常"]
    FailedStage -->|否| Done{"所有阶段已完成？"}
    Done -->|否| Stage
    Done -->|是| Cleanup["释放临时资源"]
    Cleanup -->|"清理失败"| Failed
    Cleanup -->|"清理通过"| Succeeded["Succeeded<br/>可一次性领取保留资源"]
    Succeeded --> Lobby["调用方确认请求归属后交接给大厅"]

    Stage -.->|用户取消| Cancel["调用 Cancel<br/>使旧代次失效、通知取消并释放本次资源"]
    Cancel --> Cancelled["Current 立即变为 Cancelled"]
    Cancelled -->|调用方重试| Start
    Failed -->|调用方重试| Start
```

</details>

[资源交接 API](ClientStartup/README.md#启动资源与大厅交接) · [ClientStartup preview.2 发布](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2)

## 运行期资源作用域

`GameClient` 启动后，模块和账号会话各自持有资源。Demo 通过 `client.SessionContext.Own(handoff)` 将启动资源交给当前会话。场景、页面和单局都可以随账号结束，也可以各自提前结束。

<p align="center">
  <a href="images/runtime-scopes.svg"><img src="images/runtime-scopes.png" width="600" alt="全局模块、账号会话及其场景、页面、单局资源的释放时机"></a>
</p>

<p align="center"><a href="images/runtime-scopes.png">PNG 原图</a> · <a href="images/runtime-scopes.svg">SVG 源图</a></p>

框架管理根、模块和会话的生命周期。业务通过 `IClientContext` 借用上下文，用 `Own` 登记资源，用 `Defer` 登记清理动作。需要提前结束一组工作时，用 `CreateChild("Round")` 创建并自行释放子作用域。切换账号调用 `ReplaceSession()`，退出调用 `Stop()`。[资源交接与切换账号](ClientRuntime/README.md#资源交接与切换账号)

### 切场与回滚

`ClientFlow.SwitchAsync` 在候选阶段的 `stage.Context` 中准备资源，通过 `stage.Report` 报告进度。提交成功后再清理旧作用域。准备失败或取消时仅释放候选资源，原场景继续有效。宿主应在提交前保留原场景，提交后检查 `LastExitError`。

### 前台恢复与断线重连

把 `ClientRecovery` 绑定到当前会话。前台恢复与断线重连共用一次 `RecoverAsync`，由宿主依次验证会话、恢复订阅和补拉遗漏数据。瞬时故障返回 `Retry`，认证失效返回 `LoginRequired`，重试耗尽得到 `Exhausted`。只重放明确允许的操作，登录和支付不自动重放。

## Demo 体验入口

在 [GGFramework-Demo](https://github.com/gonglei007/GGFramework-Demo) 的 Unity 工程中选择 **GGFramework → Demo → Play Showcase**，或直接启动 Windows Player。默认场景为 `ClientStartup.unity`。Demo 固定的 ClientStartup 提交 [7c3f47e](https://github.com/gonglei007/GGFramework-GGClient/commit/7c3f47e9ca44938930c9030b869ed7c4409cc77c) 与 `v0.1.0-preview.2` 的运行时代码一致。

| 体验目标 | 操作与预期 |
| --- | --- |
| 离线闯关 | **云海航线 → 离线探索 → 启程 → 晴空港 → 星轨挑战**。通关后回到大厅，再次进入查看记录。 |
| 联机续玩 | 选择 **联机探索**，进入同一关卡。在 Editor 或开发版中命中一次后点 **模拟断线**，观察暂停与恢复。[断线续玩与换号](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/star-flight.md#断线续玩与换号) |
| 独立体验模块 | Editor 通过 **GGFramework → Demo → Modules** 选择 **Play Feature Lobby** 或 **Play UGUI Sample**。Windows Player 分别使用 `--showcase-lobby` 或 `--ugui`。UGUI 返回时回到启动场景。 |

[Demo 启动体验](https://github.com/gonglei007/GGFramework-Demo/blob/ca561116681d09bef9e30c1779c9a6175a71148d/documents/client-startup-showcase.md) · [星轨挑战续玩验收](https://github.com/gonglei007/GGFramework-Demo/blob/a3ed6f8d14b58adec6860ce454d7d92d89d5fc18/documents/showcase-verification.md#i6-02-星轨续玩)

## 统一内存监控

需要查看各模块的用量和回收效果时，再接入 [GGClient Memory](Memory/README.md)。这是与 Core Memory 配套的独立源码包。安装 ClientRuntime 后，按指南依次引入 Core 和 GGClient 的 `Memory~/package.json`，再注册业务模块。

每个客户端创建一个监控器。启动后在主线程的 `Update` 中调用 `Tick`，停止时调用 `Dispose`。总预算与各模块的局部软预算独立生效。[独立 GPU 预算](Memory/README.md#独立-gpu-预算) · [Android 与 iOS](Memory/README.md#android-与-ios)

## 运行期独立验收

### 当前标签与原地回退

Unity `6000.7.0f1` 下，[六种公开 Git 安装组合](Validation/README.md#当前标签验收)全部通过。Runtime `0.1.3`、Flow 与 Recovery `0.1.0-preview.3` 配合 ClientStartup `0.1.0-preview.2` 时，完整组合 Edit Mode **50/50**，Editor 和 Windows x64 Mono Player 各 **15/15**。上一组发布版和首批预览版的[两条升级回退路径](Validation/README.md#同工程往返记录)均恢复到初始锁文件。

[复现六种组合](Validation/README.md#六种空工程组合) · [机器可读验收摘要](Validation/release-284b9b1.json)

### 历史安装记录

以下记录保留当时的版本和验证环境。[六种安装组合与原地回退](Validation/README.md#历史验收)中的首批运行期标签为 [runtime-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/runtime-v0.1.0-preview.1)、[flow-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/flow-v0.1.0-preview.1) 和 [recovery-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/recovery-v0.1.0-preview.1)。

### 运行期 0.1.0-preview.1 公开 Git 验收

2026-12-14，Unity `6000.7.0f1`。先按[候选提交 655730c](https://github.com/gonglei007/GGFramework-GGClient/commit/655730ce3577d6776933671047d7cf565349e41f)，再按上方三个包各自的发布标签，分别从六个空工程安装。[六种组合](Validation/README.md#在空工程复现)的包集合、版本、锁文件提交、Edit Mode 测试和两端行为检查均通过。完整组合通过 **40/40** 项测试（含 3 项跨包测试），Editor 与 Windows x64 Mono Player 各 **15/15**。覆盖启动资源交接、换账号时同时取消切场与恢复、父作用域清理期间拒绝旧任务的同步结果。

另用同一完整工程保留 `Library` 和原锁文件，从 `38de9aa` 切到三个发布标签，再退回 `38de9aa`。Core 和 ClientStartup 始终固定在 `v0.4.0-preview.3` 和 `v0.1.0-preview.2`。三个阶段仅运行各版本自带的包级测试，依次通过 **26/26、37/37、26/26**，各阶段 Editor 与 Player 的行为检查均为 **15/15**。回退后锁文件与切换前完全一致。旧提交缺少本版的清理修复，回退仅用于兼容排查。

### 开发提交 38de9aa 的本地路径组合

Unity 6000.7.0f1 空工程只安装 Core、Runtime、Flow 和 Recovery 以及 Unity 测试依赖。三个包的 Edit Mode 测试 14/14 通过。Editor 与 Windows x64 Mono Player 各通过 8/8 项检查，覆盖启动、挂起、恢复、流程失败回退、瞬时故障恢复、换会话、重启和重复停止。

## 验收

### Demo 运行期标签切换远端回归

2026-12-14，Demo `main` 提交 [`b3b91c9`](https://github.com/gonglei007/GGFramework-Demo/commit/b3b91c9ea3863b1fd7286ac7bb6f7012560945e4) 将 ClientRuntime、ClientFlow 和 ClientRecovery 从开发提交 `38de9aa` 切换到各自的 `0.1.0-preview.1` 标签。[Demo 锁文件](https://github.com/gonglei007/GGFramework-Demo/blob/b3b91c9ea3863b1fd7286ac7bb6f7012560945e4/unity_project/Packages/packages-lock.json)中三个包均解析到 [`655730c`](https://github.com/gonglei007/GGFramework-GGClient/commit/655730ce3577d6776933671047d7cf565349e41f)。

一次性 Windows runner 使用 Unity `6000.7.0f1` 完成远端回归，**11/11 阶段通过**。启动与运行期断言在 Editor（`editor-startup`）通过 **33/33**，在 Windows x64 Mono Player（`player-startup`）通过 **33/33**。两端均覆盖离线启动、联机会话交接、旧回调隔离、初始化失败回滚、切场回退、503 重试和换账号清理。

Edit Mode **215/215**，其中三个运行期包共 25 项测试，包含新增的 11 项边界测试。音频 Play Mode **15/15**。[GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49210889709) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49210889709/job/151409379436) · [Demo 验收记录](https://github.com/gonglei007/GGFramework-Demo/blob/7313db09d2b115728aa680d85155b3d200ab0004/documents/showcase-verification.md#ggclient-运行期标签切换远端-unity-regression)

### GGClient 运行期远端回归

2026-12-14，Demo `main` 提交 [`797f11c`](https://github.com/gonglei007/GGFramework-Demo/commit/797f11c991f63fe143a973470298fa2375922ba7) 在一次性 Windows runner 上使用 Unity `6000.7.0f1` 完成回归，**11/11 阶段通过**。Editor 和 Windows x64 Mono Player 的启动与运行期断言各 **33/33**，包含原有 25 项启动检查和新增 8 项运行期检查。[GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49197932375) · [实际 Unity 作业](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49197932375/job/151349859489) · [Demo 验收记录](https://github.com/gonglei007/GGFramework-Demo/blob/70129401183b77763ca95d87c97970f0cf294e4e/documents/showcase-verification.md#ggclient-运行期远端-unity-regression)

- **模块回滚与重启**。初始化失败后释放已取得的资源。重启后旧会话回调失效，重复停止只释放一次。大厅模块可挂起并恢复运行。
- **场景切换**。目标场景准备失败时保留训练场，成功切换到补给站后才卸载训练场。
- **会话恢复与清理**。受保护的资料请求首次返回 HTTP 503 后，复用交接会话重试一次成功。切换账号时旧会话失效，登录状态和启动数据清空，补给站卸载，客户端全局服务仍可用。

### ClientStartup 默认入口远端回归

Demo `main` 的 `3bd235c` 在 Unity `6000.7.0f1` 的远端回归 **11/11 阶段通过**。Editor 和 Windows x64 Mono Player 的启动断言各 **25/25**，覆盖默认入口、离线启动、联机会话交接、启动场景卸载及取消后隔离迟到结果。独立功能大厅冒烟为 Editor **119/119**、Player **118/118**，Player 独立 UGUI **14/14**。[GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/49128583320) · [Demo 验收记录](https://github.com/gonglei007/GGFramework-Demo/blob/ca561116681d09bef9e30c1779c9a6175a71148d/documents/showcase-verification.md#远端-unity-regression)

### preview.2 独立安装与原地升级

2026-12-14 使用 Unity `6000.7.0f1` 验证两个独立空宿主。空工程从公开 Git 安装候选 `7c3f47e`。另一宿主保留工程和 UPM 锁文件，先安装 preview.1，再升级到候选，最后切回 preview.1。各阶段均核对 Core 和 ClientStartup 的 Git 解析结果，宿主未安装或加载 GGUser。

| 路径 | ClientStartup Edit Mode | Editor 宿主 | Windows x64 Mono Player |
| --- | ---: | ---: | ---: |
| 空工程安装候选 | 12/12 | 10/10 | 10/10 |
| 原地升级前的 preview.1 | 5/5 | 5/5 | 5/5 |
| 同宿主升级到候选 | 12/12 | 10/10 | 10/10 |
| 同宿主回退到 preview.1 | 5/5 | 5/5 | 5/5 |

兼容宿主验证阶段进度、失败、取消及重试时的旧结果隔离。候选另验证释放临时资源、一次领取交接、启动流程释放后大厅资源仍有效，以及大厅释放资源一次。[安装与回退步骤](ClientStartup/README.md#从-preview1-升级或回退)

### preview.1 历史验收

`v0.1.0-preview.1` 在 Unity `6000.7.0f1` 的空宿主通过 5 项包级 Edit Mode 测试。Demo 从 Git 标签安装该版本，独立克隆通过全部 11 个回归阶段。Editor 和 Windows x64 Player 各通过 7 条启动断言，验证正常进入大厅、更新校验失败后读取 v1 并进入大厅，以及取消后迟到结果无法推进重试。 [发布页](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1) · [Demo 集成提交](https://github.com/gonglei007/GGFramework-Demo/commit/ce49fa0e273b03e7fd9c75960d5beba02859bc2c)

## 迭代计划

[GGFramework 功能迭代计划](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/feature-iterations.md) · [框架迭代计划与当前任务](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/project-milestone-backlog.md)
