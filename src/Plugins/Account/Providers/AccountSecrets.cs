using System;
using System.Collections.Generic;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>凭据读取状态。只有 Ready 才允许拿去发请求。</summary>
internal enum AccountSecretState
{
    /// <summary>没配置。</summary>
    Missing,
    /// <summary>已解密，可用。</summary>
    Ready,
    /// <summary>是保护串但解不开（换过 Windows 用户 / 机器 / DPAPI 不可用）。</summary>
    Unreadable,
    /// <summary>仍是明文：按纪律拒绝用于请求，要求用户重新填写。</summary>
    PlaintextRejected
}

/// <summary>一次凭据解析的结果；<see cref="Error"/> 里绝不含凭据内容。</summary>
internal sealed class AccountSecret
{
    public string Plain = "";
    public AccountSecretState State;
    public string Error = "";
    public bool Usable => State == AccountSecretState.Ready;
}

/// <summary>明文迁移报告；只记录字段名与数量，不含任何凭据内容。</summary>
internal sealed class SecretMigrationReport
{
    public int Protected;
    public int Failed;
    public List<string> FailedFields = new();
    public string Summary = "";
}

/// <summary>
/// 账号卡凭据的唯一出入口：
///  · 写入前 <see cref="ProtectPlain"/>（DPAPI，SecretStore 前缀以实际实现为准）；
///  · 读取时 <see cref="ResolveSecret"/> 解密，明文 / 解不开一律不可用；
///  · <see cref="Migrate"/> 在 InitializeCard 里把旧明文迁移成保护串，失败则清空字段并留可见记录。
/// 日志与错误信息只出现字段名，绝不打印凭据本身。
/// </summary>
internal static class AccountSecrets
{
    internal const string CredField = "Cred";
    internal const string SaltField = "Salt";
    internal const string KuroTokenField = "KuroToken";
    internal const string MiCookieField = "MiCookie";

    static readonly string[] FieldOrder = { CredField, SaltField, KuroTokenField, MiCookieField };

    /// <summary>仅自检注入“加密失败”路径；生产路径永远为 false。</summary>
    internal static bool SimulateFailureForTest;

    public static bool IsProtected(string value) => SecretStore.IsProtected((value ?? "").Trim());

    /// <summary>
    /// 明文 → 保护串。已是保护串时原样返回（幂等，不会二次加密）。
    /// 加密失败返回空串：调用方必须据此拒绝保存，绝不能退回明文。
    /// </summary>
    public static string ProtectPlain(string plain)
    {
        plain = (plain ?? "").Trim();
        if (plain.Length == 0) return "";
        if (SecretStore.IsProtected(plain)) return plain;
        if (SimulateFailureForTest) return "";
        return SecretStore.TryProtect(plain, out string stored) ? stored : "";
    }

    /// <summary>统一解析入口：provider 只拿 <see cref="AccountSecret.Plain"/>，且必须 <see cref="AccountSecret.Usable"/>。</summary>
    public static AccountSecret ResolveSecret(string stored, string label)
    {
        string value = (stored ?? "").Trim();
        if (value.Length == 0)
            return new AccountSecret { State = AccountSecretState.Missing, Error = "未配置" + label };

        if (!SecretStore.IsProtected(value))
            return new AccountSecret
            {
                State = AccountSecretState.PlaintextRejected,
                Error = label + "未加密，已拒绝发送；请在设置里重新填写"
            };

        if (SimulateFailureForTest)
            return new AccountSecret { State = AccountSecretState.Unreadable, Error = "凭据不可读，请重新填写" + label };

        return SecretStore.TryUnprotect(value, out string plain) && plain.Length > 0
            ? new AccountSecret { Plain = plain, State = AccountSecretState.Ready }
            : new AccountSecret { State = AccountSecretState.Unreadable, Error = "凭据不可读，请重新填写" + label };
    }

    /// <summary>
    /// 旧明文迁移：四个敏感字段逐个检查，未保护且非空的当场加密写回；
    /// 加密失败则清空该字段（不写明文）、记日志并把字段名留在 SecretError 里让卡片可见。
    /// 幂等：已保护字段不动，重复调用没有副作用，也不会重复记日志。
    /// </summary>
    public static SecretMigrationReport Migrate(AccountExtras extras)
    {
        var report = new SecretMigrationReport();
        if (extras is null) return report;

        var failures = new HashSet<string>(SplitNames(extras.SecretError), StringComparer.Ordinal);
        MigrateField(CredField, () => extras.Cred, value => extras.Cred = value, report, failures);
        MigrateField(SaltField, () => extras.Salt, value => extras.Salt = value, report, failures);
        MigrateField(KuroTokenField, () => extras.KuroToken, value => extras.KuroToken = value, report, failures);
        MigrateField(MiCookieField, () => extras.MiCookie, value => extras.MiCookie = value, report, failures);

        extras.SecretError = JoinNames(failures);
        if (report.Failed > 0)
        {
            report.Summary = "账号卡凭据加密失败：" + string.Join("、", report.FailedFields)
                             + " 已清空（不会写明文，也不会用于请求），请在设置里重新填写";
            Log.Error(report.Summary);
        }
        else if (report.Protected > 0)
        {
            report.Summary = "账号卡凭据已加密：" + report.Protected + " 项";
            Log.Info(report.Summary);
        }
        return report;
    }

    /// <summary>设置页里每个凭据框下方那行状态；同样只描述状态，不回显内容。</summary>
    public static string SaveStateHint(string stored, string label)
    {
        string value = (stored ?? "").Trim();
        if (value.Length == 0) return "未设置" + label;
        if (!SecretStore.IsProtected(value)) return label + "仍是明文（未完成迁移），请重新填写以加密保存";
        if (SimulateFailureForTest) return label + "不可读，请重新填写";
        return SecretStore.TryUnprotect(value, out string plain) && plain.Length > 0
            ? label + "已用 Windows DPAPI 加密保存，不回显；输入新值并离开输入框才会更换"
            : label + "不可读（换过 Windows 用户 / 机器？），请重新填写";
    }

    /// <summary>用户成功保存某个凭据后，把它从「上次加密失败」名单里移除。</summary>
    public static void ClearFailure(AccountExtras extras, string field)
    {
        if (extras is null) return;
        var failures = new HashSet<string>(SplitNames(extras.SecretError), StringComparer.Ordinal);
        if (!failures.Remove(field)) return;
        extras.SecretError = JoinNames(failures);
    }

    static void MigrateField(
        string field, Func<string> get, Action<string> set, SecretMigrationReport report, HashSet<string> failures)
    {
        string current = (get() ?? "").Trim();
        if (current.Length == 0) return;

        if (SecretStore.IsProtected(current))
        {
            set(current);
            failures.Remove(field);
            return;
        }

        string stored = SimulateFailureForTest ? "" : (SecretStore.TryProtect(current, out string tmp) ? tmp : "");
        if (stored.Length > 0)
        {
            set(stored);
            report.Protected++;
            failures.Remove(field);
            return;
        }

        // 加密失败：清空明文（绝不落盘），字段名留给卡片状态行。
        set("");
        report.Failed++;
        report.FailedFields.Add(field);
        failures.Add(field);
    }

    static string[] SplitNames(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static string JoinNames(HashSet<string> names)
    {
        var ordered = new List<string>();
        foreach (string field in FieldOrder)
            if (names.Contains(field)) ordered.Add(field);
        return string.Join(",", ordered);
    }
}
