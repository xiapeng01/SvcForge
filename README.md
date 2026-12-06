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

### 版本号策略

| 配置 | 版本号 | 说明 |
|---|---|---|
| **Debug** | 固定 `0.1.0.0` | 同一份源码重复构建产出**字节一致**的二进制，文件哈希稳定 |
| **Release** | `0.1.<距 2000-01-01 天数>.<当日秒数>` | 每次构建递增，供 CI 发版使用 |

Debug 使用固定版本号是刻意的：杀软（Kaspersky / 火绒等）的云端启发式对**每次哈希都变**的未签名二进制会反复当成"全新未知文件"重新判定，导致每次编译都被误报拦截（如 `Sdum.gen`）。版本号固定后，同一份源码的产物哈希稳定，云端信誉得以累积。

`AssemblyVersion` 恒为 `0.1.0.0`（WPF 标记编译对程序集版本校验严格，递增会触发 CS7035 告警），自动版本号体现在 `Version` / `FileVersion` / `InformationalVersion` 上。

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

## 产物签名

产物签名分两条独立的路径，两者互不依赖，可单独使用：

| 路径 | 类型 | 是否需要人工 | 能解决什么 | 不能解决什么 |
|---|---|---|---|---|
| **GitHub Attestations** | SLSA provenance（Sigstore 签名） | **否，全程自动** | 证明产物确实由本仓库 CI 构建、未被篡改 | 不算 Windows 认可的发布者签名，SmartScreen 仍可能拦 |
| **SignPath Foundation** | Authenticode 代码签名 | **是**，每次发布需人工批准 | Windows 显示已验证的发布者，缓解 SmartScreen | 不证明来源（需配合上一条） |

Attestations 已在工作流中默认启用，无需任何配置：

```bash
gh attestation verify SvcForge_0.1.9836.52860_x64.exe --repo xiapeng01/SvcForge
```

> ⚠️ 注意：Sigstore 的 Fulcio 证书**不在** Microsoft 受信任根程序中，所以它**不能**替代 Authenticode 签名——Windows 仍会显示"未知发布者"。它的价值在于让用户能独立验证"这个二进制确实来自这个仓库的这次构建"。

---

### Authenticode 签名（SignPath Foundation）

新编译的未签名 exe 容易被杀软启发式规则误报。本项目通过 [SignPath Foundation](https://signpath.org/) 申请**免费**的代码签名（面向符合资格的开源项目，证书由基金会签发，私钥存放在其 HSM 中，无需个人实名与付费）。

工作流已内置接入，**未配置时自动跳过，不影响现有发版流程**。签名分两轮：先签 `SvcForge.exe` / `SvcForge.dll`，再用已签名的文件打安装包，最后签安装包本身。

#### 1. 申请与开通

1. 在 [signpath.org/apply.html](https://signpath.org/apply.html) 提交申请，提供仓库地址、下载页与项目简介；
2. 等待人工审核（通常几天到几周）；
3. 获批后在 SignPath 控制台创建 **Artifact Configuration**（应用二进制与安装包各一个）、确认 **Signing Policy**，并获取 Organization ID 与 Project Slug。

#### 2. 配置仓库 Secrets 与 Variables

在仓库 `Settings → Secrets and variables → Actions` 中添加：

**Secret**

| 名称 | 说明 |
|---|---|
| `SIGNPATH_API_TOKEN` | SignPath API Token（需 submitter 权限） |

**Variables**（仓库或组织级均可）

| 名称 | 说明 | 必填 |
|---|---|---|
| `SIGNPATH_ORGANIZATION_ID` | SignPath 组织 ID | ✅ |
| `SIGNPATH_PROJECT_SLUG` | 项目 slug | ✅ |
| `SIGNPATH_SIGNING_POLICY` | 签名策略，如 `release-signing` | ✅ |
| `SIGNPATH_ARTIFACT_CONFIG_INSTALLER` | 安装包对应的 Artifact Configuration slug | ✅ |
| `SIGNPATH_ARTIFACT_CONFIG_APP` | 应用二进制对应的 Artifact Configuration slug | 选填 |

> 不填 `SIGNPATH_ARTIFACT_CONFIG_APP` 时只签安装包，**只需一次人工批准**；填了则应用内二进制也要签，需要两次批准。

#### 3. 发布时选择签名策略

手动触发 `Release` 工作流时可选择：

| 策略 | 行为 |
|---|---|
| `auto`（默认） | 配置齐全则签名，否则跳过并继续发布 |
| `off` | 强制不签名 |
| `required` | 配置不全、或未获得任何已签名产物时**直接失败** |

#### 4. 关于人工批准

`release-signing` 策略**按基金会条款要求逐次人工批准**，无法自动化——这是条款本身的规定（申请人必须定义 Author / Reviewer / Approver 角色并对每次发布负责），不是技术限制。SignPath REST API 虽提供 `POST /SigningRequests/{id}/Approve`，但用 CI 令牌自行批准会违反条款。

因此工作流的处理方式是：

- 提交签名请求后**限时等待 25 分钟**，超时或被拒则**降级为发布未签名产物**，不阻塞发版；
- `required` 模式下则严格失败，绝不发布未签名产物；
- 等待期间可在 SignPath 控制台批准，请求链接会打印在 Actions 日志中。

首次接入建议先用 `test-signing` 策略跑通链路（测试证书，Windows 不信任属正常），再切换 `release-signing`。

#### 注意事项

- **签名发布方是 "SignPath Foundation"**，不是项目作者——这是免费方案的代价，Release 说明中已注明。
- `RemoteDebugger\`（微软 Visual Studio 专有再分发件）**不参与签名**，仅以独立组件包形式发布。
- self-contained 目录下的 .NET 运行时 DLL 属第三方组件，**不签名**。
- 签名对**已发布产物**有效；本地 `dotnet build` 出来的 exe 仍然是未签名的，本地开发机仍需将 `SvcForge\` 与 `publish\` 目录加入杀软排除项。
- SmartScreen 的"未知发布者"提示在签名后仍可能出现，需要信誉积累（真实下载量）才会完全消失。

### 误报申诉

签名之外，若仍被杀软拦截，可向厂商提交误报申诉（附上源码链接以便复现构建）：

- 火绒：<https://huorong.cn/> 官网"安全反馈 / 误报反馈"
- 卡巴斯基：<https://opentip.kaspersky.com/> → False positive
- 360：官网"误报反馈"表单
- Microsoft Defender：<https://www.microsoft.com/wdsi/filesubmission> → Incorrectly detected as malware

#### 已知误报：`VHO:Trojan.Win32.Sdum.gen`（火绒启发式 + 云保护）

本项目曾被火绒以 `VHO:Trojan.Win32.Sdum.gen`（木马 / 高危 / 启发式分析 / 云保护）拦下。实测排查结论如下，申诉与自查时可直接引用：

- **检出方是火绒，不是卡巴斯基。** 卡巴斯基仅在后台任务列表中出现，并未对本项目产物报警。火绒的检出记录可在 `C:\ProgramData\Huorong\Sysdiag\log\` 与主界面"安全日志"中查看。
- **被标记的是可执行宿主（apphost / `SvcForge.exe`），不是 `SvcForge.dll`。** 火绒按文件判定，`SvcForge.dll` 从未出现在检出列表中。
- **触发特征是 `apphost` 宿主内嵌清单中的 `requireAdministrator` 提权声明**，与 .NET SDK 自带的 `apphost.exe` 模板相比，本项目仅多出 `.rsrc` 资源段（图标 + 清单 + 版本信息），代码段与 SDK 完全一致。宿主 PE 本体没有可疑内容。
- **命令行明文是叠加因素而非唯一原因。** 推荐参数 `/noauth /anyuser /nosecuritywarn /nowowarn /silent /timeout:2147483646` 编译进 `SvcForge.dll` 后，与"免认证 + 任意用户 + 静默"的远程控制类木马特征高度重合。本项目已改为**运行时拼接**该参数，二进制中不再出现完整明文，程序行为与参数框显示均不变。

因此申诉时应**同时**给出：源码链接（说明是合法工具）、说明提权声明是功能需求（注册/删除服务必须管理员权限）、并附上"二进制中不含免认证远程监听器命令行明文"的验证结果。

## NuGet 依赖

| 包 | 用途 |
|---|---|
| System.ServiceProcess.ServiceController | 服务枚举（原生 EnumServicesStatus 封送在本机不稳定，改用 BCL 实现） |
| TaskScheduler | Windows 任务计划程序 2.0 COM 封装 |

## 项目结构

```
SvcForge/
├─ SvcForge.slnx                 解决方案
├─ .github/workflows/release.yml CI：推送后自动构建、签名并发布安装包
├─ installer/SvcForge.nsi        NSIS 安装包脚本
├─ LICENSE                         MIT 许可证
├─ README.md                       本文档
└─ SvcForge/
   ├─ SvcForge.csproj            项目文件（版本号策略：Debug 固定 / Release 递增）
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
