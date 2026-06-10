using System;
using System.Runtime.InteropServices;
using System.Threading;
using AiUsageWidget;

internal class Program
{
    // 必須與 Package.appxmanifest 的 com:Class Id 及 CreateInstance ClassId 完全一致
    private static readonly Guid CLSID_Factory = Guid.Parse("51646776-672E-450A-BA8B-A8B12470D805");

    private const uint CLSCTX_LOCAL_SERVER = 0x4;
    private const uint REGCLS_MULTIPLEUSE = 0x1;

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rclsid,
        [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
        uint dwClsContext, uint flags, out uint lpdwRegister);

    [DllImport("ole32.dll")]
    private static extern int CoRevokeClassObject(uint dwRegister);

    [STAThread]
    private static void Main(string[] args)
    {
        // 診斷模式：直接跑抓取邏輯並印出 JSON（脫離封裝/COM 環境用）
        if (args.Length > 0 && args[0] == "--probe")
        {
            foreach (var id in new[] { "Codex_Usage", "Claude_Usage", "Agy_Usage" })
            {
                var res = UsageClient.FetchAsync(id).GetAwaiter().GetResult();
                Console.WriteLine($"== {id} == ok={res.Ok} err={res.Error} extra={res.Extra}");
                foreach (var m in res.Metrics)
                    Console.WriteLine($"   {m.Label}: 剩 {m.Remaining:0}%  reset={m.ResetAt}");
            }
            return;
        }

        // 宿主以 -RegisterProcessAsComServer 啟動本 exe（封裝 COM 啟動約定）
        CoRegisterClassObject(CLSID_Factory, new WidgetProviderFactory<WidgetProvider>(),
            CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE, out uint cookie);

        // 維持進程存活，直到沒有任何 widget 被釘選
        using (var emptyEvent = WidgetProvider.GetEmptyWidgetListEvent())
        {
            emptyEvent.WaitOne();
        }

        CoRevokeClassObject(cookie);
    }
}
