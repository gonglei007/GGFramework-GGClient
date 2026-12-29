# GGFramework-GGClient

[统一内存监控接入](Memory/README.md) · 与工作区 Core 配套的源码版本，包含主线程采样、软预算和低内存回收。

GGFramework 的客户端流程模块。通过独立 UPM 包组合启动、运行、流程切换与恢复。宿主定义服务、场景和业务规则，单机可完全省去认证和网络适配器。

[![ClientStartup v0.1.0-preview.2](https://img.shields.io/badge/ClientStartup-v0.1.0--preview.2-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2) [![ClientRuntime v0.1.2](https://img.shields.io/badge/ClientRuntime-v0.1.2-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/tree/runtime-v0.1.2) [![ClientFlow v0.1.0-preview.2](https://img.shields.io/badge/ClientFlow-v0.1.0--preview.2-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/tree/flow-v0.1.0-preview.2) [![ClientRecovery v0.1.0-preview.2](https://img.shields.io/badge/ClientRecovery-v0.1.0--preview.2-2563eb)](https://github.com/gonglei007/GGFramework-GGClient/tree/recovery-v0.1.0-preview.2)

**[发布状态](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/package-status.md#ggclient)**　ClientRuntime 使用补丁版本，其他三个包仍为公开预览。ClientStartup 单独发布，三个运行期包分别使用带包名前缀的标签。

[框架迭代计划与当前任务](https://github.com/gonglei007/GGFramework-Docs/blob/main/roadmap/project-milestone-backlog.md)

## 选择客户端包

| 包 | 依赖 | 用途 |
| --- | --- | --- |
| [ClientStartup](ClientStartup/README.md) | Core | 启动阶段、失败清理、成功交接 |
| [ClientRuntime](ClientRuntime/README.md) | Core | 模块生命周期、前后台、重启与会话资源管理。0.1.0 新增任务替换和播放生命周期，最低 Unity 6000.3.13f1 |
| [ClientFlow](ClientFlow/README.md) | ClientRuntime | 异步准备、进度、取消和失败回退 |
| [ClientRecovery](ClientRecovery/README.md) | ClientRuntime | 会话内合并恢复请求、有限重试和重新登录决策 |

ClientFlow 和 ClientRecovery preview.2 接受 IClientContext，依赖 ClientRuntime [0.1.2](ClientRuntime/README.md)，最低 Unity 6000.3.13f1。此前三个运行期包的 UPM 版本均为 `0.1.0-preview.1`，分别使用 [runtime-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/runtime-v0.1.0-preview.1)、[flow-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/flow-v0.1.0-preview.1) 和 [recovery-v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/recovery-v0.1.0-preview.1)。无前缀的 v0.1.0-preview.1 和 v0.1.0-preview.2 标签仅对应 ClientStartup。[六种安装组合与原地回退](Validation/README.md)

```mermaid
flowchart LR
    A[启动尝试] -->|成功并领取交接| S[运行期会话]
    R[GameClient] --> M[全局模块]
    R --> S
    S --> F[场景流程]
    S --> C[恢复协调器]
    S -->|更换账号| N[新会话]
    R -->|停止| D[使回调失效并逆序释放]
```

启动和运行可独立使用。大厅接收交接后，将其登记在 Session。换账号时只结束会话和所属场景，客户端服务可继续运行。退出时停止所有模块。

- [GGFramework Core](https://github.com/gonglei007/GGFramework-Core)
- [Demo 客户端启动体验](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md)

## ClientStartup 启动流程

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

`StartupFlow` 管理阶段顺序、进度和尝试归属。产品适配器定义各阶段的网络、更新、资源加载及初始化逻辑，在发布异步结果前检查 `StartupContext.IsCurrent`。重试从第一个阶段开始。

Demo 通过 `StartupSettings.json` 配置更新来源、超时、下载重试、回退策略和目标大厅。启动阶段依次检查本地数据、执行更新并加载资源、初始化大厅数据。启用回退时，Demo 的热更适配器可在更新校验失败后读取本次已安装的 v1，再完成启动。 [ClientStartup 接入指南](ClientStartup/README.md) · [Demo 启动体验](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md)

preview.2 增加每次尝试的临时资源和大厅交接。宿主可为阶段取得的资源登记归属，只有当前尝试成功时才允许领取交接。[资源交接 API](ClientStartup/README.md#启动资源与大厅交接) · [preview.2 发布](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2)

## Demo 默认入口与产品接线

Demo 的 **Play Showcase** 和 Windows Player 默认进入 `ClientStartup.unity`。开发者在同一场景选择离线或联机，成功后进入同一大厅。[Demo 启动指南](https://github.com/gonglei007/GGFramework-Demo/blob/ca561116681d09bef9e30c1779c9a6175a71148d/documents/client-startup-showcase.md)

| 启动方式 | 宿主接线 | 大厅交接 |
| --- | --- | --- |
| 离线 | 单机宿主只需 Core 与 ClientStartup，可注册读档、资源加载及初始化阶段。Demo 离线启动跳过游戏服认证。 | 启动数据 |
| 联机 | 按需挂载 GGUser 的启动适配包。在数据加载之后、初始化大厅之前，用 `GameServerStartup.CreateStage` 接入渠道票据、认证传输及会话工厂。 | 启动数据和已登录的 `GameServerSession` |

宿主通过 `TryTakeHandoff` 领取当前成功尝试的资源并交给大厅。联机大厅用交接会话读取受保护资料，卸载时释放会话。失败、取消和迟到结果由启动尝试的生命周期处理。[GGUser 启动适配包](https://github.com/gonglei007/GGFramework-GGUser/blob/a6ace652db0fbdc1a70ddab696833a858312f079/Startup/README.md)

模块可以独立体验。Editor 使用 **GGFramework → Demo → Modules** 下的 **Play Feature Lobby** 和 **Play UGUI Sample**。Windows Player 分别使用 `--showcase-lobby` 和 `--ugui`。UGUI 返回时回到启动场景。

## 运行期独立验收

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
