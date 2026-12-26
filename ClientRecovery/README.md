# ClientRecovery 0.1.0-preview.2

推荐传入 GameClient.SessionContext，保留 ClientScope 构造函数以兼容现有调用。会话失效时取消待完成的恢复，根作用域不受影响。

## 通过公开 Git 安装

Unity 6000.7 及以上。将下面的依赖合并到宿主的 `Packages/manifest.json`。依赖 ClientRuntime，可独立于 ClientFlow 使用。同一实例的并发调用合并为一次恢复。只对明确返回 Retry 的操作有限重试，认证失效时返回 LoginRequired，由宿主决定后续流程。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.2",
    "com.gonglei.ggframework.ggclient.recovery": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRecovery#recovery-v0.1.0-preview.2"
  }
}
```

核对 `packages-lock.json` 中各项的 `source` 为 `git`、`version` 以所选标签结尾，`hash` 对应标签指向的提交。将锁文件一同纳入版本控制。[版本变化](CHANGELOG.md) · [组合安装与回退](https://github.com/gonglei007/GGFramework-GGClient/blob/recovery-v0.1.0-preview.2/Validation/README.md)

## 接入

同一会话下每一种恢复操作使用单独的协调器。以下示例中的 `client` 是已启动的 [GameClient](https://github.com/gonglei007/GGFramework-GGClient/blob/runtime-v0.1.2/ClientRuntime/README.md)。

```csharp
using GGFramework.GGClient.Recovery;

var policy = new RetryPolicy(maxRetries: 3, delayMilliseconds: 650);
var recovery = new ClientRecovery(client.Session, policy);
var result = await recovery.RecoverAsync(RestoreProfileAsync);
```

宿主提供 `Task<RecoveryResult> RestoreProfileAsync(CancellationToken cancellation)`。验证恢复后返回 Restored，暂时性故障返回 Retry，认证失效返回 LoginRequired。重试耗尽返回 Exhausted。异常直接传给调用方。首次调用不计入重试次数，Attempts 包含首次调用。会话结束会取消等待和对外任务，宿主应将取消令牌传入 I/O 并在写回前核对会话。

只重试允许重放的操作。账号刷新交给 GGUser，连接与握手交给 GGNetwork。登录失败、踢下线和支付操作不能按普通瞬时故障自动重放。已有逐帧连接循环可复用 RetryPolicy.CanRetry 和 DelayMilliseconds。

Recovery preview.3 与 Flow preview.3 统一依赖 Runtime 0.1.3。
