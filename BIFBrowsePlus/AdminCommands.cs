using System.Diagnostics;
using System.Security.Principal;

namespace BIFBrowsePlus;

/// <summary>インストーラーなどから呼ばれる管理用コマンド。常駐は開始せず、処理が終わったら終了する。
///
///   BIFBrowsePlus.exe --exit              起動中の BIFBrowsePlus を、メニューの「終了」と同じ手順で終了させる
///   BIFBrowsePlus.exe --remove-autostart  自動起動の登録(タスクスケジューラ)を解除する
///
/// 2 つを同時に指定した場合は、--exit → --remove-autostart の順に実行する。
/// 画面表示とログ出力はしない(結果は終了コードで返す)。管理者権限が必要。
///
/// 終了コード: 0=成功(対象が無かった場合も含む) / 1=失敗 / 2=管理者権限が必要 / 3=引数が不正</summary>
internal static class AdminCommands
{
    public const int Ok = 0, Failed = 1, NeedAdmin = 2, BadArgs = 3;

    /// <summary>終了を知らせる名前付きイベント。常駐側(TrayApp)が起動中ずっと保持し、
    /// --exit はこれを Set して、常駐が終了するのを待つ。
    /// Global にして、別のセッション(別ユーザーでログオン中など)の常駐にも届くようにする。</summary>
    public const string ExitEventName = @"Global\BIFBrowsePlus.Exit";
    const int ExitWaitSeconds = 15;

    // ------------------------------------------------------------------ コマンド側

    public static int Run(string[] args)
    {
        bool exit = false, removeAutoStart = false;
        foreach (var a in args)
        {
            if (a.Equals("--exit", StringComparison.OrdinalIgnoreCase)) exit = true;
            else if (a.Equals("--remove-autostart", StringComparison.OrdinalIgnoreCase)) removeAutoStart = true;
            else return BadArgs;                // 打ち間違いで、常駐が起動してしまうことを防ぐ
        }

        // アンインストール後に、ログフォルダーが残らないようにする
        Log.Enabled = false;

        if (!IsAdministrator()) return NeedAdmin;

        int result = Ok;
        if (exit)
        {
            int r = ExitRunningInstances();
            if (r != Ok) result = r;
        }
        if (removeAutoStart)
        {
            int r = AutoStart.TryDisable(out _) ? Ok : Failed;     // 登録が無ければ成功扱い
            if (r != Ok && result == Ok) result = r;
        }
        return result;
    }

    static bool IsAdministrator()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>起動中の BIFBrowsePlus に終了を知らせ、すべて終了するまで待つ。</summary>
    static int ExitRunningInstances()
    {
        int self = Environment.ProcessId;
        var others = Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName)
                            .Where(p => p.Id != self).ToList();
        try
        {
            if (others.Count == 0) return Ok;          // 起動していない

            // 起動直後の常駐は、イベントをまだ作っていないことがあるので、少し待つ
            EventWaitHandle? signal = null;
            var openDeadline = DateTime.UtcNow.AddSeconds(3);
            while (signal is null)
            {
                // 権限を指定しない場合は、Set と待機に必要な権限(Modify | Synchronize)で開く
                if (EventWaitHandle.TryOpenExisting(ExitEventName, out signal)) break;
                if (DateTime.UtcNow >= openDeadline || others.All(HasExited)) break;
                Thread.Sleep(100);
            }

            using (signal)
            {
                signal?.Set();                          // 常駐側が、メニューの「終了」と同じ処理を実行する

                var deadline = DateTime.UtcNow.AddSeconds(ExitWaitSeconds);
                bool allExited = others.All(p =>
                    HasExited(p) || p.WaitForExit(Math.Max(0, (int)(deadline - DateTime.UtcNow).TotalMilliseconds)));

                // 終了できたときだけイベントを戻す(終了しない場合は、あとから終了できるよう残す)
                if (allExited) { try { signal?.Reset(); } catch { } }
                return allExited ? Ok : Failed;
            }
        }
        catch
        {
            return Failed;
        }
        finally
        {
            foreach (var p in others) p.Dispose();
        }
    }

    static bool HasExited(Process p)
    {
        try { return p.HasExited; }
        catch { return true; }                          // 取得できない = すでに無いものとみなす
    }
}
