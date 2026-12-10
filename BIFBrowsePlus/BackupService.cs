using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BIFBrowsePlus;

/// <summary>設定ファイル(bbpsettings.json)のバックアップと復元。保存先は設定ファイルと同じ場所の backup フォルダー。
///
/// バックアップの種類:
///   最新の設定      settings.latest.json … 終了時と「今すぐバックアップ」で上書きする(1件)
///   安定版 #n       settings.stable.nnnn.日時.json … 設定を変更してから BackupStableHours 時間
///                   動作し続けたら作る(試行錯誤している間は作らない)。BackupKeep 世代まで保持し、超えた分は古いものから削除
///   復元前の設定 #n settings.prerestore.nnnn.日時.json … 復元・リセットの直前の設定(元に戻せるように残す)
///
/// 起動時: 設定ファイルが読めなければ、最新 → 安定版(新しい順)の順に、読めるバックアップから復元する。
/// バックアップの対象は、保存済みの設定ファイル(読み込める場合のみ。壊れた内容では最新を上書きしない)。</summary>
internal static class BackupService
{
    public enum BackupKind { Latest, Stable, PreRestore }
    public enum RestoreScope { All, ExclusionsOnly, OthersOnly }

    public sealed record BackupEntry(BackupKind Kind, int Seq, DateTime SavedUtc, string FilePath);
    public sealed record StartupResult(bool Recovered, string? From, string? BrokenCopy);

    const string LatestName = "settings.latest.json";
    const string StampFormat = "yyyyMMdd'T'HHmmss'Z'";
    static readonly Regex NumberedName = new(
        @"^settings\.(stable|prerestore)\.(\d{4,})\.(\d{8}T\d{6}Z)\.json$", RegexOptions.Compiled);

    static readonly object Gate = new();                 // ロック順: Gate → ConfigStore.WriteGate
    static readonly DateTime StartUtc = DateTime.UtcNow;
    static SettingsStore? _store;
    static System.Threading.Timer? _timer;

    public static string BackupDirectory => Path.Combine(ConfigStore.SettingsDirectory, "backup");

    static int Keep => Math.Clamp(_store?.Current.Raw.BackupKeep ?? 5, 1, 50);
    static double StableHours => _store?.Current.Raw.BackupStableHours ?? 24;

    // ------------------------------------------------------------------ 起動・終了

    /// <summary>設定ファイルが読めない場合に、バックアップから復元する。RepairUserConfig の前に呼ぶ。
    /// 復元できるバックアップが無ければ何もしない(その後の RepairUserConfig がひな形から作り直す)。</summary>
    public static StartupResult OnStartup()
    {
        try
        {
            lock (Gate)
            lock (ConfigStore.WriteGate)
            {
                bool exists = File.Exists(ConfigStore.FilePath);
                if (exists && IsReadable(ConfigStore.FilePath)) return new(false, null, null);

                foreach (var b in GetBackups().Where(b => b.Kind != BackupKind.PreRestore))
                {
                    if (!IsReadable(b.FilePath)) continue;

                    string? broken = null;
                    if (exists)
                    {
                        broken = ConfigStore.TryBackupBroken();       // 壊れたファイルは別名で残す
                        if (broken is null) return new(false, null, null);   // 退避できないなら上書きしない
                    }
                    ConfigStore.WriteText(ConfigStore.ReadAllTextShared(b.FilePath));
                    Log.Write(LogLevel.Info, $"設定ファイルをバックアップから復元しました: {Describe(b)}");
                    return new(true, Describe(b), broken);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"起動時のバックアップ復元に失敗: {ex.Message}");
        }
        return new(false, null, null);
    }

    /// <summary>安定版バックアップの監視を始める(SettingsStore を作った後に呼ぶ)。</summary>
    public static void StartMonitor(SettingsStore store)
    {
        _store = store;
        _timer = new System.Threading.Timer(_ => CheckStable(), null,
                                            TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10));
    }

    /// <summary>終了時に、最新のバックアップを更新する。</summary>
    public static void OnExit()
    {
        try
        {
            _timer?.Dispose();
            _timer = null;
            BackupNow(out _);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"終了時のバックアップに失敗: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ バックアップ

    /// <summary>「最新の設定」を、今の保存済み設定で上書きする。</summary>
    public static bool BackupNow(out string message)
    {
        try
        {
            lock (Gate)
            {
                string text;
                lock (ConfigStore.WriteGate)
                {
                    if (!File.Exists(ConfigStore.FilePath) || !IsReadable(ConfigStore.FilePath))
                    {
                        message = "設定ファイルを読み込めないため、バックアップを作成できませんでした。";
                        return false;
                    }
                    text = ConfigStore.ReadAllTextShared(ConfigStore.FilePath);
                }
                WriteBackupFile(Path.Combine(BackupDirectory, LatestName), text);
            }
            message = "最新のバックアップを作成しました。\r\n(保存済みの設定が対象です)";
            return true;
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"バックアップの作成に失敗: {ex.Message}");
            message = "バックアップを作成できませんでした。\r\n\r\n" + ex.Message;
            return false;
        }
    }

    /// <summary>設定を変更してから一定時間動作し続けていれば、安定版バックアップを作る。</summary>
    static void CheckStable()
    {
        try
        {
            lock (Gate)
            {
                string text;
                lock (ConfigStore.WriteGate)
                {
                    if (!File.Exists(ConfigStore.FilePath) || !IsReadable(ConfigStore.FilePath)) return;
                    text = ConfigStore.ReadAllTextShared(ConfigStore.FilePath);
                }

                // 直近の安定版と同じ内容なら、作らない
                var newest = GetBackups().FirstOrDefault(b => b.Kind == BackupKind.Stable);
                if (newest is not null && TryHashFile(newest.FilePath) == Hash(text)) return;

                double hours = StableHours;
                if (hours > 0)
                {
                    // 変更した時刻(または起動時刻の遅い方)から、指定時間たったか
                    var since = File.GetLastWriteTimeUtc(ConfigStore.FilePath);
                    if (since < StartUtc) since = StartUtc;
                    if (DateTime.UtcNow - since < TimeSpan.FromHours(hours)) return;
                }

                int seq = NextSeq(BackupKind.Stable);
                WriteBackupFile(NumberedPath(BackupKind.Stable, seq, DateTime.UtcNow), text);
                Prune(BackupKind.Stable);
                Log.Write(LogLevel.Info, $"安定版バックアップを作成しました (#{seq})");
            }
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"安定版バックアップの作成に失敗: {ex.Message}");
        }
    }

    /// <summary>現在の設定を「復元前の設定」として残す。復元・リセットの直前に呼ぶ
    /// (呼び出し側が ConfigStore.WriteGate を持っていること)。ファイルが無ければ何もしない。</summary>
    public static void SnapshotCurrentAsPreRestore()
    {
        if (!File.Exists(ConfigStore.FilePath)) return;
        string text = ConfigStore.ReadAllTextShared(ConfigStore.FilePath);
        WriteBackupFile(NumberedPath(BackupKind.PreRestore, NextSeq(BackupKind.PreRestore), DateTime.UtcNow), text);
        Prune(BackupKind.PreRestore);
    }

    // ------------------------------------------------------------------ 復元

    /// <summary>バックアップの一覧。最新 → 安定版(新しい順) → 復元前の設定(新しい順)。</summary>
    public static List<BackupEntry> GetBackups()
    {
        var list = new List<BackupEntry>();
        try
        {
            string dir = BackupDirectory;
            if (!Directory.Exists(dir)) return list;

            string latest = Path.Combine(dir, LatestName);
            if (File.Exists(latest))
                list.Add(new BackupEntry(BackupKind.Latest, 0, File.GetLastWriteTimeUtc(latest), latest));

            var numbered = new List<BackupEntry>();
            foreach (var f in Directory.EnumerateFiles(dir, "settings.*.json"))
            {
                var m = NumberedName.Match(Path.GetFileName(f));
                if (!m.Success) continue;
                var kind = m.Groups[1].Value == "stable" ? BackupKind.Stable : BackupKind.PreRestore;
                var saved = DateTime.ParseExact(m.Groups[3].Value, StampFormat, CultureInfo.InvariantCulture,
                                                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                numbered.Add(new BackupEntry(kind, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), saved, f));
            }
            list.AddRange(numbered.Where(b => b.Kind == BackupKind.Stable).OrderByDescending(b => b.Seq));
            list.AddRange(numbered.Where(b => b.Kind == BackupKind.PreRestore).OrderByDescending(b => b.Seq));
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"バックアップ一覧を取得できません: {ex.Message}");
        }
        return list;
    }

    /// <summary>バックアップから復元する。現在の設定は「復元前の設定」として残す。</summary>
    public static bool RestoreFrom(BackupEntry entry, RestoreScope scope, out string error)
    {
        try
        {
            lock (Gate)
            lock (ConfigStore.WriteGate)
            {
                string backupText = ConfigStore.ReadAllTextShared(entry.FilePath);
                JsonObject backup = ConfigStore.ParseObject(backupText);     // 読めないバックアップでは、何も変えない

                SnapshotCurrentAsPreRestore();

                string outText;
                if (scope == RestoreScope.All)
                {
                    // 古い版のバックアップで不足しているキーは、ひな形の値で補う(変更が無ければ、コメントごとそのまま戻す)
                    bool changed = ConfigStore.Sanitize(backup, [], []);
                    outText = changed ? backup.ToJsonString(ConfigStore.JsonOptions) : backupText;
                }
                else
                {
                    JsonObject current;
                    try { current = ConfigStore.ParseObject(ConfigStore.ReadAllTextShared(ConfigStore.FilePath)); }
                    catch { current = ConfigStore.DefaultsObject(); }
                    ConfigStore.Sanitize(current, [], []);
                    ConfigStore.Sanitize(backup, [], []);

                    string[] lists = [ConfigSchema.ExcludeNames, ConfigSchema.ExcludePaths];
                    JsonObject result;
                    if (scope == RestoreScope.ExclusionsOnly)
                    {
                        result = current;                                    // 除外リストだけ、バックアップの内容にする
                        foreach (var key in lists) result[key] = backup[key]!.DeepClone();
                    }
                    else
                    {
                        result = backup;                                     // 除外リスト以外を、バックアップの内容にする
                        foreach (var key in lists) result[key] = current[key]!.DeepClone();
                    }
                    outText = result.ToJsonString(ConfigStore.JsonOptions);
                }
                ConfigStore.WriteText(outText);
            }
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"バックアップの復元に失敗: {ex.Message}");
            error = ex.Message;
            return false;
        }

        Log.Write(LogLevel.Info, $"バックアップから復元しました: {Describe(entry)} ({scope})");
        _store?.Reload();                                                    // 復元した内容をアプリへ反映する
        error = "";
        return true;
    }

    public static string Describe(BackupEntry e)
    {
        string date = e.SavedUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);
        return e.Kind switch
        {
            BackupKind.Latest => $"最新の設定　{date}",
            BackupKind.Stable => $"安定版 #{e.Seq}　{date}",
            _ => $"復元前の設定 #{e.Seq}　{date}"
        };
    }

    // ------------------------------------------------------------------ 補助

    static bool IsReadable(string path)
    {
        try { ConfigStore.ParseObject(ConfigStore.ReadAllTextShared(path)); return true; }
        catch { return false; }
    }

    static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    static string? TryHashFile(string path)
    {
        try { return Hash(ConfigStore.ReadAllTextShared(path)); }
        catch { return null; }
    }

    static int NextSeq(BackupKind kind) =>
        GetBackups().Where(b => b.Kind == kind).Select(b => b.Seq).DefaultIfEmpty(0).Max() + 1;

    static string NumberedPath(BackupKind kind, int seq, DateTime utc) =>
        Path.Combine(BackupDirectory,
            $"settings.{(kind == BackupKind.Stable ? "stable" : "prerestore")}.{seq:D4}." +
            $"{utc.ToString(StampFormat, CultureInfo.InvariantCulture)}.json");

    static void Prune(BackupKind kind)
    {
        foreach (var b in GetBackups().Where(b => b.Kind == kind).OrderByDescending(b => b.Seq).Skip(Keep))
        {
            try { File.Delete(b.FilePath); }
            catch (Exception ex) { Log.Write(LogLevel.Error, $"古いバックアップを削除できません: {ex.Message}"); }
        }
    }

    /// <summary>一時ファイルに書いてから置き換える。</summary>
    static void WriteBackupFile(string path, string text)
    {
        Directory.CreateDirectory(BackupDirectory);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
