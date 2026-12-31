# GGClient 安装、验证与回退

[按能力选包](#按能力选包) · [安装与锁文件](#安装与锁文件) · [升级与回退](#升级与回退) · [当前版本验证](#当前版本验证) · [本轮验收](#当前标签验收) · [历史验收](#历史验收)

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

在仓库根目录用 PowerShell 7.2+、Git、已激活的 Unity `6000.7.0f1` 和 Windows Mono 构建支持运行。修改示例中的 Unity 路径。首次解析需要访问 GitHub 和 Unity 包服务。每轮使用新输出目录，脚本拒绝复用已有的同名验证工程。

### 六种空工程组合

[验证脚本](Test-Packages.ps1)默认按发布标签安装。`Tags` 生成的清单包含实际标签 URL，脚本会分别检查锁文件中的提交、直接依赖深度、包来源、注册版本和安装集合。`All` 包含全部四个 GGClient 流程包。Core 始终按 `v0.4.0-preview.3` 安装，包含 ClientStartup 的组合固定用 `v0.1.0-preview.2`。

```powershell
$unity = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
$output = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
foreach ($case in 'Runtime','Flow','Recovery','Trio','StartupRuntime','All') {
    ./Validation/Test-Packages.ps1 -Unity $unity -Output $output -Mode Tags -Combination $case
}
```

每个组合都在独立的 `Host` 工程运行 Edit Mode 测试，按程序集核对通过数。Editor 执行行为检查后构建并运行 Windows x64 Mono Player，两端必须逐行给出相同的成功断言，构建前后锁文件不得改变。下表是当前标签的通过条件。

| Combination | 除 Core 外安装 | 包级 + 跨包测试 | Editor 和 Windows Player 各自检查数 |
| --- | --- | ---: | ---: |
| Runtime | Runtime | 16 + 0 | 6 |
| Flow | Runtime、Flow | 25 + 0 | 9 |
| Recovery | Runtime、Recovery | 26 + 0 | 9 |
| Trio | Runtime、Flow、Recovery | 35 + 2 | 12 |
| StartupRuntime | Startup、Runtime | 28 + 1 | 9 |
| All | Startup、Runtime、Flow、Recovery | 47 + 3 | 15 |

完整组合的 47 项包级测试分别来自 Startup 12、Runtime 16、Flow 9、Recovery 10。另有 [3 项跨包测试](ClientIntegrationTests.cs)。

### 原地升级与回退

同一个 `All` 工程连续运行 `Before → Tags → Rollback`。每一步均保留 `Library` 和上一阶段的锁文件，仅修改清单中的运行期包引用。脚本在下一次解析前比对旧锁文件，最后核对回退后的包 URL 和提交与首轮一致。以下命令沿用上面的 `$unity` 和 `$output`。

```powershell
./Validation/Test-Packages.ps1 -Unity $unity -Output $output -Mode Migration -Combination All
$legacy = '655730ce3577d6776933671047d7cf565349e41f'
./Validation/Test-Packages.ps1 -Unity $unity -Output (Join-Path $output 'legacy') -Mode Migration -Combination All -Revision $legacy
```

| 命令选择 | 版本路径 | 测试范围 |
| --- | --- | --- |
| `Migration` 默认 | Runtime 0.1.2 与 Flow、Recovery preview.2 → 当前标签 → 原标签 | 行为探针使用 `SessionContext` 和 `stage.Context`，每阶段含 3 项跨包测试 |
| `Migration -Revision 655730c…` | 开发提交 `38de9aa` → 首批运行期 preview.1 标签 → `38de9aa` | 保留旧接口探针，只运行各版本自带的包级测试 |

### 遇到包解析失败

首次安装或切换版本时，如果 Unity 在测试启动前报告 Git 连接重置、超时、主机名解析失败或临时 HTTP 502、503、504，脚本会等待 5 秒、10 秒后最多重试两次。若 Editor 只提示克隆失败，还会检查当次 UPM 日志中的 Git 错误。没有网络错误证据的无效标签、编译错误、测试或构建失败不重试。

每次重试前将日志和可能写到一半的锁文件保存在阶段目录的 `upm-attempt-1` 或 `upm-attempt-2`。迁移时先恢复本阶段的 `lock-before.json`，首次安装时从无锁文件状态重试。`result.json` 的 `resolutionRetries` 记录实际重试次数。

### 模式与输出

- **复现历史标签**　`Tags` 的 `-Revision` 可传入当前、上一组或首批发布的完整提交。`RuntimeRelease` 仅用于 `Runtime`，默认验证 0.1.3，传入 `22f449f…` 的完整提交可复现 0.1.2。仅安装 Runtime 时，当前版与上一版也可用 `6000.3.13f1`。
- **验证候选提交**　显式使用 `-Mode Candidate -Revision <完整 SHA>`。运行期包按 SHA 安装，使用当前版本号和测试数量。若候选修改了这些契约，先更新脚本中的预期值。候选结果不能替代标签安装验证。
- **核查证据**　`<Output>/<Mode>-<Combination>/<阶段>/` 保存 manifest、锁文件、`packages.txt`、`tests.xml`、`editor.txt`、`player.txt`、日志和 `result.json`。汇总包含 Unity 版本、各包版本与提交、分程序集计数和两端实测数量。迁移的后两步还保留 `lock-before.json`。

## 当前标签验收

2026-12-31，在 Windows 上用 Unity `6000.7.0f1` 和 Unity Test Framework `1.6.0` 验证。六个空工程各自通过公开 Git URL 解析标签，安装的 GGFramework 包集合、版本和提交均与清单一致。全程使用 `-batchmode -nographics`。Windows Player 为 x64 Mono，检查运行行为，不包含画面、移动端和 IL2CPP。

| 干净安装 | Edit Mode | Editor | Windows Player |
| --- | ---: | ---: | ---: |
| Runtime | 16/16 | 6/6 | 6/6 |
| Flow | 25/25 | 9/9 | 9/9 |
| Recovery | 26/26 | 9/9 | 9/9 |
| Trio | 37/37 | 12/12 | 12/12 |
| StartupRuntime | 29/29 | 9/9 | 9/9 |
| All | 50/50 | 15/15 | 15/15 |

以上按每次实际执行累计，Edit Mode **183/183**，Editor 和 Windows Player 各 **60/60**。不同组合会重复运行基础用例。两端逐行比对启动、挂起与恢复、换号、重启和重复停止。选装包另外检查一次性交接、启动流程退出后资源仍可用、会话结束释放、候选场景失败回滚、成功提交、旧场景回收、瞬时故障重试、登录失效不重试和旧会话拒绝恢复。

### 同工程往返记录

| 运行期组合 | Edit Mode（升级前 → 升级后 → 回退） | 每步 Editor | 每步 Windows Player |
| --- | --- | ---: | ---: |
| `22f449f` → `284b9b1` → `22f449f` | 49/49 → 50/50 → 49/49 | 15/15 | 15/15 |
| `38de9aa` → `655730c` → `38de9aa` | 26/26 → 37/37 → 26/26 | 15/15 | 15/15 |

每条路径在同一个工程内完成安装、升级与回退，两个工程彼此独立。升级与回退前的锁文件都与上一阶段保存的副本一致，回退后的锁文件与各自起点逐字节相同。Core 和 ClientStartup 的固定版本未改变。两轮结果独立于上方六种干净安装。

历史路径曾在查询 `runtime-v0.1.0-preview.1` 和回退抓取 `38de9aa` 时分别遇到 Git 连接重置。两次中断都发生在当前阶段的测试开始前。上表仅计入新目录中从头完成的复测，未替换包来源。最终六种组合、两条往返路径和最低版本补测均未触发自动重试。另用失败日志回放，检查直接错误、UPM 日志补充诊断、无效引用、过期日志、编译失败、测试失败和重试上限。

另用 Unity `6000.3.13f1` 和 `-Mode RuntimeRelease -Combination Runtime` 验证最低版本。仅安装 Core 与 ClientRuntime `0.1.3`，Edit Mode **16/16**，Editor 和 Windows Player 各 **6/6**。

[验收摘要与文件校验值](release-284b9b1.json)记录各版本的标签与提交、探针分组、测试数量、完成时间与 SHA-256。脚本与探针源码按 LF 换行计算，测试 XML、锁文件和报告使用原始字节。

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
