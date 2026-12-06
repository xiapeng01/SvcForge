using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Win32.TaskScheduler;
using WinTask = Microsoft.Win32.TaskScheduler.Task;

namespace RegService.Services;

/// <summary>计划任务的运行账户方式。</summary>
public enum TaskAccountKind
{
    /// <summary>SYSTEM（本地系统，始终可运行）。</summary>
    System,
    /// <summary>当前用户（存储凭据方式运行，不保存密码）。</summary>
    CurrentUser,
    /// <summary>指定用户与密码。</summary>
    SpecificUser,
}

/// <summary>计划任务的触发方式。</summary>
public enum TaskTriggerKind
{
    /// <summary>计算机启动时运行。</summary>
    Boot,
    /// <summary>用户登录时运行。</summary>
    Logon,
    /// <summary>仅手动启动（占位触发器安排在极远的将来）。</summary>
    Manual,
}

/// <summary>创建或更新计划任务的表单输入。</summary>
public sealed class TaskDefInput
{
    public string TaskName { get; set; } = "";
    public string Description { get; set; } = "";
    public string ExePath { get; set; } = "";
    public string Arguments { get; set; } = "";
    public TaskAccountKind Account { get; set; } = TaskAccountKind.System;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public TaskTriggerKind Trigger { get; set; } = TaskTriggerKind.Boot;
    public bool RunHighest { get; set; } = true;
}

/// <summary>任务列表行数据。</summary>
public sealed class TaskListItem
{
    public string TaskName { get; init; } = "";
    public string StateText { get; init; } = "";
    public string TargetName { get; init; } = "";
    public DateTime LastRun { get; init; }
    public DateTime NextRun { get; init; }
    public string LastRunText => LastRun == default ? "—" : LastRun.ToString("yyyy-MM-dd HH:mm");
    public string NextRunText => NextRun == default || NextRun.Year > 2030 ? "—" : NextRun.ToString("yyyy-MM-dd HH:mm");
}

/// <summary>任务详细信息（状态查询与回填表单用）。</summary>
public sealed class TaskDetailInfo
{
    public string TaskName { get; init; } = "";
    public string Description { get; init; } = "";
    public string StateText { get; init; } = "";
    public string Target { get; init; } = "";
    public string Arguments { get; init; } = "";
    public string UserName { get; init; } = "";
    public string LogonText { get; init; } = "";
    public string TriggerText { get; init; } = "";
    public DateTime LastRun { get; init; }
    public DateTime NextRun { get; init; }
    public bool Enabled { get; init; }
    public bool Highest { get; init; }

    /// <summary>对应界面账户下拉框索引（0/1/2）。</summary>
    public int AccountIndex { get; init; }
    /// <summary>对应界面触发方式下拉框索引（0/1/2）。</summary>
    public int TriggerIndex { get; init; }

    public string LastRunText => LastRun == default ? "—" : LastRun.ToString("yyyy-MM-dd HH:mm:ss");
    public string NextRunText => NextRun == default || NextRun.Year > 2030 ? "—" : NextRun.ToString("yyyy-MM-dd HH:mm:ss");
}

/// <summary>
/// 基于 Windows 任务计划程序（Task Scheduler 2.0 COM）的计划任务管理。
/// 所有方法均为同步阻塞调用，UI 层负责放到后台线程执行。
/// </summary>
public sealed class TaskSchedulerService
{
    /// <summary>“仅手动启动”任务的占位触发时间（远未来，实际不会触发）。</summary>
    private static readonly DateTime ManualPlaceholderTime = new(2099, 1, 1);

    public static string CurrentUserQualified =>
        $"{Environment.UserDomainName}\\{Environment.UserName}";

    // ==================== 列表 / 查询 ====================

    public List<TaskListItem> ListTasks()
    {
        using var ts = new TaskService();
        var list = new List<TaskListItem>();
        foreach (var t in ts.RootFolder.Tasks)
        {
            var exec = GetExec(t);
            list.Add(new TaskListItem
            {
                TaskName = t.Name,
                StateText = StateText(t),
                TargetName = exec is null ? "—" : Path.GetFileName(exec.Path),
                LastRun = t.LastRunTime,
                NextRun = t.NextRunTime,
            });
        }
        return list.OrderBy(x => x.TaskName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public TaskDetailInfo? Query(string taskName)
    {
        using var ts = new TaskService();
        var t = ts.GetTask(taskName);
        if (t is null) return null;
        return BuildDetail(t);
    }

    // ==================== 创建 / 更新 ====================

    public void RegisterOrUpdate(TaskDefInput def)
    {
        using var ts = new TaskService();
        using var td = ts.NewTask();

        td.RegistrationInfo.Description = def.Description;
        td.Principal.RunLevel = def.RunHighest ? TaskRunLevel.Highest : TaskRunLevel.LUA;

        // 常驻程序场景：不受电池限制、不设置超时强杀
        td.Settings.DisallowStartIfOnBatteries = false;
        td.Settings.StopIfGoingOnBatteries = false;
        td.Settings.ExecutionTimeLimit = TimeSpan.Zero;
        td.Settings.RestartCount = 0;
        td.Settings.MultipleInstances = TaskInstancesPolicy.IgnoreNew;

        Trigger trigger = def.Trigger switch
        {
            TaskTriggerKind.Boot => new BootTrigger(),
            TaskTriggerKind.Logon => new LogonTrigger(),
            _ => new TimeTrigger(ManualPlaceholderTime),
        };
        td.Triggers.Add(trigger);

        string? workingDir = Path.GetDirectoryName(def.ExePath);
        td.Actions.Add(new ExecAction(def.ExePath,
            string.IsNullOrWhiteSpace(def.Arguments) ? null : def.Arguments.Trim(),
            workingDir));

        var (user, logon, password) = def.Account switch
        {
            TaskAccountKind.System => ("SYSTEM", TaskLogonType.ServiceAccount, (string?)null),
            TaskAccountKind.CurrentUser => (CurrentUserQualified, TaskLogonType.S4U, null),
            _ => (def.UserName, TaskLogonType.Password, def.Password),
        };

        ts.RootFolder.RegisterTaskDefinition(def.TaskName, td, TaskCreation.CreateOrUpdate,
            user, string.IsNullOrEmpty(password) ? null : password, logon);
    }

    // ==================== 启动 / 停止 / 删除 ====================

    /// <summary>启动任务（被禁用则先启用），并短暂等待其进入运行状态。</summary>
    public string Start(string taskName)
    {
        using var ts = new TaskService();
        var t = RequireTask(ts, taskName);
        if (!t.Enabled) t.Enabled = true;
        t.Run();

        for (int i = 0; i < 10; i++)
        {
            if (t.State is TaskState.Running or TaskState.Queued) break;
            Thread.Sleep(400);
        }
        return StateText(t);
    }

    /// <summary>
    /// 停止任务：先禁用（防止触发器再次拉起），再结束该任务映像路径对应的进程。
    /// 返回被结束的进程数。
    /// </summary>
    public int Stop(string taskName)
    {
        using var ts = new TaskService();
        var t = RequireTask(ts, taskName);
        var exec = GetExec(t);

        if (t.Enabled) t.Enabled = false;

        string exe = (exec?.Path ?? "").Trim().TrimStart('"');
        if (exe.Length == 0 || !File.Exists(exe)) return 0;
        return KillProcessesByPath(exe);
    }

    public void Delete(string taskName)
    {
        using var ts = new TaskService();
        RequireTask(ts, taskName);
        ts.RootFolder.DeleteTask(taskName);
    }

    // ==================== 内部辅助 ====================

    private static WinTask RequireTask(TaskService ts, string taskName)
        => ts.GetTask(taskName)
           ?? throw new InvalidOperationException($"计划任务 “{taskName}” 不存在。");

    private static ExecAction? GetExec(WinTask t)
    {
        try { return t.Definition.Actions.OfType<ExecAction>().FirstOrDefault(); }
        catch { return null; }
    }

    private static string StateText(WinTask t) => t.State switch
    {
        TaskState.Running => "运行中",
        TaskState.Queued => "排队中",
        TaskState.Ready => "就绪（未运行）",
        TaskState.Disabled => "已禁用",
        _ => t.State.ToString(),
    };

    private TaskDetailInfo BuildDetail(WinTask t)
    {
        var exec = GetExec(t);
        var principal = t.Definition.Principal;
        string user = principal.UserId ?? "";
        var logon = principal.LogonType;
        bool isSystem = user.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase)
                        || user.Equals("LocalSystem", StringComparison.OrdinalIgnoreCase);
        bool isCurrentUser = user.Equals(CurrentUserQualified, StringComparison.OrdinalIgnoreCase);

        var trigger = t.Definition.Triggers.FirstOrDefault();
        var (trigText, trigIndex) = trigger switch
        {
            BootTrigger => ("开机启动", 0),
            LogonTrigger => ("用户登录时", 1),
            TimeTrigger tt when tt.StartBoundary.Year >= 2099 => ("仅手动", 2),
            TimeTrigger tt => ($"定时 {tt.StartBoundary:yyyy-MM-dd HH:mm}", 2),
            null => ("无触发器", 2),
            _ => (trigger.TriggerType.ToString(), 2),
        };

        return new TaskDetailInfo
        {
            TaskName = t.Name,
            Description = t.Definition.RegistrationInfo.Description ?? "",
            StateText = StateText(t),
            Enabled = t.Enabled,
            Target = exec?.Path ?? "—",
            Arguments = exec?.Arguments ?? "",
            UserName = user,
            LogonText = LogonText(logon),
            Highest = principal.RunLevel == TaskRunLevel.Highest,
            TriggerText = trigText,
            TriggerIndex = trigIndex,
            AccountIndex = isSystem ? 0 : isCurrentUser ? 1 : 2,
            LastRun = t.LastRunTime,
            NextRun = t.NextRunTime,
        };
    }

    private static string LogonText(TaskLogonType l) => l switch
    {
        TaskLogonType.Password => "存储密码",
        TaskLogonType.S4U => "不存密码（Kerberos 票据）",
        TaskLogonType.ServiceAccount => "服务账户",
        TaskLogonType.InteractiveToken => "仅交互式登录",
        TaskLogonType.Group => "用户组",
        TaskLogonType.None => "无",
        _ => l.ToString(),
    };

    /// <summary>按映像完整路径精确匹配并结束进程（跨位数或权限不足时跳过）。</summary>
    private static int KillProcessesByPath(string fullPath)
    {
        string target = Path.GetFullPath(fullPath);
        int killed = 0;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                string? fileName = null;
                try { fileName = p.MainModule?.FileName; }
                catch
                {
                    // 32/64 位差异或访问受限，无法确认映像路径，跳过
                    continue;
                }
                if (fileName is null) continue;
                try
                {
                    if (!string.Equals(Path.GetFullPath(fileName), target, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                catch { continue; }

                try
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(3000);
                    killed++;
                }
                catch { /* 进程可能已自行退出 */ }
            }
        }
        return killed;
    }
}
