# ClientFlow 版本记录

## 0.1.0-preview.3

[`flow-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/flow-v0.1.0-preview.3) · [安装与 API](README.md)

依赖 ClientRuntime `0.1.3`。用 `stage.Context` 借用场景上下文。旧 `stage.Scope` 标记为过时，业务直接释放活动场景作用域会抛出异常。

## 0.1.0-preview.2

推荐传入 GameClient.SessionContext，保留 ClientScope 构造函数以兼容现有调用。准备资源时使用 stage.Context。旧场景退出中触发换号时，已失效的切换以取消结束。

## 0.1.0-preview.1 · 2026-12-14

首个公开预览版，Git 标签 `flow-v0.1.0-preview.1`。依赖 ClientRuntime，可独立于 ClientRecovery 使用。准备阶段提供上一流程数据、进度和资源作用域。失败或取消时保持原场景，成功后提交新场景并报告旧场景的清理异常。

修复父作用域清理期间同步返回的旧场景可能被当作切换成功的问题。补测账号切换、准备和清理同时失败、进度边界与清理重入，共 7 项包级测试。

最低 Unity 6000.7，验证目标为 6000.7.0f1 的 Windows Editor 和 Windows x64 Mono Player。[安装与 API](README.md) · [发布页](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/flow-v0.1.0-preview.1)
