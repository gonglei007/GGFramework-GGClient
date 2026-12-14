# ClientRecovery 0.1.0-preview.1

按[安装说明](../ClientRuntime/README.md)添加 Core、Runtime 和 Recovery。为同一会话下的每一种恢复操作分别创建一个协调器，同一实例的并发调用共享首个任务。

```csharp
using GGFramework.GGClient.Recovery;

var policy = new RetryPolicy(maxRetries: 3, delayMilliseconds: 650);
var recovery = new ClientRecovery(client.Session, policy);
var result = await recovery.RecoverAsync(RestoreProfileAsync);
```

宿主提供 `Task<RecoveryResult> RestoreProfileAsync(CancellationToken cancellation)`。验证恢复后返回 Restored，暂时性故障返回 Retry，认证失效返回 LoginRequired。重试耗尽返回 Exhausted。异常直接传给调用方。首次调用不计入重试次数，Attempts 包含首次调用。会话结束会取消等待和对外任务，宿主应将取消令牌传入 I/O 并在写回前核对会话。

只重试允许重放的操作。账号刷新交给 GGUser，连接与握手交给 GGNetwork。登录失败、踢下线和支付操作不能按普通瞬时故障自动重放。已有逐帧连接循环可复用 RetryPolicy.CanRetry 和 DelayMilliseconds。
