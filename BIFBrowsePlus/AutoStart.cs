using System.Runtime.InteropServices;
using System.Security.Principal;

namespace BIFBrowsePlus;

/// <summary>タスクスケジューラへの自動起動の登録。
/// このアプリは管理者権限で動くため、ログオンの10秒後に「最上位の特権」で起動するタスクを作る。
/// COM(Schedule.Service)を遅延バインドで使い、schtasks.exe の出力解析(文字コード問題)は避ける。</summary>
internal static class AutoStart
{
    const string TaskName = "BIFBrowsePlus";

    // Task Scheduler の定数
    const int TASK_CREATE_OR_UPDATE = 6;
    const int TASK_LOGON_INTERACTIVE_TOKEN = 3;
    const int TASK_TRIGGER_LOGON = 9;
    const int TASK_ACTION_EXEC = 0;
    const int TASK_RUNLEVEL_HIGHEST = 1;
    const int TASK_INSTANCES_IGNORE_NEW = 2;

    /// <summary>Registered: true=登録あり / false=なし / null=確認できなかった。Path: 登録されている実行ファイル。</summary>
    public readonly record struct State(bool? Registered, string? Path)
    {
        /// <summary>登録されているが、いま動いている実行ファイルと場所が違う。</summary>
        public bool PathMismatch =>
            Registered == true && Path is not null &&
            !string.Equals(Path.Trim('"'), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
    }

    static dynamic Connect()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service")
                   ?? throw new InvalidOperationException(Str.TaskSchedulerUnavailable);
        dynamic svc = Activator.CreateInstance(type)!;
        svc.Connect();
        return svc;
    }

    static bool IsNotFound(Exception ex) =>
        ex is FileNotFoundException || ex is COMException { HResult: -2147024894 };   // 0x80070002

    public static State Detect()
    {
        try
        {
            dynamic folder = Connect().GetFolder("\\");
            try
            {
                dynamic task = folder.GetTask(TaskName);
                string? path = task.Definition.Actions[1].Path;
                return new State(true, path);
            }
            catch (Exception ex) when (IsNotFound(ex))
            {
                return new State(false, null);
            }
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogAutoStartDetectFailed(ex.Message));
            return new State(null, null);
        }
    }

    /// <summary>現在の実行ファイルで登録する(登録済みなら上書きして、場所を更新する)。</summary>
    public static bool TryEnable(out string error)
    {
        try
        {
            string exe = Environment.ProcessPath
                         ?? throw new InvalidOperationException(Str.ExePathUnavailable);
            string user = WindowsIdentity.GetCurrent().Name;

            dynamic svc = Connect();
            dynamic folder = svc.GetFolder("\\");
            dynamic def = svc.NewTask(0);

            def.RegistrationInfo.Description = Str.TaskDescription;

            def.Principal.UserId = user;
            def.Principal.LogonType = TASK_LOGON_INTERACTIVE_TOKEN;
            def.Principal.RunLevel = TASK_RUNLEVEL_HIGHEST;

            def.Settings.DisallowStartIfOnBatteries = false;     // ノートPCのバッテリー駆動でも起動する
            def.Settings.StopIfGoingOnBatteries = false;
            def.Settings.ExecutionTimeLimit = "PT0S";            // 常駐するので時間制限なし
            def.Settings.MultipleInstances = TASK_INSTANCES_IGNORE_NEW;

            dynamic trigger = def.Triggers.Create(TASK_TRIGGER_LOGON);
            trigger.UserId = user;
            trigger.Delay = "PT10S";                             // ログオンの10秒後
            trigger.Enabled = true;

            dynamic action = def.Actions.Create(TASK_ACTION_EXEC);
            action.Path = exe;
            action.WorkingDirectory = Path.GetDirectoryName(exe);

            folder.RegisterTaskDefinition(TaskName, def, TASK_CREATE_OR_UPDATE, user, null,
                                          TASK_LOGON_INTERACTIVE_TOKEN);
            error = "";
            Log.Write(LogLevel.Info, Str.LogAutoStartRegistered(exe));
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Write(LogLevel.Error, Str.LogAutoStartRegisterFailed(ex.Message));
            return false;
        }
    }

    /// <summary>登録を削除する(もともと無ければ成功扱い)。</summary>
    public static bool TryDisable(out string error)
    {
        try
        {
            dynamic folder = Connect().GetFolder("\\");
            folder.DeleteTask(TaskName, 0);
            Log.Write(LogLevel.Info, Str.LogAutoStartRemoved);
        }
        catch (Exception ex) when (IsNotFound(ex))
        {
            // 登録されていない
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Write(LogLevel.Error, Str.LogAutoStartRemoveFailed(ex.Message));
            return false;
        }
        error = "";
        return true;
    }

    /// <summary>実行ファイルを移動していた場合に、登録内容を現在の場所へ更新する(起動時に別スレッドで呼ぶ)。</summary>
    public static void VerifyRegisteredPath()
    {
        try
        {
            var state = Detect();
            if (!state.PathMismatch) return;
            Log.Write(LogLevel.Info, Str.LogAutoStartPathMismatch(state.Path));
            TryEnable(out _);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogAutoStartVerifyFailed(ex.Message));
        }
    }

    /// <summary>管理者権限で自動起動する実行ファイルが、通常のユーザー権限で書き換えられる場所にあると、
    /// 差し替えによって管理者権限を得られてしまう。Program Files / Windows 配下なら安全とみなす。</summary>
    public static bool IsProtectedInstallLocation()
    {
        string? exe = Environment.ProcessPath;
        if (exe is null) return false;
        foreach (var folder in new[]
        {
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.Windows
        })
        {
            string root = Environment.GetFolderPath(folder);
            if (root.Length == 0) continue;
            if (!root.EndsWith('\\')) root += "\\";
            if (exe.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
