# ClientRuntime 版本记录

## 0.1.3

[`runtime-v0.1.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/runtime-v0.1.3) · [安装与 API](README.md)

ClientFlow 创建的场景作用域由流程负责释放。业务代码通过 `IClientContext` 登记资源，可自行结束由 `CreateChild` 创建的子作用域。

## 0.1.2

模块作用域与根、会话一样由 GameClient 释放。模块自行释放活动作用域会抛出 InvalidOperationException。

## 0.1.1

新增 IClientContext。保护根与会话的释放权，换会话时先创建新作用域，清理回调失败后仍能停止或重启。

## 0.1.0 · 2026-12-20

最低版本调整为 Unity 6000.3.13f1。新增 ClientTaskSlot、ClientScope.Run 扩展与 ScopedPlayback<TClip>，保留原有 ClientScope 和 GameClient 接口。没有新增 UPM 依赖。

## 0.1.0-preview.1 · 2026-12-14

首个公开预览版，Git 标签 `runtime-v0.1.0-preview.1`。只依赖 Core。独立注册模块，启动失败时回滚已经取得的资源。按模块顺序初始化和恢复，逆序挂起和停止。换账号时释放旧会话和子场景，保留全局服务。

补测多个模块清理同时失败、清理异常后新会话仍可用，共 9 项包级测试。

最低 Unity 6000.7，验证目标为 6000.7.0f1 的 Windows Editor 和 Windows x64 Mono Player。[安装与 API](README.md) · [发布页](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/runtime-v0.1.0-preview.1)
