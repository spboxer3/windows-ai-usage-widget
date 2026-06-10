using AiUsageWidget;

var agy = await UsageClient.FetchAgyAsync();
Console.WriteLine($"Agy ok={agy.Ok} extra={agy.Extra}");
Console.WriteLine($"Note = {agy.Note}");
Console.WriteLine("--- Agy card JSON (medium, 4 metrics) ---");
Console.WriteLine(CardBuilder.Build("Agy", agy, 4));
