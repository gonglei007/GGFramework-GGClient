# 客户端内存监控

每个仓库的 `Memory~/package.json` 定义独立的 Unity 运行时包。项目需要先安装对应基础包。在 Unity Package Manager 用 Add package from disk 依次选择 Core、GGClient 和业务模块的内存包清单，也可以像 Demo 一样将这些目录按清单中的 name 内嵌到 Packages。每个程序集只依赖自身运行时和公共账户接口，业务包无需依赖 GGClient。Demo 已内嵌全部九个包。

每个客户端只建一个监控器。启动完成后注册，主线程 Update 调用 Tick，停止时 Dispose。提供当前实例的访问函数以支持场景和会话更换。注册顺序即全局回收顺序，名称唯一。每个账户的 SetBudget 设置局部上限，监控器的 SetBudget 设置总上限，两者独立生效。示例使用设备档位并将资源预算设为 35%。

```csharp
using GGFramework.Core.Memory;
using GGFramework.GGClient.Memory;
using GGFramework.MemoryIntegration;
using UnityEngine;

// 下面的成员放入持有 GroupedAssetLoader 的宿主组件。
ClientMemoryMonitor monitor;

void Start()
{
    long budget = ClientMemoryMonitor.DeviceBudget(SystemInfo.systemMemorySize);
    monitor = new ClientMemoryMonitor(budget, message => Debug.Log(message));
    monitor.Register(GGResourceMemory.Loader(budget * 35 / 100,
        () => loader.CachedBytes, () => loader.PinnedBytes, loader.TrimUnused));
}

void Update() => monitor.Tick(Time.realtimeSinceStartupAsDouble);
void OnDestroy() => monitor?.Dispose();
```

MemoryUsage 的两个入参分别为保护字节和可回收字节。一个资源由唯一拥有者计账，借用者不重复统计。回收委托接收目标总量，允许按实际粒度多清理空闲对象，绝不解除活跃租约。无安全释放路径的对象计入保护量。传入记录日志的委托应避免抛异常或修改账户集合。采样异常保留上次结果并设置 Error。监控器不会主动执行 GC 或卸载整个场景。

## 独立 GPU 预算

在 Start 创建监控器后可加入以下配置。示例假设宿主持有一张需保护的 Texture2D 图集 atlas，且安装了 GGUI 内存包。

```csharp
monitor.Gpu.SetBudget(128L << 20);
monitor.Gpu.Register(GGUIMemory.Atlas(12L << 20, () => atlas));
if (!Application.isEditor && monitor.Graphics.DeviceMiB > 0)
    monitor.DedicatedLimitBytes = (monitor.Graphics.DeviceMiB * 1L << 20) * 85 / 100;
```

同一个 Tick 会先处理 GPU 再处理普通内存。GGResourceMemory.Textures 与 GGRenderingMemory.Preview 可释放未保护纹理和空闲预览。接入时确保回调只释放自己持有的资源。调用 monitor.Gpu.Sample(true) 可单独清理空闲 GPU 资源。系统低内存会同时清理两组。

Gpu.UsedBytes 是按纹理格式计算的逻辑用量。Graphics.Dedicated 与 Shared 是 Windows 64 位当前进程的异步采样，可能为空。DedicatedLimitBytes 默认为零，启用后专用读数超过上限会触发 GPU 紧急回收。DriverEstimate 是独立估算，不能与上述读数累加。

在并列工作区使用 PowerShell 7 运行 `./Validation/Test-Memory.ps1`，该测试使用真实账户、缓存和监控器，模拟 Unity 计数器与低内存通知。完整注册方式、计量范围和自动验证见 Demo 的 `FrameworkShowcase.Memory.cs`、`documents/memory-monitor.md`。

## Android 与 iOS

移动端 Player 通过默认构造函数自动启用 Unified。传入的预算按 60% 普通内存和 40% GPU 分配。模块上限应按各自组的 BudgetBytes 计算。EffectiveBudgetBytes 反映预警收缩后的有效上限。两个组独立调整上限时仍受各自统一份额约束。若要调整总预算与预留量，可在创建会话时指定策略。

```csharp
var policy = new UnifiedMemory(128L << 20, 64L << 20);
policy.GraphicsLimitBytes = 256L << 20;
monitor = new ClientMemoryMonitor(policy.BudgetBytes, Debug.Log, policy, null);
```

最后一个参数传 null 使用平台探针，也可以注入返回 MobileReading 的函数验证余量变化。GraphicsLimitBytes 为可选的图形统计保护线，默认零表示关闭。Unified.Reading 的 Process、Graphics 和 Headroom 均为可空字节值。Android 的 Headroom 代表系统距离低内存阈值的余量，iOS 使用应用可分配余量。请勿据此承诺下一次分配一定成功。

Android 使用系统 Java 接口，无需额外应用权限。iOS 导出时请保留包内 GGMobileMemory.mm 和对应的插件导入设置，确认 Xcode 工程编译该文件并链接 Metal。平台编译条件仅在对应 Player 生效。编辑器不会对宿主机使用手机内存策略。
