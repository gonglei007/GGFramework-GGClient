# GGClient Memory 0.1.0 · 客户端内存监控

[源码包清单](../Memory~/package.json) · [安装组合](../Validation/README.md#按能力选包) · [Demo 内存监控](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/memory-monitor.md)

## 从本地源码安装

`com.gonglei.ggframework.ggclient.memory` 是可选源码包，当前没有独立 Git 标签。包清单声明 Unity `6000.3`，与 ClientRuntime 一起使用时最低为 `6000.3.13f1`。先按[运行期安装步骤](../ClientRuntime/README.md#通过公开-git-安装)引入 Core `0.4.0-preview.3` 和 ClientRuntime `0.1.3`。

1. 准备包含 `Memory~` 的 [Core](https://github.com/gonglei007/GGFramework-Core/tree/main/Memory%7E) 和 [GGClient](../Memory~) 源码。使用 Unity Package Manager 的 **Install package from disk**，先选择 Core 仓库的 `Memory~/package.json`，再选择 GGClient 仓库的同名文件。
2. 核对包名与版本。GGClient Memory 直接依赖 `com.gonglei.ggframework.core.memory` `0.1.0` 和 `com.gonglei.ggframework.ggclient.runtime` `0.1.3`。GGResource、GGUI 等业务内存包按需安装。
3. 也可像 Demo 一样按每个 `package.json` 的 `name` 将包目录内嵌到项目的 `Packages/` 下。对同一包只选一种安装方式。Demo 内嵌了九个内存包，业务模块无需依赖 GGClient。

## 注册和采样

自定义程序集需引用 `GGFramework.GGClient.Memory`、`GGFramework.GGClient.Runtime` 和 `GGFramework.Core.Memory`。每个客户端创建一个监控器。下例使用包内的 `GGClientMemory.Runtime`，只需要上面的基础安装。宿主在客户端启动成功后调用 `Attach`，传入当前实例和允许回收的日志列表。每次关闭客户端时调用 `Detach`，下一次启动再注册。

```csharp
using System.Collections.Generic;
using GGFramework.GGClient.Memory;
using GGFramework.GGClient.Runtime;
using GGFramework.MemoryIntegration;
using UnityEngine;

public sealed class MemoryExample : MonoBehaviour
{
    private ClientMemoryMonitor monitor;

    public void Attach(GameClient client, List<string> logs)
    {
        Detach();
        long budget = ClientMemoryMonitor.DeviceBudget(SystemInfo.systemMemorySize);
        monitor = new ClientMemoryMonitor(budget, message => Debug.Log(message));
        monitor.Register(GGClientMemory.Runtime(monitor.BudgetBytes / 20, client, logs));
    }

    private void Update() => monitor?.Tick(Time.realtimeSinceStartupAsDouble);

    public void Detach()
    {
        monitor?.Dispose();
        monitor = null;
    }

    private void OnDestroy() => Detach();
}
```

主线程的 `Update` 负责调用 `Tick`。注册顺序决定全局回收顺序，账户名称唯一。用账户的 `SetBudget` 设置局部上限，用监控器的 `SetBudget` 设置总上限。若另装 GGResource Loading 与 GGResource Memory 及其依赖，可在 `Attach` 中为宿主持有的 `GroupedAssetLoader<T, TTarget>` 实例 `loader` 注册资源账户。场景会替换加载器时，用访问函数读取当前实例。

```csharp
monitor.Register(GGResourceMemory.Loader(monitor.BudgetBytes * 35 / 100,
    () => loader.CachedBytes, () => loader.PinnedBytes, () => loader.TrimUnused()));
```

MemoryUsage 的两个入参分别为保护字节和可回收字节。一个资源由唯一拥有者计账，借用者不重复统计。回收委托接收目标总量，允许按实际粒度多清理空闲对象，绝不解除活跃租约。无安全释放路径的对象计入保护量。传入记录日志的委托应避免抛异常或修改账户集合。采样异常保留上次结果并设置 Error。监控器不会主动执行 GC 或卸载整个场景。

## 独立 GPU 预算

在 `Attach` 创建监控器后可加入以下配置。示例假设宿主持有一张需保护的 Texture2D 图集 atlas，且安装了 GGUI 内存包。

```csharp
monitor.Gpu.SetBudget(128L << 20);
monitor.Gpu.Register(GGUIMemory.Atlas(12L << 20, () => atlas));
if (!Application.isEditor && monitor.Graphics.DeviceMiB > 0)
    monitor.DedicatedLimitBytes = (monitor.Graphics.DeviceMiB * 1L << 20) * 85 / 100;
```

同一个 Tick 会先处理 GPU 再处理普通内存。GGResourceMemory.Textures 与 GGRenderingMemory.Preview 可释放未保护纹理和空闲预览。接入时确保回调只释放自己持有的资源。调用 monitor.Gpu.Sample(true) 可单独清理空闲 GPU 资源。系统低内存会同时清理两组。

Gpu.UsedBytes 是按纹理格式计算的逻辑用量。Graphics.Dedicated 与 Shared 是 Windows 64 位当前进程的异步采样，可能为空。DedicatedLimitBytes 默认为零，启用后专用读数超过上限会触发 GPU 紧急回收。DriverEstimate 是独立估算，不能与上述读数累加。

把 Core 与 GGClient 放在同一父目录下，在 GGClient 根目录用新的 PowerShell 7.2+ 进程运行 [`./Validation/Test-Memory.ps1`](../Validation/Test-Memory.ps1)，该测试使用真实账户、缓存和监控器，模拟 Unity 计数器与低内存通知。完整注册方式、计量范围和自动验证见 Demo 的 [注册代码](https://github.com/gonglei007/GGFramework-Demo/blob/main/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.Memory.cs)和[监控指南](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/memory-monitor.md)。

## Android 与 iOS

移动端 Player 通过默认构造函数自动启用 Unified。传入的预算按 60% 普通内存和 40% GPU 分配。模块上限应按各自组的 BudgetBytes 计算。EffectiveBudgetBytes 反映预警收缩后的有效上限。两个组独立调整上限时仍受各自统一份额约束。若要调整总预算与预留量，可用以下代码替换 `Attach` 中默认的监控器构造语句，避免同时注册两个监控器。

```csharp
var policy = new UnifiedMemory(128L << 20, 64L << 20);
policy.GraphicsLimitBytes = 256L << 20;
monitor = new ClientMemoryMonitor(policy.BudgetBytes, Debug.Log, policy, null);
```

最后一个参数传 null 使用平台探针，也可以注入返回 MobileReading 的函数验证余量变化。GraphicsLimitBytes 为可选的图形统计保护线，默认零表示关闭。Unified.Reading 的 Process、Graphics 和 Headroom 均为可空字节值。Android 的 Headroom 代表系统距离低内存阈值的余量，iOS 使用应用可分配余量。请勿据此承诺下一次分配一定成功。

Android 使用系统 Java 接口，无需额外应用权限。iOS 导出时请保留包内 GGMobileMemory.mm 和对应的插件导入设置，确认 Xcode 工程编译该文件并链接 Metal。平台编译条件仅在对应 Player 生效。编辑器不会对宿主机使用手机内存策略。
