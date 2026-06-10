using AiUsageWidget;

foreach (var (id, fn) in new (string, Func<Task<UsageResult>>)[]
{
    ("Codex", UsageClient.FetchCodexAsync),
    ("Claude", UsageClient.FetchClaudeAsync),
    ("Agy", UsageClient.FetchAgyAsync),
})
{
    var r = await fn();
    Console.WriteLine($"== {id} == ok={r.Ok} err={r.Error} extra={r.Extra}");
    foreach (var m in r.Metrics.Take(6))
        Console.WriteLine($"   {m.Label}: 剩 {m.Remaining:0}%  reset={m.ResetAt}");
}
