using System;

namespace MirrorpondHUD.Core;

/// <summary>AI 对话卡自己的设置（存在 CardSettings.Extras["chat"]）。</summary>
public sealed class ChatSettings
{
    /// <summary>设置页里「已经存了 Key」时输入框里的提示（不回显密钥本身）。</summary>
    public const string KeyPlaceholder = "已填写 API Key，重新输入以更换";

    /// <summary>接口根地址，例如 https://api.openai.com/v1（末尾的 / 会自动去掉）。</summary>
    public string BaseUrl = "https://api.openai.com/v1";

    /// <summary>模型名，显示在卡片第一行。</summary>
    public string Model = "";

    /// <summary>
    /// API Key 的落盘形式：<c>dpapi:&lt;base64&gt;</c>，用 Windows DPAPI（当前用户）加密，
    /// 只有同一台机器、同一个 Windows 用户能解开。空 = 没填（本地服务可以留空）。
    /// </summary>
    public string ApiKey = "";

    /// <summary>Single = 每次提问都不带历史；Context = 保留上下文连续对话（轮询）。</summary>
    public string Mode = "Single";

    /// <summary>系统提示词；空 = 不发送。</summary>
    public string SystemPrompt = "";

    /// <summary>请求超时（秒）。</summary>
    public int TimeoutSeconds = 60;

    // 旧的 Width / AnswerLines 字段已删除：宽度与答案区行数现在统一由 CLI 面板
    // （CliSettings.MaxWidth / MaxHeight）按所有卡片一致管理，这两个旧键从后端
    // 读进来后会因为「字段不存在」被 Bind 丢弃，没有消费者。

    public ChatSettings Clone() => new ChatSettings
    {
        BaseUrl = BaseUrl,
        Model = Model,
        ApiKey = ApiKey,
        Mode = Mode,
        SystemPrompt = SystemPrompt,
        TimeoutSeconds = TimeoutSeconds
    };

    string _plainKeyCache;
    string _plainKeySource;

    /// <summary>
    /// 明文 Key 只告警一次：<see cref="PlainApiKey"/> 每帧都会被 Configured 读到，不能刷日志（A5-06）。
    /// private 字段不进 Json 反射，只活在内存里。
    /// </summary>
    bool _plainKeyWarned;

    /// <summary>
    /// 最近一次归一化把明文 Key 加密失败、已经清空（A5-01）。private 字段不进 Json 反射，
    /// 所以只活在内存里：它只用于让卡片提示「已清除，请重填」，落盘后重新加载即消失。
    /// </summary>
    bool _apiKeyProtectFailed;

    /// <summary>解出来的明文 Key（只在内存里，不落盘）。</summary>
    public string PlainApiKey
    {
        get
        {
            if (_plainKeyCache is not null && string.Equals(_plainKeySource, ApiKey, StringComparison.Ordinal))
                return _plainKeyCache;

            string stored = ApiKey ?? "";
            string plain;
            if (stored.Length == 0) plain = "";
            else if (!SecretStore.IsProtected(stored))
            {
                // A5-06：明文 Key 以前被静默当成正常 Key 用，而账号卡（AccountSecrets.ResolveSecret）
                // 对同一情况是明确拒绝，两处口径不一致。这里保留可用性——明文本就是用户亲手填的那一串，
                // Normalize 会把它加密回去；但「没加密」这件事必须可见：日志一条，卡片与设置页另有提示。
                WarnPlaintextOnce();
                plain = stored;
            }
            else if (!SecretStore.TryUnprotect(stored, out plain)) plain = "";

            _plainKeySource = ApiKey;
            _plainKeyCache = plain;
            return plain;
        }
    }

    /// <summary>有可用的 Key（能解开、非空）。</summary>
    public bool HasApiKey => PlainApiKey.Length > 0;

    /// <summary>settings.json 里存了 Key，但在这台机器 / 这个用户下解不开。</summary>
    public bool ApiKeyUnreadable => !string.IsNullOrEmpty(ApiKey) && SecretStore.IsProtected(ApiKey)
                && PlainApiKey.Length == 0;

    /// <summary>
    /// 落盘的 Key 仍是明文（没有 <c>dpapi:</c> 前缀）：旧配置手改过，或别的写入路径漏了加密（A5-06）。
    /// 与账号卡 AccountSecrets.ResolveSecret 承认同一事实，只是处置不同——那边拒绝用于请求，
    /// 这边先保证能用、并让卡片与设置页明确显示「未加密存储」，Normalize 会就地加密。
    /// </summary>
    public bool ApiKeyPlaintext => !string.IsNullOrEmpty(ApiKey) && !SecretStore.IsProtected(ApiKey);

    /// <summary>Key 加密失败、明文已丢弃，需要用户重填（A5-01）。</summary>
    public bool ApiKeyProtectFailed => _apiKeyProtectFailed;

    /// <summary>填 / 换 Key：进内存前先加密，落盘就只有密文；加密失败时保留旧 Key。</summary>
    public void SetApiKey(string plain)
    {
        plain = (plain ?? "").Trim();
        if (plain.Length == 0)
        {
            ApiKey = "";
            _plainKeySource = null;
            _plainKeyCache = null;
            return;
        }

        if (!SecretStore.TryProtect(plain, out var stored))
        {
            Log.Error("API Key 加密失败，保留原 Key，新 Key 未保存");
            return;
        }

        ApiKey = stored;
        _plainKeySource = null;
        _plainKeyCache = null;
        _apiKeyProtectFailed = false;
    }

    /// <summary>明文 Key 的告警只发一次，避免每帧读 <see cref="PlainApiKey"/> 时刷日志（A5-06）。</summary>
    void WarnPlaintextOnce()
    {
        if (_plainKeyWarned) return;
        _plainKeyWarned = true;
        Log.Warn("API Key 以明文存在（没有 dpapi: 前缀），按可用处理；界面会提示「未加密存储」，重新填写即可加密保存");
    }

    /// <summary>忘记 Key（清空）。</summary>
    public void ClearApiKey()
    {
        ApiKey = "";
        _plainKeySource = null;
        _plainKeyCache = null;
        _apiKeyProtectFailed = false;
    }

    public void Normalize()
    {
        BaseUrl = (BaseUrl ?? "").Trim().TrimEnd('/');
        Model = (Model ?? "").Trim();

        ApiKey = (ApiKey ?? "").Trim();
        if (ApiKey.Length > 0 && !SecretStore.IsProtected(ApiKey))
        {
            if (SecretStore.TryProtect(ApiKey, out var stored))
            {
                // A5-06：旧配置里的明文 Key 在这里就地转成密文。这一步以前是静默的，
                // 用户永远不知道自己的 Key 曾以明文躺在 settings.json 里。
                Log.Warn("API Key 之前是明文落盘（未经 DPAPI 保护），已重新加密保存");
                ApiKey = stored;
                _apiKeyProtectFailed = false;
                _plainKeyWarned = true;   // 已加密，不再重复「未加密存储」告警
            }
            else
            {
                // A5-01：以前这里静默清空，用户只看到「未配置」，不知道 Key 被丢了。
                // 现在明文仍然必须丢弃（绝不落盘），但失败原因进日志、并给卡片一个可见标志。
                Log.Error($"API Key 加密失败，已清除明文 Key，请重填: {SecretStore.LastError}");
                ApiKey = "";
                _plainKeySource = null;
                _plainKeyCache = null;
                _apiKeyProtectFailed = true;
            }
        }

        Mode = NormalizeMode(Mode);
        SystemPrompt = SystemPrompt ?? "";
        TimeoutSeconds = (int)Settings.Clamp(TimeoutSeconds, 5, 300);
    }

    /// <summary>
    /// 对话模式：Single（单次） / Context（保留上下文连续对话）。
    /// 2.24.0 起只接受 Context；continuous / poll / polling 的历史别名已移除，
    /// 旧配置由 Schema 7 的 v6→v7 迁移一次性改写成 Context（见 SettingsLoader）。
    /// </summary>
    public static string NormalizeMode(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "context":
                return "Context";
            default:
                return "Single";
        }
    }
}
