# GGFramework-GGClient

GGFramework 的客户端流程模块。首个 [ClientStartup UPM 预览包](ClientStartup/README.md) 负责依次执行启动阶段、报告进度、取消和重试。产品通过阶段适配器接入自己的版本、网络、资源、账号和场景服务。

- [GGFramework Core](https://github.com/gonglei007/GGFramework-Core)
- [Demo 客户端启动体验](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md)

## 验收

`v0.1.0-preview.1` 在 Unity `6000.7.0f1` 的空宿主通过 5 项包级 Edit Mode 测试。Demo 从 Git 标签安装该版本，独立克隆通过全部 11 个回归阶段。Editor 和 Windows x64 Player 各通过 7 条启动断言，验证正常进入大厅、更新校验失败后读取 v1 并进入大厅，以及取消后迟到结果无法推进重试。 [发布页](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1) · [Demo 集成提交](https://github.com/gonglei007/GGFramework-Demo/commit/ce49fa0e273b03e7fd9c75960d5beba02859bc2c)
