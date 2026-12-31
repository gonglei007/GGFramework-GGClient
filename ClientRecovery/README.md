# ClientRecovery 0.1.0-preview.3

合并同一会话内的并发恢复请求，对明确允许的暂时性故障做有限重试。由宿主决定何时回到登录页。

[`recovery-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/recovery-v0.1.0-preview.3) · [组合安装与回退](../Validation/README.md) · [Demo · 断线恢复](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#联机恢复) · [GGClient 总览](../README.md)

## 通过公开 Git 安装

最低 Unity `6000.7`。直接依赖 ClientRuntime `0.1.3`，可独立于 ClientFlow 使用。把以下条目合并到宿主 `Packages/manifest.json` 的 `dependencies`，保留已有依赖。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.3",
    "com.gonglei.ggframework.ggclient.recovery": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRecovery#recovery-v0.1.0-preview.3"
  }
}
```

Unity 解析后，在 `Packages/packages-lock.json` 核对 `source` 为 `git`，`version` 以所选标签结尾，ClientRecovery 的 `hash` 为 [`284b9b1`](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0)。清单与锁文件一起提交。 [版本变化](CHANGELOG.md)

如果宿主脚本使用自定义程序集定义，在对应的 `.asmdef` 中引用 `GGFramework.GGClient.Recovery` 和 `GGFramework.GGClient.Runtime`。

## 接入

客户端启动完成后，给每个会话创建一个 `OnlineRecovery`。把回到前台和断线重连信号都接到同一实例的 `ResumeAsync`。传入的 `restore` 在一次尝试中验证会话、恢复订阅并补拉数据。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using GGFramework.GGClient.Recovery;

public sealed class OnlineRecovery
{
    private readonly ClientRecovery recovery;
    private readonly Func<CancellationToken, Task<RecoveryResult>> restore;

    public OnlineRecovery(GameClient client,
        Func<CancellationToken, Task<RecoveryResult>> restore)
    {
        this.restore = restore;
        var policy = new RetryPolicy(maxRetries: 3, delayMilliseconds: 650);
        recovery = new ClientRecovery(client.SessionContext, policy);
    }

    public int Attempts => recovery.Attempts;
    public Task<RecoveryResult> ResumeAsync() => recovery.RecoverAsync(restore);
}
```

同一协调器正在恢复时，第二个调用方取得同一任务，传入的新委托不会执行。需要单独重试的资料查询应使用另一个协调器。旧版接受 `ClientScope` 的构造函数仍可用。

## 宿主如何处理结果

| 结果 | 接下来做什么 |
| --- | --- |
| `Restored` | 当前会话仍有效时恢复交互。 |
| `Retry` | 委托用它报告可重试故障。协调器等待后重试，首次调用不占重试额度。 |
| `LoginRequired` | 停止本轮恢复，由宿主与 GGUser 处理重新登录。 |
| `Exhausted` | 已用完额度，由宿主提示用户。示例最多执行 4 次，`Attempts` 包含首次调用。 |

换号或停止客户端会取消等待和对外任务。把令牌传给 I/O，写回前检查发起恢复时保存的 `IClientContext.IsCurrent`。调用方处理 `OperationCanceledException`，其他异常由调用方接收。新会话创建新的协调器。

只重放明确允许的操作。账号刷新交给 GGUser，连接与握手交给 GGNetwork。登录失败、踢下线和支付操作不能按普通瞬时故障自动重放。已有逐帧连接循环可复用 `RetryPolicy.CanRetry` 和 `DelayMilliseconds`。

## 在 Demo 中观察恢复

选择 **联机探索 → 启程 → 全部模块 → 联机恢复**。在 Editor 或开发版先推送积分 +1，再模拟后台断线。等服务端序号到 3 后回到前台，积分补到 6，重复同步不增加积分。离线启动可跳过整个恢复流程。

<p align="center">
  <a href="../images/client-lifecycle.png"><img src="../images/client-lifecycle.png" width="440" alt="联机路径在断线或回到前台时验证会话、恢复订阅并补拉数据"></a>
</p>

[高清 PNG](../images/client-lifecycle.png) · [SVG 源图](../images/client-lifecycle.svg) · [重连等待期间换号](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#重连等待时退出或换号)

## 测试

在 `Packages/manifest.json` 顶层的 `testables` 列表中加入 `com.gonglei.ggframework.ggclient.recovery`。安装 Unity Test Framework `1.6.0` 后，在 Test Runner 的 Edit Mode 选择 `GGFramework.GGClient.Recovery.Tests`，当前包有 10 项测试。
