using System;
using System.Text.Json.Nodes;

namespace AiUsageWidget;

/// <summary>把 UsageResult 轉成 Widgets 宿主可渲染的 Adaptive Card JSON。</summary>
public static class CardBuilder
{
    private const int BarCells = 8;

    private static string Bar(double remaining)
    {
        int filled = (int)Math.Round(Math.Clamp(remaining, 0, 100) / 100.0 * BarCells);
        return new string('█', filled) + new string('░', BarCells - filled);
    }

    // Adaptive Card 文字顏色：>40 綠、15-40 橙、<=15 紅
    private static string Color(double remaining) =>
        remaining <= 15 ? "attention" : remaining <= 40 ? "warning" : "good";

    private static string FmtReset(long ts)
    {
        if (ts == 0) return "";
        var diff = DateTimeOffset.FromUnixTimeSeconds(ts) - DateTimeOffset.UtcNow;
        if (diff.TotalSeconds <= 0) return "可重置";
        if (diff.TotalMinutes < 60) return $"重置 {(int)diff.TotalMinutes}m";
        if (diff.TotalHours < 24) return $"重置 {(int)diff.TotalHours}h{diff.Minutes}m";
        return $"重置 {(int)diff.TotalDays}d{diff.Hours}h";
    }

    private static JsonObject TextBlock(string text, string? size = null, string? weight = null,
        string? color = null, bool wrap = true, bool isSubtle = false, string? spacing = null)
    {
        var o = new JsonObject { ["type"] = "TextBlock", ["text"] = text, ["wrap"] = wrap };
        if (size != null) o["size"] = size;
        if (weight != null) o["weight"] = weight;
        if (color != null) o["color"] = color;
        if (isSubtle) o["isSubtle"] = true;
        if (spacing != null) o["spacing"] = spacing;
        return o;
    }

    /// <summary>建立 widget 卡片。maxMetrics 限制顯示的 metric 數（小尺寸用）。</summary>
    public static string Build(string toolName, UsageResult res, int maxMetrics)
    {
        var body = new JsonArray();

        // 標題列：名稱（左）+ 附註（右，同一行省高度）
        var headCols = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "Column", ["width"] = "auto", ["verticalContentAlignment"] = "Center",
                ["items"] = new JsonArray { TextBlock(toolName, size: "Medium", weight: "Bolder", wrap: false) }
            }
        };
        if (res.Ok && !string.IsNullOrEmpty(res.Extra))
        {
            headCols.Add(new JsonObject
            {
                ["type"] = "Column", ["width"] = "stretch", ["verticalContentAlignment"] = "Center",
                ["items"] = new JsonArray { TextBlock(res.Extra!, size: "Small", isSubtle: true, wrap: false) }
            });
        }
        body.Add(new JsonObject { ["type"] = "ColumnSet", ["columns"] = headCols });

        // 醒目警告列（例如 Agy 快取提示），用警告色，緊貼標題下方
        if (res.Ok && !string.IsNullOrEmpty(res.Note))
            body.Add(TextBlock(res.Note!, size: "Small", weight: "Bolder", color: "warning", spacing: "Small"));

        if (!res.Ok)
        {
            body.Add(TextBlock("⚠ " + (res.Error ?? "查詢失敗"), color: "attention", spacing: "Medium"));
        }
        else if (res.Metrics.Count == 0)
        {
            body.Add(TextBlock("無用量資料", isSubtle: true, spacing: "Medium"));
        }
        else
        {
            int shown = 0;
            foreach (var m in res.Metrics)
            {
                if (shown >= maxMetrics) break;
                shown++;
                double rem = Math.Clamp(m.Remaining, 0, 100);
                string reset = FmtReset(m.ResetAt);

                // 單行：標籤 | 進度條+倒數 | 剩 X%
                body.Add(new JsonObject
                {
                    ["type"] = "ColumnSet",
                    ["spacing"] = shown == 1 ? "Small" : "Small",
                    ["columns"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["type"] = "Column", ["width"] = "auto", ["verticalContentAlignment"] = "Center",
                            ["items"] = new JsonArray { TextBlock(m.Label, size: "Small", wrap: false) }
                        },
                        new JsonObject
                        {
                            ["type"] = "Column", ["width"] = "stretch", ["verticalContentAlignment"] = "Center",
                            ["items"] = new JsonArray { TextBlock(Bar(rem) + (reset.Length > 0 ? " " + reset : ""),
                                size: "Small", color: Color(rem), wrap: false) }
                        },
                        new JsonObject
                        {
                            ["type"] = "Column", ["width"] = "auto", ["verticalContentAlignment"] = "Center",
                            ["items"] = new JsonArray { TextBlock($"剩 {rem:0}%", size: "Small", weight: "Bolder", color: Color(rem), wrap: false) }
                        }
                    }
                });
            }
            int remaining = res.Metrics.Count - shown;
            if (remaining > 0)
                body.Add(TextBlock($"還有 {remaining} 個模型…", size: "Small", isSubtle: true, spacing: "Small"));
        }

        var card = new JsonObject
        {
            ["type"] = "AdaptiveCard",
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["version"] = "1.6",
            ["body"] = body,
            ["actions"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "Action.Execute",
                    ["title"] = "重新整理",
                    ["verb"] = "refresh"
                }
            }
        };
        return card.ToJsonString();
    }

    /// <summary>載入中的暫時卡片。</summary>
    public static string Loading(string toolName)
    {
        var card = new JsonObject
        {
            ["type"] = "AdaptiveCard",
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["version"] = "1.6",
            ["body"] = new JsonArray
            {
                TextBlock(toolName, size: "Medium", weight: "Bolder"),
                TextBlock("查詢中…", isSubtle: true, spacing: "Medium")
            }
        };
        return card.ToJsonString();
    }
}
