using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace AiUsageWidget;

/// <summary>單一用量窗口：Remaining 為剩餘百分比 (0-100)，ResetAt 為 Unix 秒 (0 表無)。</summary>
public record Metric(string Label, double Remaining, long ResetAt);

/// <summary>單一工具的查詢結果。</summary>
public class UsageResult
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string? Extra { get; set; }
    /// <summary>醒目警告列（例如 Agy 的「快取、非即時」提示）；有值時卡片會以警告色顯示。</summary>
    public string? Note { get; set; }
    public List<Metric> Metrics { get; set; } = new();
}

/// <summary>讀本機 token / 快取，查詢 Codex / Claude / Agy 的剩餘用量。邏輯對齊先前 Go 版。</summary>
public static class UsageClient
{
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>curl 回應：HTTP 狀態碼與 body。</summary>
    private record CurlResponse(int Status, string Body);

    private static string CurlPath =>
        Path.Combine(Environment.SystemDirectory, "curl.exe"); // C:\Windows\System32\curl.exe（Win10 1803+ 內建）

    /// <summary>
    /// 用內建 curl.exe 發 GET。改用 curl 是因為 chatgpt.com 的邊緣防護會以 TLS 指紋
    /// 擋掉 .NET HttpClient（回 403），但 curl 可正常通過。
    /// </summary>
    private static async Task<CurlResponse> CurlGetAsync(string url, IEnumerable<string> headers)
    {
        const string marker = "\n__HTTP_STATUS__";
        var psi = new ProcessStartInfo
        {
            FileName = CurlPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("-s");
        psi.ArgumentList.Add("--max-time");
        psi.ArgumentList.Add("15");
        psi.ArgumentList.Add("-w");
        psi.ArgumentList.Add(marker + "%{http_code}");
        foreach (var h in headers)
        {
            psi.ArgumentList.Add("-H");
            psi.ArgumentList.Add(h);
        }
        psi.ArgumentList.Add(url);

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("無法啟動 curl.exe");
        string outText = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();

        int idx = outText.LastIndexOf(marker, StringComparison.Ordinal);
        if (idx < 0) return new CurlResponse(0, outText);
        string body = outText[..idx];
        string codeStr = outText[(idx + marker.Length)..].Trim();
        int.TryParse(codeStr, out int code);
        return new CurlResponse(code, body);
    }

    private static JsonElement? ReadJson(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.Clone();
        }
        catch { return null; }
    }

    private static long ParseIso(string? s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        return DateTimeOffset.TryParse(s, out var dto) ? dto.ToUnixTimeSeconds() : 0;
    }

    // ---------- Codex ----------
    public static async Task<UsageResult> FetchCodexAsync()
    {
        var r = new UsageResult();
        var auth = ReadJson(Path.Combine(Home, ".codex", "auth.json"));
        if (auth is null || !auth.Value.TryGetProperty("tokens", out var tokens))
        {
            r.Error = "找不到 ~/.codex/auth.json（請先登入 codex）";
            return r;
        }
        var token = tokens.TryGetProperty("access_token", out var at) ? at.GetString() : null;
        var account = tokens.TryGetProperty("account_id", out var ac) ? ac.GetString() : "";
        if (string.IsNullOrEmpty(token)) { r.Error = "Codex 未登入（無 access_token）"; return r; }

        try
        {
            var resp = await CurlGetAsync("https://chatgpt.com/backend-api/codex/usage", new[]
            {
                "Authorization: Bearer " + token,
                "chatgpt-account-id: " + account,
                "User-Agent: ai-usage-widget",
            });
            if (resp.Status is 401 or 403) { r.Error = "Token 過期，請執行一次 codex 以續期"; return r; }
            if (resp.Status is < 200 or >= 300) { r.Error = $"查詢失敗：HTTP {resp.Status}"; return r; }
            using var doc = JsonDocument.Parse(resp.Body);
            var root = doc.RootElement;
            if (root.TryGetProperty("plan_type", out var pt) && pt.ValueKind == JsonValueKind.String)
                r.Extra = "方案 " + pt.GetString();
            var rl = root.GetProperty("rate_limit");
            r.Metrics.Add(WindowMetric(rl, "primary_window", "5h"));
            r.Metrics.Add(WindowMetric(rl, "secondary_window", "1w"));
            r.Ok = true;
        }
        catch (Exception e) { r.Error = "查詢失敗：" + e.Message; }
        return r;

        static Metric WindowMetric(JsonElement rl, string key, string label)
        {
            if (rl.TryGetProperty(key, out var w))
            {
                double used = w.TryGetProperty("used_percent", out var u) ? u.GetDouble() : 0;
                long reset = w.TryGetProperty("reset_at", out var ra) ? ra.GetInt64() : 0;
                return new Metric(label, 100 - used, reset);
            }
            return new Metric(label, 0, 0);
        }
    }

    // ---------- Claude ----------
    public static async Task<UsageResult> FetchClaudeAsync()
    {
        var r = new UsageResult();
        var creds = ReadJson(Path.Combine(Home, ".claude", ".credentials.json"));
        string? token = null;
        if (creds is not null && creds.Value.TryGetProperty("claudeAiOauth", out var oauth)
            && oauth.TryGetProperty("accessToken", out var at))
            token = at.GetString();
        if (string.IsNullOrEmpty(token)) { r.Error = "找不到或未登入 ~/.claude/.credentials.json"; return r; }

        try
        {
            var resp = await CurlGetAsync("https://api.anthropic.com/api/oauth/usage", new[]
            {
                "Authorization: Bearer " + token,
                "anthropic-beta: oauth-2025-04-20",
                "User-Agent: ai-usage-widget",
            });
            if (resp.Status is 401 or 403) { r.Error = "Token 過期，請開啟一次 Claude Code 以續期"; return r; }
            if (resp.Status is < 200 or >= 300) { r.Error = $"查詢失敗：HTTP {resp.Status}"; return r; }
            using var doc = JsonDocument.Parse(resp.Body);
            var root = doc.RootElement;
            r.Metrics.Add(WindowMetric(root, "five_hour", "5h"));
            r.Metrics.Add(WindowMetric(root, "seven_day", "7d"));
            r.Ok = true;
        }
        catch (Exception e) { r.Error = "查詢失敗：" + e.Message; }
        return r;

        static Metric WindowMetric(JsonElement root, string key, string label)
        {
            if (root.TryGetProperty(key, out var w) && w.ValueKind == JsonValueKind.Object)
            {
                double util = w.TryGetProperty("utilization", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDouble() : 0;
                string? reset = w.TryGetProperty("resets_at", out var ra) ? ra.GetString() : null;
                return new Metric(label, 100 - util, ParseIso(reset));
            }
            return new Metric(label, 0, 0);
        }
    }

    // ---------- Agy ----------
    public static Task<UsageResult> FetchAgyAsync()
    {
        var r = new UsageResult();
        var baseDir = Path.Combine(Home, ".antigravity_tools");
        var idx = ReadJson(Path.Combine(baseDir, "accounts.json"));
        if (idx is null) { r.Error = "找不到 Antigravity 帳號資料（~/.antigravity_tools）"; return Task.FromResult(r); }

        string? id = idx.Value.TryGetProperty("current_account_id", out var cid) ? cid.GetString() : null;
        if (string.IsNullOrEmpty(id) && idx.Value.TryGetProperty("accounts", out var accs)
            && accs.ValueKind == JsonValueKind.Array && accs.GetArrayLength() > 0)
            id = accs[0].TryGetProperty("id", out var aid) ? aid.GetString() : null;
        if (string.IsNullOrEmpty(id)) { r.Error = "Antigravity 無目前帳號"; return Task.FromResult(r); }

        var acc = ReadJson(Path.Combine(baseDir, "accounts", id + ".json"));
        if (acc is null || !acc.Value.TryGetProperty("quota", out var quota))
        {
            r.Error = "無法讀取 Antigravity quota 快取";
            return Task.FromResult(r);
        }

        string tier = quota.TryGetProperty("subscription_tier", out var t) ? (t.GetString() ?? "unknown") : "unknown";
        r.Extra = tier;

        // Agy 沒有乾淨的即時來源（model/quota 在 Google 私有 proto API 後面），
        // 這裡讀的是 antigravity 帳號管理器的本機快取。誠實標示快取日期、非即時。
        string cacheDate = "未知時間";
        if (quota.TryGetProperty("last_updated", out var lu) && lu.ValueKind == JsonValueKind.Number)
            cacheDate = DateTimeOffset.FromUnixTimeSeconds(lu.GetInt64()).LocalDateTime.ToString("yyyy/MM/dd");
        r.Note = $"⚠ 快取於 {cacheDate}，非即時用量";

        if (quota.TryGetProperty("models", out var models) && models.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in models.EnumerateArray())
            {
                string name = m.TryGetProperty("name", out var n) ? (n.GetString() ?? "?") : "?";
                double pct = m.TryGetProperty("percentage", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : 0;
                long reset = m.TryGetProperty("reset_time", out var rt) ? ParseIso(rt.GetString()) : 0;
                r.Metrics.Add(new Metric(name, pct, reset));
            }
        }
        // 剩餘最少（用最兇）的排前面
        r.Metrics = r.Metrics.OrderBy(x => x.Remaining).ToList();
        r.Ok = true;
        return Task.FromResult(r);
    }

    public static Task<UsageResult> FetchAsync(string definitionId) => definitionId switch
    {
        "Codex_Usage" => FetchCodexAsync(),
        "Claude_Usage" => FetchClaudeAsync(),
        "Agy_Usage" => FetchAgyAsync(),
        _ => Task.FromResult(new UsageResult { Error = "未知的 widget：" + definitionId })
    };
}
