# ClientRecovery 版本记录

## 0.1.0-preview.3

[`recovery-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/recovery-v0.1.0-preview.3) · [安装与 API](README.md)

依赖更新到 ClientRuntime `0.1.3`。恢复接口和重试语义保持不变。

## 0.1.0-preview.2

推荐传入 GameClient.SessionContext，保留 ClientScope 构造函数以兼容现有调用。会话失效时取消待完成的恢复，根作用域不受影响。

## 0.1.0-preview.1 · 2026-12-14

首个公开预览版，Git 标签 `recovery-v0.1.0-preview.1`。依赖 ClientRuntime，可独立于 ClientFlow 使用。同一实例的并发调用合并为一次恢复。只对明确返回 Retry 的操作有限重试，认证失效时返回 LoginRequired，由宿主决定后续流程。

修复父作用域清理期间迟到的成功响应可能恢复旧任务的问题。补测同步和异步异常后的再次恢复、重试预算重置、零预算与非法参数，共 9 项包级测试。

最低 Unity 6000.7，验证目标为 6000.7.0f1 的 Windows Editor 和 Windows x64 Mono Player。[安装与 API](README.md) · [发布页](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/recovery-v0.1.0-preview.1)
