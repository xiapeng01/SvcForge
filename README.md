# Windows 服务与计划任务管理工具（SvcForge）

一款基于 **WPF / .NET 10** 的 Windows 桌面管理工具，用于把任意 `.exe` 可执行文件注册为 **Windows 服务**，或配置为 **计划任务** 开机/登录自动启动。支持注册、更新、删除、启动、停止，以及运行状态的查询与浏览。

## 功能特性

### Windows 服务选项卡
- **注册服务**：选择/输入 exe 路径，指定启动参数、显示名称与描述。
- **系统服务 / 用户服务**：可选 LocalSystem、NetworkService、LocalService、指定用户账户（需密码），或 Win8.1+ 的按登录用户运行（PerUser，使用 `StartServicePerUser` + 进程令牌启动）。
- **启动方式**：自动、自动（延迟）、手动、禁用。
- **更新配置**：通过 `ChangeServiceConfig` / `ChangeServiceConfig2` 修改已注册服务的配置。
- **启动 / 停止 / 删除**：全部异步执行并后台轮询至稳定状态（30 秒超时），不阻塞界面。
- **状态查看**：运行状态、进程 PID、启动类型、运行账户、服务类型、退出码、镜像路径；支持枚举本机服务、关键字过滤、仅看运行中。

### 计划任务选项卡
- **创建 / 更新任务**：exe 路径、启动参数、描述，触发方式支持开机启动、用户登录时、仅手动。
- **运行账户**：SYSTEM、当前用户（S4U 不存密码）、指定用户+密码；可勾选"以最高权限运行"。
- **启动 / 停止 / 删除**：启动即触发任务运行；停止 = 禁用任务并按映像路径结束其启动的进程；删除带二次确认。
- **状态查看**：运行状态、启用状态、账户与登录方式、触发方式、上/下次运行时间、程序与参数；支持列表枚举、过滤与双击选中。

### 其他
- **管理员权限**：通过 `app.manifest` 要求 UAC 提权，启动时二次校验，未提权直接提示退出。
- **远程调试器支持**：项目自带 Visual Studio Remote Debugger 分发（`RemoteDebugger\` 下 x64/x86/Appx）。本地构建时按原目录结构拷贝到输出目录，可直接调试；**正式发布安装包不再捆绑该组件**（免认证远程监听器与提权工具捆绑是杀软误报的最大来源），改为 Releases 中独立的 `SvcForge_<版本>_RemoteDebugger_x64.zip` 可选组件包，下载解压后在程序中指向其中的 `msvsmon.exe` 即可。
- **msvsmon 参数预填**：路径识别为 `msvsmon.exe` 时自动填入推荐参数 `/noauth /anyuser /nosecuritywarn /nowowwarn /silent /timeout:2147483646`，允许随时修改。
- **操作日志**：底部日志区记录每一步操作结果，跨线程安全写入。

## 环境要求

- Windows 10 / 11（PerUser 服务需 Windows 8.1+）
- .NET 10 SDK（构建时）
- 运行需管理员权限（自动弹出 UAC）

## 构建与运行

```bash
dotnet build SvcForge/SvcForge.csproj -c Release
dotnet run --project SvcForge/SvcForge.csproj
```

输出位于 `SvcForge\bin\Release\net10.0-windows\`，主程序为 `SvcForge.exe`。

## 发布安装包（GitHub Actions）

推送到 `main` 后，Actions 工作流 `.github/workflows/release.yml` 会自动：

1. `dotnet publish -r win-x64 --self-contained`（用户无需安装 .NET 运行时）；
2. 用 **NSIS**（`installer\SvcForge.nsi`）打成带卸载器的安装包 `SvcForge_<版本>_x64.exe`（LZMA 压缩）；
3. 以 `v<版本>` 标签创建 GitHub Release 并附上安装包，可在 [Releases](https://github.com/xiapeng01/SvcForge/releases) 下载。

版本号由构建时间自动生成（0.1.<距 2000-01-01 天数>.<当日秒数>），因此每次推送的 Release 都是新版本；也可在 Actions 页面手动触发 `Release` 工作流。

本地打安装包需要先安装 [NSIS](https://nsis.sourceforge.io/Download)，然后在仓库根目录执行：

```powershell
dotnet publish SvcForge/SvcForge.csproj -c Release -r win-x64 --self-contained true -p:IncludeRemoteDebugger=false -o publish
makensis /DAPP_VERSION=0.1.0.0 /DPUBLISH_DIR="$PWD\publish" /DREPO_DIR="$PWD" installer\SvcForge.nsi
# 产物：installer\out\SvcForge_0.1.0.0_x64.exe
```

> 提示：新编译的未签名 exe 可能被杀软（如 Kaspersky 的 `Sdum.gen` 启发式规则）误报——程序需要管理员权限、直接调用 SCM 服务 API 均属管理工具的正常行为。发布前将目录加入杀软排除项即可，正式分发可考虑代码签名。

## NuGet 依赖

| 包 | 用途 |
|---|---|
| System.ServiceProcess.ServiceController | 服务枚举（原生 EnumServicesStatus 封送在本机不稳定，改用 BCL 实现） |
| TaskScheduler | Windows 任务计划程序 2.0 COM 封装 |

## 项目结构

```
SvcForge/
├─ SvcForge.slnx                 解决方案
├─ .github/workflows/release.yml CI：推送后自动构建并发布安装包
├─ installer/SvcForge.nsi        NSIS 安装包脚本
├─ LICENSE                         MIT 许可证
├─ README.md                       本文档
└─ SvcForge/
   ├─ SvcForge.csproj            项目文件
   ├─ app.manifest                 UAC 管理员清单 + DPI 感知
   ├─ App.xaml / App.xaml.cs       应用入口、全局样式、管理员校验
   ├─ MainWindow.xaml / .xaml.cs   主窗口（服务 / 计划任务两个选项卡）
   ├─ Interop/
   │  └─ NativeMethods.cs          advapi32 / kernel32 P/Invoke 声明
   ├─ Services/
   │  ├─ ServiceManager.cs         服务注册、配置、启停、状态查询
   │  └─ TaskSchedulerService.cs   计划任务创建、启停、删除、查询
   └─ Assets/
      ├─ app.ico                   应用图标（多尺寸）
      ├─ app-256.png               图标 256px 导出
      └─ app-1024.png              图标 1024px 原图
```

`RemoteDebugger\` 目录（x64/x86/Appx）保留在源码树中：本地构建默认拷贝到输出目录；发布产物需加 `-p:IncludeRemoteDebugger=false` 排除，另打独立 zip 组件包（见 GitHub Actions 工作流）。

## 使用建议与已知限制

- **非服务程序**：`msvsmon.exe` 等普通程序不符合 SCM 服务协议，注册为服务后可能因未上报状态而报 1053 启动超时——这类程序请改用「计划任务」选项卡部署。
- **停止计划任务**：任务计划程序本身没有"停止"概念，本工具的实现是禁用任务 + 按映像路径结束进程；若同名 exe 还有别的实例在跑，会一并结束，请注意。
- **删除服务**：若服务正被占用，会标记为待删除，占用释放后由系统实际移除。

## 许可与第三方组件

- 本工具源码基于 [MIT License](LICENSE) 开源，Copyright © 2026 xiapeng01, Mica Apps。
- `RemoteDebugger\` 目录为 Microsoft Visual Studio 远程调试组件，版权归 Microsoft，受 Visual Studio 许可条款约束，**不适用** 本项目的 MIT 许可；再分发时请注意合规。

---

*Mica Apps*
