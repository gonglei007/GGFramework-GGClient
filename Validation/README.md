# GGClient 运行期安装、验证与回退

## 按能力安装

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

已有的 [v0.1.0-preview.1](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.1) 与 [v0.1.0-preview.2](https://github.com/gonglei007/GGFramework-GGClient/releases/tag/v0.1.0-preview.2) 属于 ClientStartup。三个新包分别使用 runtime、flow、recovery 前缀。

## 从开发提交切换与回退

1. 保存项目当前的 manifest 与锁文件。保留同一个工程、Library 和原锁文件。将三个运行期包的 `#38de9aae6c758f72dc243c2dc6d501c01f3a95d4` 替换为上面的对应标签。保持 Core 和 ClientStartup 固定。
2. 重新打开工程，核对锁文件的 Git URL、实际提交及已安装版本。新旧运行期包的版本号相同，必须核对 hash。包级测试可将对应包名加入 `testables` 后在 Edit Mode 执行。
3. 如需回退，将三个引用同步恢复到此前的完整提交，保留锁文件让 UPM 重新解析并核对。旧提交存在清理期间旧任务可能报告成功的问题，回退仅用于兼容排查。不要用无前缀的 ClientStartup 标签回退运行期包。

## 在空工程复现

从 GGClient 仓库根目录使用 PowerShell 7.2+、已激活的 Unity 6000.7.0f1、Windows Mono 构建支持和 Git。为每次独立运行指定新目录，`Revision` 是被验证的完整提交 SHA。使用带注解标签时，传入解引用后的提交。

```powershell
$unity = 'E:/UnityEditors/6000.7.0f1/Editor/Unity.exe'
$sha = git rev-parse 'runtime-v0.1.0-preview.1^{commit}'
foreach ($case in 'Runtime','Flow','Recovery','Trio','StartupRuntime','All') {
    ./Validation/Test-Packages.ps1 -Unity $unity -Output E:/UnityChecks/release -Revision $sha -Mode Tags -Combination $case
}
./Validation/Test-Packages.ps1 -Unity $unity -Output E:/UnityChecks/release -Revision $sha -Mode Migration -Combination All
```

发布前改用 `-Mode Candidate` 并传入已推送的候选 SHA。脚本创建独立宿主，核对 Git 锁文件与实际包集合，运行 NUnit 和 Editor 探针，构建并执行 Windows x64 Mono Player。探针使用无图形设备的批处理模式，验证生命周期与资源行为，不覆盖移动设备、IL2CPP 或渲染。

| Combination | Core 之外的包 | 包级 + 跨包测试 | Editor 和 Player 各自检查数 |
| --- | --- | ---: | ---: |
| Runtime | Runtime | 9 + 0 | 6 |
| Flow | Runtime、Flow | 16 + 0 | 9 |
| Recovery | Runtime、Recovery | 18 + 0 | 9 |
| Trio | Runtime、Flow、Recovery | 25 + 2 | 12 |
| StartupRuntime | Startup、Runtime | 21 + 1 | 9 |
| All | Startup、Runtime、Flow、Recovery | 37 + 3 | 15 |

跨包测试随验证宿主安装，覆盖成功交接、换账号时同时取消切场与恢复、父级清理中立即返回的旧结果。Migration 在同一 All 工程依次安装开发提交、正式标签、开发提交，保持宿主代码不变，运行各版本自带的包测试及两端兼容探针。每阶段保存 manifest、锁文件、测试 XML、日志、两端断言及 result.json。
