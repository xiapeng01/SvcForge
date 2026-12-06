using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using RegService.Interop;

namespace RegService.Services;

/// <summary>运行账户类型。</summary>
public enum ServiceAccountKind
{
    /// <summary>本地系统账户 LocalSystem。</summary>
    LocalSystem,
    /// <summary>网络服务账户 NetworkService。</summary>
    NetworkService,
    /// <summary>本地服务账户 LocalService。</summary>
    LocalService,
    /// <summary>指定用户账户（域\用户名 或 机器\用户名 + 密码）。</summary>
    SpecificUser,
    /// <summary>按登录用户运行的用户服务（Windows 8.1+，无需凭据，随用户会话运行）。</summary>
    PerUser,
}

/// <summary>启动方式。</summary>
public enum ServiceStartMode
{
    Automatic,
    AutomaticDelayed,
    Manual,
    Disabled,
}

/// <summary>注册/更新服务的参数集合。</summary>
public sealed class ServiceRegistration
{
    public string ServiceName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public string ExecutablePath { get; set; } = "";

    /// <summary>可执行文件启动参数（原样附加在镜像路径之后）。</summary>
    public string Arguments { get; set; } = "";

    public ServiceAccountKind Account { get; set; } = ServiceAccountKind.LocalSystem;
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public ServiceStartMode StartMode { get; set; } = ServiceStartMode.Automatic;
    public bool CanInteract { get; set; }

    /// <summary>组装 SCM 需要的 ImagePath 字符串（带参数、必要时加引号）。</summary>
    public string BuildBinaryPathName()
    {
        var path = ExecutablePath.Trim();
        bool needQuote = path.Contains(' ') && !path.StartsWith("\"", StringComparison.Ordinal);
        var sb = new StringBuilder();
        if (needQuote) sb.Append('"');
        sb.Append(path);
        if (needQuote) sb.Append('"');
        var args = Arguments.Trim();
        if (args.Length > 0)
        {
            sb.Append(' ').Append(args);
        }
        return sb.ToString();
    }

    public string ResolveStartName() => Account switch
    {
        ServiceAccountKind.LocalSystem => "LocalSystem",
        ServiceAccountKind.NetworkService => "NT AUTHORITY\\NetworkService",
        ServiceAccountKind.LocalService => "NT AUTHORITY\\LocalService",
        ServiceAccountKind.SpecificUser => (UserName ?? "").Trim(),
        _ => "*", // SERVICE_USER_SID，占位，实际传 null
    };
}

/// <summary>查询到的服务状态快照。</summary>
public sealed class ServiceStatusInfo
{
    public string ServiceName { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public uint CurrentState { get; init; }
    public uint ControlsAccepted { get; init; }
    public uint ServiceType { get; init; }
    public uint Win32ExitCode { get; init; }
    public uint ServiceSpecificExitCode { get; init; }
    public uint CheckPoint { get; init; }
    public uint WaitHint { get; init; }
    public int ProcessId { get; init; }

    public string StateText => CurrentState switch
    {
        NativeMethods.SERVICE_STOPPED => "已停止",
        NativeMethods.SERVICE_START_PENDING => "正在启动",
        NativeMethods.SERVICE_STOP_PENDING => "正在停止",
        NativeMethods.SERVICE_RUNNING => "正在运行",
        NativeMethods.SERVICE_CONTINUE_PENDING => "正在恢复",
        NativeMethods.SERVICE_PAUSE_PENDING => "正在暂停",
        NativeMethods.SERVICE_PAUSED => "已暂停",
        _ => $"未知({CurrentState})",
    };

    public bool IsRunning => CurrentState is NativeMethods.SERVICE_RUNNING or NativeMethods.SERVICE_PAUSED
                                              or NativeMethods.SERVICE_START_PENDING
                                              or NativeMethods.SERVICE_STOP_PENDING
                                              or NativeMethods.SERVICE_CONTINUE_PENDING
                                              or NativeMethods.SERVICE_PAUSE_PENDING;

    /// <summary>列表展示用：服务类型（系统服务/用户服务/驱动）。</summary>
    public string TypeText
    {
        get
        {
            if ((ServiceType & NativeMethods.SERVICE_USER) != 0) return "用户服务";
            if ((ServiceType & NativeMethods.SERVICE_WIN32) != 0) return "系统服务";
            if ((ServiceType & (NativeMethods.SERVICE_KERNEL_DRIVER | NativeMethods.SERVICE_FILE_SYSTEM_DRIVER)) != 0)
                return "驱动";
            return $"其他(0x{ServiceType:X})";
        }
    }
}

/// <summary>服务详细配置（来自 QueryServiceConfig）。</summary>
public sealed class ServiceConfigInfo
{
    public uint ServiceType { get; init; }
    public uint StartType { get; init; }
    public uint ErrorControl { get; init; }
    public string BinaryPathName { get; init; } = "";
    public string StartName { get; init; } = "";
    public string? Description { get; init; }

    public string StartTypeText => StartType switch
    {
        NativeMethods.SERVICE_BOOT_START => "启动(引导)",
        NativeMethods.SERVICE_SYSTEM_START => "系统",
        NativeMethods.SERVICE_AUTO_START => "自动",
        NativeMethods.SERVICE_DEMAND_START => "手动",
        NativeMethods.SERVICE_DISABLED => "禁用",
        _ => $"未知({StartType})",
    };
}

/// <summary>SCM 句柄的安全包装。</summary>
internal sealed class SafeScHandle : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid
{
    private SafeScHandle() : base(true) { }
    public SafeScHandle(IntPtr handle) : base(true) { SetHandle(handle); }

    protected override bool ReleaseHandle() => NativeMethods.CloseServiceHandle(handle);
}

/// <summary>
/// 基于原生 SCM API 的服务管理封装：注册、删除、启动、停止、状态与配置查询、枚举。
/// 所有方法失败时抛出 Win32Exception（带系统错误描述）。
/// </summary>
public sealed class ServiceManager
{
    private SafeScHandle OpenManager(uint access)
    {
        var h = NativeMethods.OpenSCManager(null, null, access);
        if (h == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "打开服务控制管理器失败：" + Win32ErrorText());
        return new SafeScHandle(h);
    }

    private static string Win32ErrorText(int? code = null)
    {
        int err = code ?? Marshal.GetLastWin32Error();
        if (NativeMethods.FormatMessage(
                NativeMethods.FORMAT_MESSAGE_ALLOCATE_BUFFER |
                NativeMethods.FORMAT_MESSAGE_IGNORE_INSERTS |
                NativeMethods.FORMAT_MESSAGE_FROM_SYSTEM,
                IntPtr.Zero, (uint)err, 0, out IntPtr buf, 0, IntPtr.Zero) != 0 && buf != IntPtr.Zero)
        {
            string text = Marshal.PtrToStringUni(buf) ?? "";
            NativeMethods.LocalFree(buf);
            return text.Trim();
        }
        return $"错误代码 {err}";
    }

    private static void ThrowLastError(string prefix)
    {
        int err = Marshal.GetLastWin32Error();
        throw new Win32Exception(err, $"{prefix}：{Win32ErrorText(err)} (Win32 错误 {err})");
    }

    // ================= 注册 =================

    /// <summary>注册新服务，返回服务名。</summary>
    public string Register(ServiceRegistration reg)
    {
        uint serviceType = ComputeServiceType(reg);
        (uint startType, bool delayed) = ComputeStartType(reg.StartMode);

        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT | NativeMethods.SC_MANAGER_CREATE_SERVICE);

        string? startName = reg.Account == ServiceAccountKind.PerUser ? null : reg.ResolveStartName();
        if (reg.Account == ServiceAccountKind.SpecificUser && string.IsNullOrEmpty(startName))
            throw new InvalidOperationException("指定账户方式下必须填写用户名。");

        string? password = reg.Account == ServiceAccountKind.SpecificUser ? reg.Password : null;

        IntPtr h = NativeMethods.CreateService(
            scm.DangerousGetHandle(),
            reg.ServiceName.Trim(),
            string.IsNullOrWhiteSpace(reg.DisplayName) ? reg.ServiceName.Trim() : reg.DisplayName.Trim(),
            NativeMethods.SERVICE_ALL_ACCESS,
            serviceType,
            startType,
            NativeMethods.SERVICE_ERROR_NORMAL,
            reg.BuildBinaryPathName(),
            null, IntPtr.Zero, null,
            startName,
            password);

        if (h == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == NativeMethods.ERROR_SERVICE_EXISTS)
                throw new Win32Exception(err, $"服务 “{reg.ServiceName}” 已存在。可先删除，或使用“更新配置”。");
            throw new Win32Exception(err, $"创建服务失败：{Win32ErrorText(err)}");
        }

        using (new SafeScHandle(h))
        {
            if (!string.IsNullOrWhiteSpace(reg.Description))
            {
                SetDescription(h, reg.Description);
            }
            if (delayed)
            {
                var info = new NativeMethods.SERVICE_DELAYED_AUTO_START_INFO { fDelayedAutostart = true };
                if (!NativeMethods.ChangeServiceConfig2(h, NativeMethods.SERVICE_CONFIG_DELAYED_AUTO_START_INFO, ref info))
                    ThrowLastError("设置延迟自动启动失败");
            }
        }
        return reg.ServiceName;
    }

    private static uint ComputeServiceType(ServiceRegistration reg)
    {
        if (reg.Account == ServiceAccountKind.PerUser)
            return NativeMethods.SERVICE_USER_OWN_PROCESS;

        uint t = NativeMethods.SERVICE_WIN32_OWN_PROCESS;
        // “允许与桌面交互”仅对 LocalSystem 的 Win32 服务有效
        if (reg.CanInteract && reg.Account == ServiceAccountKind.LocalSystem)
            t |= NativeMethods.SERVICE_INTERACTIVE_PROCESS;
        return t;
    }

    private static (uint startType, bool delayed) ComputeStartType(ServiceStartMode mode) => mode switch
    {
        ServiceStartMode.Automatic => (NativeMethods.SERVICE_AUTO_START, false),
        ServiceStartMode.AutomaticDelayed => (NativeMethods.SERVICE_AUTO_START, true),
        ServiceStartMode.Manual => (NativeMethods.SERVICE_DEMAND_START, false),
        _ => (NativeMethods.SERVICE_DISABLED, false),
    };

    private static void SetDescription(IntPtr svc, string description)
    {
        IntPtr pDesc = Marshal.StringToHGlobalUni(description);
        try
        {
            var info = new NativeMethods.SERVICE_DESCRIPTION { lpDescription = pDesc };
            if (!NativeMethods.ChangeServiceConfig2(svc, NativeMethods.SERVICE_CONFIG_DESCRIPTION, ref info))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "设置服务描述失败：" + Win32ErrorText());
        }
        finally
        {
            Marshal.FreeHGlobal(pDesc);
        }
    }

    // ================= 更新配置 =================

    /// <summary>更新已存在服务的配置（路径、参数、账户、启动方式、显示名）。</summary>
    public void Update(ServiceRegistration reg)
    {
        uint serviceType = ComputeServiceType(reg);
        (uint startType, bool delayed) = ComputeStartType(reg.StartMode);
        string? startName = reg.Account == ServiceAccountKind.PerUser ? null : reg.ResolveStartName();
        string? password = reg.Account == ServiceAccountKind.SpecificUser ? reg.Password : null;

        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        using var svc = OpenServiceHandle(scm.DangerousGetHandle(), reg.ServiceName,
            NativeMethods.SERVICE_CHANGE_CONFIG | NativeMethods.SERVICE_QUERY_CONFIG);

        if (!NativeMethods.ChangeServiceConfig(
                svc.DangerousGetHandle(),
                serviceType, startType, NativeMethods.SERVICE_ERROR_NORMAL,
                reg.BuildBinaryPathName(),
                null, IntPtr.Zero, null,
                startName, password,
                string.IsNullOrWhiteSpace(reg.DisplayName) ? null : reg.DisplayName.Trim()))
            ThrowLastError("更新服务配置失败");

        if (!string.IsNullOrWhiteSpace(reg.Description))
            SetDescription(svc.DangerousGetHandle(), reg.Description);

        if (delayed || reg.StartMode != ServiceStartMode.AutomaticDelayed)
        {
            var info = new NativeMethods.SERVICE_DELAYED_AUTO_START_INFO
            {
                fDelayedAutostart = reg.StartMode == ServiceStartMode.AutomaticDelayed
            };
            // 该项失败不阻断整体更新
            NativeMethods.ChangeServiceConfig2(svc.DangerousGetHandle(),
                NativeMethods.SERVICE_CONFIG_DELAYED_AUTO_START_INFO, ref info);
        }
    }

    // ================= 删除 =================

    /// <summary>删除服务。若仍有句柄占用，则在最后个句柄关闭时移除。</summary>
    public void Uninstall(string serviceName)
    {
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        using var svc = OpenServiceHandle(scm.DangerousGetHandle(), serviceName, NativeMethods.DELETE_RIGHT);

        if (!NativeMethods.DeleteService(svc.DangerousGetHandle()))
            ThrowLastError("删除服务失败");
    }

    // ================= 启动 / 停止 =================

    /// <summary>启动服务。用户服务将使用当前登录用户的令牌启动。</summary>
    public void Start(string serviceName, string[]? args = null)
    {
        var reg = TryGetConfigInternal(serviceName, out var cfg);
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        using var svc = OpenServiceHandle(scm.DangerousGetHandle(), serviceName, NativeMethods.SERVICE_START);

        string[]? argv = args is { Length: > 0 } ? args : null;

        bool ok;
        if (reg is not null && (reg.Value & NativeMethods.SERVICE_USER_SERVICE) != 0)
        {
            // 用户服务：以当前登录用户的进程令牌启动
            if (!NativeMethods.OpenProcessToken(
                    NativeMethods.GetCurrentProcess(),
                    NativeMethods.TOKEN_QUERY | NativeMethods.TOKEN_DUPLICATE,
                    out IntPtr token))
                ThrowLastError("获取当前进程令牌失败");
            try
            {
                ok = NativeMethods.StartServicePerUser(svc.DangerousGetHandle(), token, (uint)(argv?.Length ?? 0), argv);
            }
            finally
            {
                NativeMethods.CloseHandle(token);
            }
        }
        else
        {
            ok = NativeMethods.StartServiceW(svc.DangerousGetHandle(), (uint)(argv?.Length ?? 0), argv);
        }

        if (!ok)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == NativeMethods.ERROR_SERVICE_MARKED_FOR_DELETE)
                throw new Win32Exception(err, "服务已被标记为删除，无法启动。");
            throw new Win32Exception(err, $"启动服务失败：{Win32ErrorText(err)}");
        }
    }

    /// <summary>停止服务。</summary>
    public void Stop(string serviceName)
    {
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        using var svc = OpenServiceHandle(scm.DangerousGetHandle(), serviceName, NativeMethods.SERVICE_STOP);
        var status = new NativeMethods.SERVICE_STATUS();
        if (!NativeMethods.ControlService(svc.DangerousGetHandle(), NativeMethods.SERVICE_CONTROL_STOP, ref status))
            ThrowLastError("停止服务失败");
    }

    /// <summary>
    /// 轮询等待服务进入目标状态或离开中间态（须在后台线程调用，会阻塞）。
    /// 超时后返回最后一次观测到的状态，不抛异常。
    /// </summary>
    public ServiceStatusInfo? WaitForState(string serviceName, uint targetState, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var st = QueryStatus(serviceName);
            if (st is null) return null;
            bool pending = st.CurrentState is NativeMethods.SERVICE_START_PENDING
                                                       or NativeMethods.SERVICE_STOP_PENDING
                                                       or NativeMethods.SERVICE_CONTINUE_PENDING
                                                       or NativeMethods.SERVICE_PAUSE_PENDING;
            if (!pending || st.CurrentState == targetState) return st;
            if (DateTime.UtcNow >= deadline) return st;
            System.Threading.Thread.Sleep(400);
        }
    }

    // ================= 状态查询 =================

    /// <summary>查询单个服务的运行状态（含 PID）。</summary>
    public ServiceStatusInfo? QueryStatus(string serviceName)
    {
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        IntPtr h = NativeMethods.OpenService(scm.DangerousGetHandle(), serviceName,
            NativeMethods.SERVICE_QUERY_STATUS);
        if (h == IntPtr.Zero)
        {
            if (Marshal.GetLastWin32Error() == NativeMethods.ERROR_SERVICE_DOES_NOT_EXIST) return null;
            ThrowLastError("打开服务失败");
        }
        using var svc = new SafeScHandle(h);

        if (!NativeMethods.QueryServiceStatus(svc.DangerousGetHandle(), out var st))
            ThrowLastError("查询服务状态失败");

        int pid = 0;
        int sspSize = Marshal.SizeOf<NativeMethods.SERVICE_STATUS_PROCESS>();
        IntPtr buf = Marshal.AllocHGlobal(sspSize);
        try
        {
            if (NativeMethods.QueryServiceStatusEx(svc.DangerousGetHandle(),
                    NativeMethods.SERVICE_STATUS_PROCESS_INFO, buf, (uint)sspSize, out _))
            {
                pid = (int)Marshal.PtrToStructure<NativeMethods.SERVICE_STATUS_PROCESS>(buf).dwProcessId;
            }
        }
        catch { /* 状态扩展信息缺失不影响主状态 */ }
        finally { Marshal.FreeHGlobal(buf); }

        var (name, disp) = GetNameAndDisplay(serviceName);
        return new ServiceStatusInfo
        {
            ServiceName = name,
            DisplayName = disp,
            CurrentState = st.dwCurrentState,
            ControlsAccepted = st.dwControlsAccepted,
            ServiceType = st.dwServiceType,
            Win32ExitCode = st.dwWin32ExitCode,
            ServiceSpecificExitCode = st.dwServiceSpecificExitCode,
            CheckPoint = st.dwCheckPoint,
            WaitHint = st.dwWaitHint,
            ProcessId = pid,
        };
    }

    private (string name, string display) GetNameAndDisplay(string serviceName)
    {
        // 从服务配置读取显示名；失败则回退为服务名本身
        try
        {
            var cfg = QueryConfig(serviceName);
            if (cfg is not null)
            {
                using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
                IntPtr h = NativeMethods.OpenService(scm.DangerousGetHandle(), serviceName, NativeMethods.SERVICE_QUERY_CONFIG);
                if (h != IntPtr.Zero)
                {
                    using var svc = new SafeScHandle(h);
                    IntPtr buf = Marshal.AllocHGlobal(8 * 1024);
                    try
                    {
                        if (NativeMethods.QueryServiceConfig(svc.DangerousGetHandle(), buf, 8 * 1024, out _))
                        {
                            var q = Marshal.PtrToStructure<NativeMethods.QUERY_SERVICE_CONFIG>(buf);
                            string disp = Marshal.PtrToStringUni(q.lpDisplayName) ?? serviceName;
                            return (serviceName, disp);
                        }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
        }
        catch { /* 回退 */ }
        return (serviceName, serviceName);
    }

    /// <summary>查询服务配置（路径、账户、启动方式、描述）。服务不存在返回 null。</summary>
    public ServiceConfigInfo? QueryConfig(string serviceName)
    {
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        IntPtr h = NativeMethods.OpenService(scm.DangerousGetHandle(), serviceName,
            NativeMethods.SERVICE_QUERY_CONFIG);
        if (h == IntPtr.Zero)
        {
            if (Marshal.GetLastWin32Error() == NativeMethods.ERROR_SERVICE_DOES_NOT_EXIST) return null;
            ThrowLastError("打开服务失败");
        }
        using var svc = new SafeScHandle(h);
        return ReadConfig(svc.DangerousGetHandle());
    }

    /// <summary>读取服务是否配置为“自动(延迟启动)”。读取失败按 false 处理。</summary>
    public bool IsDelayedAutoStart(string serviceName)
    {
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        IntPtr h = NativeMethods.OpenService(scm.DangerousGetHandle(), serviceName, NativeMethods.SERVICE_QUERY_CONFIG);
        if (h == IntPtr.Zero) return false;
        using var svc = new SafeScHandle(h);

        int size = Marshal.SizeOf<NativeMethods.SERVICE_DELAYED_AUTO_START_INFO>();
        IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            if (NativeMethods.QueryServiceConfig2(svc.DangerousGetHandle(),
                    NativeMethods.SERVICE_CONFIG_DELAYED_AUTO_START_INFO, buf, (uint)size, out _))
            {
                return Marshal.PtrToStructure<NativeMethods.SERVICE_DELAYED_AUTO_START_INFO>(buf).fDelayedAutostart;
            }
            return false;
        }
        catch { return false; }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private uint? TryGetConfigInternal(string serviceName, out ServiceConfigInfo? cfg)
    {
        cfg = null;
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        IntPtr h = NativeMethods.OpenService(scm.DangerousGetHandle(), serviceName, NativeMethods.SERVICE_QUERY_CONFIG);
        if (h == IntPtr.Zero) return null;
        using var svc = new SafeScHandle(h);
        cfg = ReadConfig(svc.DangerousGetHandle());
        return cfg.ServiceType;
    }

    private static ServiceConfigInfo ReadConfig(IntPtr svc)
    {
        NativeMethods.QueryServiceConfig(svc, IntPtr.Zero, 0, out uint needed);
        if (needed == 0) ThrowLastError("查询服务配置失败");
        IntPtr buf = Marshal.AllocHGlobal((int)needed);
        string? desc = null;
        try
        {
            if (!NativeMethods.QueryServiceConfig(svc, buf, needed, out _))
                ThrowLastError("查询服务配置失败");
            var q = Marshal.PtrToStructure<NativeMethods.QUERY_SERVICE_CONFIG>(buf);

            // 先探测所需长度（返回 false + ERROR_MORE_DATA 属正常），再读取内容
            NativeMethods.QueryServiceConfig2(svc, NativeMethods.SERVICE_CONFIG_DESCRIPTION, IntPtr.Zero, 0, out uint descNeeded);
            if (descNeeded > 0)
            {
                IntPtr pDesc = Marshal.AllocHGlobal((int)descNeeded);
                try
                {
                    if (NativeMethods.QueryServiceConfig2(svc, NativeMethods.SERVICE_CONFIG_DESCRIPTION, pDesc, descNeeded, out _))
                    {
                        var d = Marshal.PtrToStructure<NativeMethods.SERVICE_DESCRIPTION>(pDesc);
                        desc = d.lpDescription == IntPtr.Zero ? null : Marshal.PtrToStringUni(d.lpDescription);
                    }
                }
                finally { Marshal.FreeHGlobal(pDesc); }
            }

            return new ServiceConfigInfo
            {
                ServiceType = q.dwServiceType,
                StartType = q.dwStartType,
                ErrorControl = q.dwErrorControl,
                BinaryPathName = Marshal.PtrToStringUni(q.lpBinaryPathName) ?? "",
                StartName = Marshal.PtrToStringUni(q.lpServiceStartName) ?? "",
                Description = desc,
            };
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    // ================= 枚举 =================

    /// <summary>列出所有 Win32 与用户服务（带状态）。</summary>
    /// <remarks>
    /// 枚举改用 System.ServiceProcess.ServiceController（BCL 官方实现，封送稳定），
    /// 状态值统一映射回 Win32 SERVICE_* 常量，类型值直接取原生 dwServiceType 位。
    /// </remarks>
    public List<ServiceStatusInfo> ListServices()
    {
        var result = new List<ServiceStatusInfo>();
        foreach (var sc in System.ServiceProcess.ServiceController.GetServices())
        {
            try
            {
                result.Add(new ServiceStatusInfo
                {
                    ServiceName = sc.ServiceName,
                    DisplayName = sc.DisplayName,
                    CurrentState = ToWin32State(sc.Status),
                    ServiceType = (uint)sc.ServiceType,
                });
            }
            catch
            {
                // 个别服务的 DisplayName 无权限读取时跳过该项，不影响整体列表
            }
        }
        result.Sort((a, b) => string.Compare(a.ServiceName, b.ServiceName, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>把 ServiceControllerStatus 映射为 Win32 SERVICE_* 状态值。</summary>
    private static uint ToWin32State(System.ServiceProcess.ServiceControllerStatus s) => s switch
    {
        System.ServiceProcess.ServiceControllerStatus.Running => NativeMethods.SERVICE_RUNNING,
        System.ServiceProcess.ServiceControllerStatus.Stopped => NativeMethods.SERVICE_STOPPED,
        System.ServiceProcess.ServiceControllerStatus.Paused => NativeMethods.SERVICE_PAUSED,
        System.ServiceProcess.ServiceControllerStatus.StartPending => NativeMethods.SERVICE_START_PENDING,
        System.ServiceProcess.ServiceControllerStatus.StopPending => NativeMethods.SERVICE_STOP_PENDING,
        System.ServiceProcess.ServiceControllerStatus.ContinuePending => NativeMethods.SERVICE_CONTINUE_PENDING,
        System.ServiceProcess.ServiceControllerStatus.PausePending => NativeMethods.SERVICE_PAUSE_PENDING,
        _ => 0,
    };

    private const uint DELETE_RIGHT = 0x00010000;

    private static SafeScHandle OpenServiceHandle(IntPtr scm, string serviceName, uint access)
    {
        IntPtr h = NativeMethods.OpenService(scm, serviceName, access);
        if (h == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == NativeMethods.ERROR_SERVICE_DOES_NOT_EXIST)
                throw new Win32Exception(err, $"服务 “{serviceName}” 不存在。");
            throw new Win32Exception(err, $"打开服务失败：{Win32ErrorText(err)}");
        }
        return new SafeScHandle(h);
    }

    /// <summary>是否存在同名服务。</summary>
    public bool ServiceExists(string serviceName)
    {
        using var scm = OpenManager(NativeMethods.SC_MANAGER_CONNECT);
        IntPtr h = NativeMethods.OpenService(scm.DangerousGetHandle(), serviceName, NativeMethods.SERVICE_QUERY_CONFIG);
        if (h != IntPtr.Zero)
        {
            NativeMethods.CloseServiceHandle(h);
            return true;
        }
        return Marshal.GetLastWin32Error() != NativeMethods.ERROR_SERVICE_DOES_NOT_EXIST;
    }
}
