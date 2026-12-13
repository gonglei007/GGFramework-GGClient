# GGFramework-GGClient

GGFramework 的客户端流程模块。首个 [ClientStartup UPM 预览包](ClientStartup/README.md) 负责依次执行启动阶段、报告进度、取消和重试。产品通过阶段适配器接入自己的版本、网络、资源、账号和场景服务。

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

preview.2 开发版本增加每次尝试的临时资源和大厅交接。宿主可为阶段取得的资源登记归属；只有当前尝试成功时才允许领取交接。[资源交接 API](ClientStartup/README.md#启动资源与大厅交接preview2-开发版)

## 验收

`v0.1.0-preview.1` 在 Unity `6000.7.0f1` 的空宿主通过 5 项包级 Edit Mode 测试。Demo 从 Git 标签安装该版本，独立克隆通过全部 11 个回归阶段。Editor 和 Windows x64 Player 各通过 7 条启动断言，验证正常进入大厅、更新校验失败后读取 v1 并进入大厅，以及取消后迟到结果无法推进重试。 [发布页](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1) · [Demo 集成提交](https://github.com/gonglei007/GGFramework-Demo/commit/ce49fa0e273b03e7fd9c75960d5beba02859bc2c)
