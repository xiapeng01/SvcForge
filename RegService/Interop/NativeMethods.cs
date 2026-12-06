using System.Runtime.InteropServices;

namespace RegService.Interop;

/// <summary>
/// advapi32 服务控制管理器 (SCM) 相关的 Win32 API 声明。
/// 说明：.NET 自带的 System.ServiceProcess.ServiceController 只能启停/查询现有服务，
/// 无法创建或删除服务，也无法指定运行账户，因此这里直接封装原生接口。
/// </summary>
internal static class NativeMethods
{
    private const string Advapi32 = "advapi32.dll";

    // ---------- 访问权限 ----------
    public const uint STANDARD_RIGHTS_REQUIRED = 0x000F0000;
    public const uint SYNCHRONIZE = 0x00100000;

    public const uint SC_MANAGER_CONNECT = 0x0001;
    public const uint SC_MANAGER_CREATE_SERVICE = 0x0002;
    public const uint SC_MANAGER_ENUMERATE_SERVICE = 0x0004;
    public const uint SC_MANAGER_LOCK = 0x0008;
    public const uint SC_MANAGER_QUERY_LOCK_STATUS = 0x0010;
    public const uint SC_MANAGER_MODIFY_BOOT_CONFIG = 0x0020;
    public const uint SC_MANAGER_ALL_ACCESS =
        STANDARD_RIGHTS_REQUIRED | SYNCHRONIZE | 0x3F;

    public const uint SERVICE_QUERY_CONFIG = 0x0001;
    public const uint SERVICE_CHANGE_CONFIG = 0x0002;
    public const uint SERVICE_QUERY_STATUS = 0x0004;
    public const uint SERVICE_ENUMERATE_DEPENDENTS = 0x0008;
    public const uint SERVICE_START = 0x0010;
    public const uint SERVICE_STOP = 0x0020;
    public const uint SERVICE_USER_DEFINED_CONTROL = 0x0100;
    public const uint SERVICE_ALL_ACCESS =
        STANDARD_RIGHTS_REQUIRED | SYNCHRONIZE | 0xFFFF;

    // ---------- 服务类型 ----------
    public const uint SERVICE_KERNEL_DRIVER = 0x00000001;
    public const uint SERVICE_FILE_SYSTEM_DRIVER = 0x00000002;
    public const uint SERVICE_WIN32_OWN_PROCESS = 0x00000010;
    public const uint SERVICE_WIN32_SHARE_PROCESS = 0x00000020;
    /// <summary>“每位用户服务”标志位（Windows 10+）。用户服务类型 = 0x40 | win32 位。</summary>
    public const uint SERVICE_USER_SERVICE = 0x00000040;
    public const uint SERVICE_USER_OWN_PROCESS = 0x00000050;   // SERVICE_USER_SERVICE | SERVICE_WIN32_OWN_PROCESS
    public const uint SERVICE_USER_SHARE_PROCESS = 0x00000060; // SERVICE_USER_SERVICE | SERVICE_WIN32_SHARE_PROCESS
    public const uint SERVICE_INTERACTIVE_PROCESS = 0x00000100;
    public const uint SERVICE_WIN32 = SERVICE_WIN32_OWN_PROCESS | SERVICE_WIN32_SHARE_PROCESS;
    /// <summary>判定“是否用户服务”用的掩码，必须用 0x40 标志位本身。</summary>
    public const uint SERVICE_USER = SERVICE_USER_SERVICE;

    // ---------- 启动类型 ----------
    public const uint SERVICE_BOOT_START = 0x00000000;
    public const uint SERVICE_SYSTEM_START = 0x00000001;
    public const uint SERVICE_AUTO_START = 0x00000002;
    public const uint SERVICE_DEMAND_START = 0x00000003;
    public const uint SERVICE_DISABLED = 0x00000004;

    // ---------- 错误严重级别 ----------
    public const uint SERVICE_ERROR_IGNORE = 0x00000000;
    public const uint SERVICE_ERROR_NORMAL = 0x00000001;
    public const uint SERVICE_ERROR_WARNING = 0x00000002;
    public const uint SERVICE_ERROR_CRITICAL = 0x00000003;

    /// <summary>删除服务的访问权限 (DELETE)。</summary>
    public const uint DELETE_RIGHT = 0x00010000;

    // ---------- 控制码 ----------
    public const uint SERVICE_CONTROL_STOP = 0x00000001;
    public const uint SERVICE_CONTROL_PAUSE = 0x00000002;
    public const uint SERVICE_CONTROL_CONTINUE = 0x00000003;
    public const uint SERVICE_CONTROL_INTERROGATE = 0x00000004;
    public const uint SERVICE_CONTROL_SHUTDOWN = 0x00000005;

    // ---------- 服务状态 ----------
    public const uint SERVICE_STOPPED = 0x00000001;
    public const uint SERVICE_START_PENDING = 0x00000002;
    public const uint SERVICE_STOP_PENDING = 0x00000003;
    public const uint SERVICE_RUNNING = 0x00000004;
    public const uint SERVICE_CONTINUE_PENDING = 0x00000005;
    public const uint SERVICE_PAUSE_PENDING = 0x00000006;
    public const uint SERVICE_PAUSED = 0x00000007;

    public const uint SERVICE_ACCEPT_STOP = 0x00000001;
    public const uint SERVICE_ACCEPT_PAUSE_CONTINUE = 0x00000002;
    public const uint SERVICE_ACCEPT_SHUTDOWN = 0x00000004;

    // ---------- 状态标志 ----------
    public const uint SERVICE_ACTIVE = 0x00000001;
    public const uint SERVICE_INACTIVE = 0x00000002;
    public const uint SERVICE_STATE_ALL = SERVICE_ACTIVE | SERVICE_INACTIVE;

    public const uint SERVICE_CONFIG_DESCRIPTION = 0x00000001;
    public const uint SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 0x00000003;
    public const uint SERVICE_CONFIG_PREFERRED_NODE = 0x00000009;
    public const uint SERVICE_CONFIG_SERVICE_SID_INFO = 0x00000005;

    /// <summary>服务不存在。</summary>
    public const int ERROR_SERVICE_DOES_NOT_EXIST = 1060;

    /// <summary>服务已存在。</summary>
    public const int ERROR_SERVICE_EXISTS = 1073;

    /// <summary>服务已标记为删除，尚未真正移除。</summary>
    public const int ERROR_SERVICE_MARKED_FOR_DELETE = 1072;

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct QUERY_SERVICE_CONFIG
    {
        public uint dwServiceType;
        public uint dwStartType;
        public uint dwErrorControl;
        public IntPtr lpBinaryPathName;
        public IntPtr lpLoadOrderGroup;
        public uint dwTagId;
        public IntPtr lpDependencies;
        public IntPtr lpServiceStartName;
        public IntPtr lpDisplayName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_DESCRIPTION
    {
        public IntPtr lpDescription;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_DELAYED_AUTO_START_INFO
    {
        public bool fDelayedAutostart;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_SERVICE_SID_INFO
    {
        public uint dwServiceSidType;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct ENUM_SERVICE_STATUS
    {
        public string lpServiceName;
        public string lpDisplayName;
        public SERVICE_STATUS ServiceStatus;
    }

    // ---------- 句柄管理 ----------

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr OpenSCManager(string? machineName, string? databaseName, uint desiredAccess);

    [DllImport(Advapi32, SetLastError = true)]
    public static extern bool CloseServiceHandle(IntPtr handle);

    // ---------- 服务生命周期 ----------

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateService(
        IntPtr scManager,
        string serviceName,
        string displayName,
        uint desiredAccess,
        uint serviceType,
        uint startType,
        uint errorControl,
        string binaryPathName,
        string? loadOrderGroup,
        IntPtr tagId,
        string? dependencies,
        string? serviceStartName,
        string? password);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr OpenService(IntPtr scManager, string serviceName, uint desiredAccess);

    [DllImport(Advapi32, SetLastError = true)]
    public static extern bool DeleteService(IntPtr service);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool StartServiceW(IntPtr service, uint numArgs, string[]? args);

    /// <summary>启动“按登录用户运行”的用户服务（Windows 8.1+）。</summary>
    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool StartServicePerUser(IntPtr service, IntPtr token, uint numArgs, string[]? args);

    [DllImport(Advapi32, SetLastError = true)]
    public static extern bool ControlService(IntPtr service, uint control, ref SERVICE_STATUS status);

    [DllImport(Advapi32, SetLastError = true)]
    public static extern bool QueryServiceStatus(IntPtr service, out SERVICE_STATUS status);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool ChangeServiceConfig(
        IntPtr service,
        uint serviceType,
        uint startType,
        uint errorControl,
        string? binaryPathName,
        string? loadOrderGroup,
        IntPtr tagId,
        string? dependencies,
        string? serviceStartName,
        string? password,
        string? displayName);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool ChangeServiceConfig2(
        IntPtr service,
        uint infoLevel,
        ref SERVICE_DESCRIPTION info);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool ChangeServiceConfig2(
        IntPtr service,
        uint infoLevel,
        ref SERVICE_DELAYED_AUTO_START_INFO info);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool QueryServiceConfig(
        IntPtr service,
        IntPtr buffer,
        uint bufSize,
        out uint bytesNeeded);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool QueryServiceConfig2(
        IntPtr service,
        uint infoLevel,
        IntPtr buffer,
        uint bufSize,
        out uint bytesNeeded);

    [DllImport(Advapi32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool EnumServicesStatusEx(
        IntPtr scManager,
        uint infoLevel,
        uint serviceType,
        uint serviceState,
        IntPtr buffer,
        uint bufSize,
        out uint servicesReturned,
        out uint totalAvail,
        ref uint enumResume,
        string? groupName);

    public const uint SC_ENUM_PROCESS_INFO = 0;

    // ---------- 进程令牌（启动用户服务用） ----------

    [DllImport("kernel32.dll")]
    public static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    public const uint TOKEN_DUPLICATE = 0x0002;
    public const uint TOKEN_QUERY = 0x0008;

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_STATUS_PROCESS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
        public uint dwProcessId;
        public uint ServiceFlags;
    }

    public const uint SERVICE_STATUS_PROCESS_INFO = 0;

    [DllImport(Advapi32, SetLastError = true)]
    public static extern bool QueryServiceStatusEx(
        IntPtr service,
        uint infoLevel,
        IntPtr buffer,
        uint bufSize,
        out uint bytesNeeded);

    // ---------- 其它 ----------

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern uint FormatMessage(
        uint flags,
        IntPtr source,
        uint messageId,
        uint languageId,
        out IntPtr buffer,
        uint size,
        IntPtr arguments);

    public const uint FORMAT_MESSAGE_ALLOCATE_BUFFER = 0x00000100;
    public const uint FORMAT_MESSAGE_IGNORE_INSERTS = 0x00000200;
    public const uint FORMAT_MESSAGE_FROM_SYSTEM = 0x00001000;

    [DllImport("kernel32.dll")]
    public static extern void LocalFree(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool QueryServiceLockStatus(
        IntPtr scManager,
        IntPtr buffer,
        uint bufSize,
        out uint bytesNeeded);
}
