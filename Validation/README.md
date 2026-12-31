# GGClient 安装、验证与回退

[按能力选包](#按能力选包) · [安装与锁文件](#安装与锁文件) · [升级与回退](#升级与回退) · [当前版本验证](#当前版本验证) · [历史验收](#历史验收)

## 按能力选包

<p align="center">
  <a href="../images/client-packages.png"><img src="../images/client-packages.png" width="520" alt="GGClient 的直接依赖关系与可选的认证、内存监控接入"></a>
</p>

[高清 PNG](../images/client-packages.png) · [SVG 源图](../images/client-packages.svg)

箭头指向直接依赖。下表给出新工程需要安装的最小集合。每行链接都包含可以合并到宿主清单的配置。

| 目标 | 安装集合 | 最低 Unity |
| --- | --- | --- |
| [编排启动与资源交接](../ClientStartup/README.md) | Core + ClientStartup | 6000.7 |
| [管理模块和账号会话](../ClientRuntime/README.md) | Core + ClientRuntime | 6000.3.13f1 |
| [切场与失败回滚](../ClientFlow/README.md) | Core + ClientRuntime + ClientFlow | 6000.7 |
| [恢复订阅与有限重试](../ClientRecovery/README.md) | Core + ClientRuntime + ClientRecovery | 6000.7 |

Flow 和 Recovery 可同时启用。已使用自己的启动器时可以省去 ClientStartup。基础组合无需其他业务模块。游戏服认证按需挂载 [GGUser 启动适配包](https://github.com/gonglei007/GGFramework-GGUser/blob/a5af63f08d8e0991881077d2596774a21e53c51e/Startup/README.md)。[GGClient Memory](../Memory/README.md) 另从源码安装。

## 安装与锁文件

在 Unity `6000.7` 项目中，把需要的条目合并到 `Packages/manifest.json` 的 `dependencies`。用 Git 安装时也要显式列出表中的前置包。完整组合如下。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.startup": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientStartup#v0.1.0-preview.2",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.3",
    "com.gonglei.ggframework.ggclient.flow": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientFlow#flow-v0.1.0-preview.3",
    "com.gonglei.ggframework.ggclient.recovery": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRecovery#recovery-v0.1.0-preview.3"
  }
}
```

Unity 解析后，检查 `Packages/packages-lock.json` 中每一项的 `source` 为 `git`，`version` 与清单中的完整 URL 一致，`hash` 与下表的提交一致。带注解标签应核对指向的提交。将清单和锁文件一起提交。

| 包 | UPM 版本 | Git 标签 | 提交 |
| --- | --- | --- | --- |
| Core | `0.4.0-preview.3` | [`v0.4.0-preview.3`](https://github.com/gonglei007/GGFramework-Core/tree/v0.4.0-preview.3) | [`7bb636f`](https://github.com/gonglei007/GGFramework-Core/commit/7bb636fafc54521676da4e7ac08a7d98e4ad9876) |
| ClientStartup | `0.1.0-preview.2` | [`v0.1.0-preview.2`](https://github.com/gonglei007/GGFramework-GGClient/tree/v0.1.0-preview.2) | [`74628d0`](https://github.com/gonglei007/GGFramework-GGClient/commit/74628d0aa0b03358f5da8c00f579762f3ce4746e) |
| ClientRuntime | `0.1.3` | [`runtime-v0.1.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/runtime-v0.1.3) | [`284b9b1`](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0) |
| ClientFlow | `0.1.0-preview.3` | [`flow-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/flow-v0.1.0-preview.3) | [`284b9b1`](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0) |
| ClientRecovery | `0.1.0-preview.3` | [`recovery-v0.1.0-preview.3`](https://github.com/gonglei007/GGFramework-GGClient/tree/recovery-v0.1.0-preview.3) | [`284b9b1`](https://github.com/gonglei007/GGFramework-GGClient/commit/284b9b17d03226c0cd9bedf2b5a51b06eb379ca0) |

ClientStartup 有独立的 [GitHub 预览发布页](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2)。三个运行期包的当前版本通过各自的 Git 标签安装，共用提交 `284b9b1`。Demo 的 ClientStartup 固定到 [`7c3f47e`](https://github.com/gonglei007/GGFramework-GGClient/commit/7c3f47e9ca44938930c9030b869ed7c4409cc77c)，它与正式标签的运行时代码一致，锁文件里的提交不同。

## 升级与回退

1. 保存当前宿主代码、清单和锁文件。保留同一工程与 `Library`，将 Runtime 更新到 `0.1.3`，同时将已安装的 Flow、Recovery 更新到 `0.1.0-preview.3`。无需加装未使用的包。
2. 将业务代码改用 `client.SessionContext` 和 `stage.Context`，只释放自己创建的子作用域。测试启动失败、切场取消、换号时的旧回调以及退出清理。参考 [Demo 操作步骤](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#运行切场与恢复)。
3. 如需回退，恢复同一基线下的宿主代码、清单与锁文件，重新解析后核对提交。上一组配套版本为 [Runtime 0.1.2](https://github.com/gonglei007/GGFramework-GGClient/tree/runtime-v0.1.2)、[Flow preview.2](https://github.com/gonglei007/GGFramework-GGClient/tree/flow-v0.1.0-preview.2) 和 [Recovery preview.2](https://github.com/gonglei007/GGFramework-GGClient/tree/recovery-v0.1.0-preview.2)。若使用 Memory，先核对其依赖，当前源码要求 Runtime `0.1.3`。
4. ClientStartup 独立升级。需要退到 preview.1 时，先移除依赖交接 API 的代码并检查 GGUser 适配包的版本要求，再按[启动包回退步骤](../ClientStartup/README.md#从-preview1-升级或回退)操作。

## 当前版本验证

从仓库根目录使用 PowerShell 7.2+、Git、已激活的 Unity `6000.7.0f1` 和 Windows Mono 构建支持。修改示例中的 Unity 安装路径。每次使用新的输出目录。以下命令通过 `Candidate` 模式按三个运行期标签共同指向的**提交**验证。Core 和 ClientStartup 仍按标签解析。要验证运行期的标签 URL 本身，请另用上方清单在空工程中安装并对照锁文件。

```powershell
$unity = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
$sha = '284b9b17d03226c0cd9bedf2b5a51b06eb379ca0'
$output = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
foreach ($case in 'Runtime','Flow','Recovery','Trio','StartupRuntime','All') {
    ./Validation/Test-Packages.ps1 -Unity $unity -Output $output -Revision $sha -Mode Candidate -Combination $case
}
```

[验证脚本](Test-Packages.ps1)为每种组合创建独立宿主。下表是脚本要求的数量，实际结果以各次输出的 `result.json`、测试 XML 和两端日志为准。仅 `Runtime` 组合在 `Candidate` 模式下也支持 `6000.3.13f1`。

| Combination | 除 Core 外安装 | 包级 + 跨包测试 | Editor 和 Windows Player 各自检查数 |
| --- | --- | ---: | ---: |
| Runtime | Runtime | 16 + 0 | 6 |
| Flow | Runtime、Flow | 25 + 0 | 9 |
| Recovery | Runtime、Recovery | 26 + 0 | 9 |
| Trio | Runtime、Flow、Recovery | 35 + 2 | 12 |
| StartupRuntime | Startup、Runtime | 28 + 1 | 9 |
| All | Startup、Runtime、Flow、Recovery | 47 + 3 | 15 |

完整组合的 47 项包级测试分别来自 Startup 12、Runtime 16、Flow 9、Recovery 10。另有 [3 项跨包测试](ClientIntegrationTests.cs)。`Tags` 与 `Migration` 固定使用运行期 preview.1，`RuntimeRelease` 固定使用 Runtime 0.1.2。三种模式均用于复现下方历史基线。

## 历史验收

以下保留各版本的原始安装组合、命令和测试数量。复现时使用对应版本的标签，旧命令中的输出路径需指向全新的位置。历史数量不用于判断当前版本是否通过。

### ClientRuntime 0.1.2

当时 RuntimeRelease 为 16 项，Candidate / All 为 49 项。旧 Tags 与 Migration 保持历史版本和计数。

按 [Runtime 0.1.2 安装示例](https://github.com/gonglei007/GGFramework-GGClient/blob/runtime-v0.1.2/ClientRuntime/README.md)安装，使用以下命令复现。

```powershell
$sha = git rev-parse 'runtime-v0.1.2^{commit}'
./Validation/Test-Packages.ps1 -Unity E:/UnityEditors/6000.3.13f1/Editor/Unity.exe -Output E:/UnityChecks/runtime-010 -Revision $sha -Mode RuntimeRelease -Combination Runtime
```

### ClientRuntime preview.2 候选验证记录

本地源码的 ClientRuntime 最低版本为 6000.3.13f1。下方 Git 示例与测试数量保留已发布标签的记录。候选模式仅在 Runtime 单包时额外接受 6000.3.13f1，其他组合使用 6000.7.0f1。候选各组合比表中多 4 项 Runtime 测试，Runtime 共 13 项，All 共 44 项。

2026-12-20 使用本地 Core 0.4.0-preview.3 和 Test Framework 1.6.0，在 6000.3.13f1 下以本地目录加载 Runtime，Edit Mode 通过 13/13。在 6000.7.0f1 下加载同源 Runtime 压缩包和其他三个本地包，Edit Mode 通过 44/44。见[本地验证摘要](runtime-preview2-local.json)。该轮本地验证未推送候选 SHA，未覆盖远端 Git 安装、标签及回退。

### 历史预览版按能力安装

Unity 6000.7.0f1。按需将下面的行合并到 `Packages/manifest.json`。Core 和 ClientRuntime 是运行期基础，Flow、Recovery 互相独立，ClientStartup 只在需要启动编排时加入。各包的 Git 地址都要显式写入宿主清单。六种组合均无需 GGUser、GGNetwork、GGResource、GGUI 或 GGRendering。

```json
{
  "dependencies": {
    "com.gonglei.ggframework.core": "https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3",
    "com.gonglei.ggframework.ggclient.runtime": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRuntime#runtime-v0.1.0-preview.1",
    "com.gonglei.ggframework.ggclient.flow": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientFlow#flow-v0.1.0-preview.1",
    "com.gonglei.ggframework.ggclient.recovery": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientRecovery#recovery-v0.1.0-preview.1",
    "com.gonglei.ggframework.ggclient.startup": "https://github.com/gonglei007/GGFramework-GGClient.git?path=/ClientStartup#v0.1.0-preview.2"
  }
}
```

已有的 [v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1) 与 [v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2) 属于 ClientStartup。三个运行期包分别使用 runtime、flow、recovery 前缀。

### 从开发提交切换与回退

1. 保存项目当前的 manifest 与锁文件。保留同一个工程、Library 和原锁文件。将三个运行期包的 `#38de9aae6c758f72dc243c2dc6d501c01f3a95d4` 替换为上面的对应标签。保持 Core 和 ClientStartup 固定。
2. 重新打开工程，核对锁文件的 Git URL、实际提交及已安装版本。新旧运行期包的版本号相同，必须核对 hash。包级测试可将对应包名加入 `testables` 后在 Edit Mode 执行。
3. 如需回退，将三个引用同步恢复到此前的完整提交，保留锁文件让 UPM 重新解析并核对。旧提交存在清理期间旧任务可能报告成功的问题，回退仅用于兼容排查。不要用无前缀的 ClientStartup 标签回退运行期包。

### 在空工程复现

从 GGClient 仓库根目录使用 PowerShell 7.2+、已激活的 Unity 6000.7.0f1、Windows Mono 构建支持和 Git。为每次独立运行指定新目录，`Revision` 是被验证的完整提交 SHA。使用带注解标签时，传入解引用后的提交。

```powershell
$unity = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
$sha = git rev-parse 'runtime-v0.1.0-preview.1^{commit}'
foreach ($case in 'Runtime','Flow','Recovery','Trio','StartupRuntime','All') {
    ./Validation/Test-Packages.ps1 -Unity $unity -Output E:/UnityChecks/release -Revision $sha -Mode Tags -Combination $case
}
./Validation/Test-Packages.ps1 -Unity $unity -Output E:/UnityChecks/release -Revision $sha -Mode Migration -Combination All
```

下表仅适用于历史 `Tags` 模式。脚本创建独立宿主，核对 Git 锁文件与实际包集合，运行 NUnit 和 Editor 探针，构建并执行 Windows x64 Mono Player。探针使用无图形设备的批处理模式，验证生命周期与资源行为，不覆盖移动设备、IL2CPP 或渲染。

| Combination | Core 之外的包 | 包级 + 跨包测试 | Editor 和 Player 各自检查数 |
| --- | --- | ---: | ---: |
| Runtime | Runtime | 9 + 0 | 6 |
| Flow | Runtime、Flow | 16 + 0 | 9 |
| Recovery | Runtime、Recovery | 18 + 0 | 9 |
| Trio | Runtime、Flow、Recovery | 25 + 2 | 12 |
| StartupRuntime | Startup、Runtime | 21 + 1 | 9 |
| All | Startup、Runtime、Flow、Recovery | 37 + 3 | 15 |

跨包测试随验证宿主安装，覆盖成功交接、换账号时同时取消切场与恢复、父级清理中立即返回的旧结果。Migration 在同一 All 工程依次安装开发提交、正式标签、开发提交，保持宿主代码不变，运行各版本自带的包测试及两端兼容探针。每阶段保存 manifest、锁文件、测试 XML、日志、两端断言及 result.json。
