using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;

namespace AiUsageWidget;

/// <summary>單一已釘選 widget 的追蹤狀態。</summary>
internal class ActiveWidget
{
    public required string Id { get; init; }
    public required string DefinitionId { get; init; }
    public bool IsActive { get; set; }
}

/// <summary>三個 AI 工具 widget 的共同 provider。釘選/可見時即時抓取用量並推送 Adaptive Card。</summary>
internal class WidgetProvider : IWidgetProvider
{
    private static readonly Dictionary<string, ActiveWidget> Running = new();
    private static readonly object Lock = new();
    private static readonly ManualResetEvent EmptyEvent = new(false);

    public static ManualResetEvent GetEmptyWidgetListEvent() => EmptyEvent;

    public WidgetProvider()
    {
        // 啟動時恢復既有 widget（重開機 / COM 重新啟動）
        try
        {
            foreach (var info in WidgetManager.GetDefault().GetWidgetInfos())
            {
                var ctx = info.WidgetContext;
                lock (Lock)
                {
                    Running[ctx.Id] = new ActiveWidget { Id = ctx.Id, DefinitionId = ctx.DefinitionId };
                }
            }
        }
        catch { /* 啟動列舉失敗不致命 */ }
    }

    private static string ToolName(string definitionId) => definitionId switch
    {
        "Codex_Usage" => "Codex",
        "Claude_Usage" => "Claude",
        "Agy_Usage" => "Agy",
        _ => "AI"
    };

    private static int MaxMetrics(string definitionId, WidgetSize size) => definitionId switch
    {
        "Agy_Usage" => size == WidgetSize.Large ? 12 : 4,
        _ => 2, // Codex / Claude 永遠是 5h + 1w/7d
    };

    public void CreateWidget(WidgetContext widgetContext)
    {
        var w = new ActiveWidget { Id = widgetContext.Id, DefinitionId = widgetContext.DefinitionId };
        lock (Lock) { Running[w.Id] = w; }
        PushLoading(w);
        _ = RefreshAsync(w.Id, widgetContext.Size);
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        lock (Lock)
        {
            Running.Remove(widgetId);
            if (Running.Count == 0) EmptyEvent.Set();
        }
    }

    public void Activate(WidgetContext widgetContext)
    {
        // 變可見時即時更新（達成「開啟即更新」）
        lock (Lock)
        {
            if (Running.TryGetValue(widgetContext.Id, out var w)) w.IsActive = true;
        }
        _ = RefreshAsync(widgetContext.Id, widgetContext.Size);
    }

    public void Deactivate(string widgetId)
    {
        lock (Lock)
        {
            if (Running.TryGetValue(widgetId, out var w)) w.IsActive = false;
        }
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs args)
    {
        // 尺寸變更：依新尺寸重畫
        _ = RefreshAsync(args.WidgetContext.Id, args.WidgetContext.Size);
    }

    public void OnActionInvoked(WidgetActionInvokedArgs args)
    {
        if (args.Verb == "refresh")
        {
            PushLoading(LookupOrNew(args.WidgetContext));
            _ = RefreshAsync(args.WidgetContext.Id, args.WidgetContext.Size);
        }
    }

    private ActiveWidget LookupOrNew(WidgetContext ctx)
    {
        lock (Lock)
        {
            if (Running.TryGetValue(ctx.Id, out var w)) return w;
            var nw = new ActiveWidget { Id = ctx.Id, DefinitionId = ctx.DefinitionId };
            Running[ctx.Id] = nw;
            return nw;
        }
    }

    private static void PushLoading(ActiveWidget w)
    {
        try
        {
            var opts = new WidgetUpdateRequestOptions(w.Id)
            {
                Template = CardBuilder.Loading(ToolName(w.DefinitionId)),
                Data = "{}",
            };
            WidgetManager.GetDefault().UpdateWidget(opts);
        }
        catch { }
    }

    private async Task RefreshAsync(string widgetId, WidgetSize size)
    {
        ActiveWidget? w;
        lock (Lock) { Running.TryGetValue(widgetId, out w); }
        if (w is null) return;

        try
        {
            var res = await UsageClient.FetchAsync(w.DefinitionId);
            var template = CardBuilder.Build(ToolName(w.DefinitionId), res, MaxMetrics(w.DefinitionId, size));
            var opts = new WidgetUpdateRequestOptions(widgetId)
            {
                Template = template,
                Data = "{}",
            };
            WidgetManager.GetDefault().UpdateWidget(opts);
        }
        catch { /* 更新失敗略過，下次 Activate 會重試 */ }
    }
}
