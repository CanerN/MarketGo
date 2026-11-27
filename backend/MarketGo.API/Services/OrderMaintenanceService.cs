namespace MarketGo.API.Services;

/// <summary>
/// Arka plan işleri (30 sn'de bir, her adım kendi scope'unda ve birbirinden bağımsız):
///  1) Market zamanında onaylamayan siparişleri iptal eder (ödenmişse iade başlar).
///  2) Online ödeme mutabakatı: dönüşü kaybolan ödemeleri sorgular, süresi dolan ödemesiz siparişleri iptal eder.
///  3) Bekleyen iadeleri ödeme kuruluşuna iletir.
///  4) Bildirim e-postalarını gönderir.
/// </summary>
public class OrderMaintenanceService(IServiceScopeFactory scopes, ILogger<OrderMaintenanceService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(15), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            await Step("Otomatik iptal", async sp =>
            {
                var n = await sp.GetRequiredService<OrderService>().AutoCancelExpiredAsync();
                if (n > 0) log.LogInformation("{Count} sipariş süre aşımıyla iptal edildi.", n);
            });
            await Step("Ödeme mutabakatı", sp => sp.GetRequiredService<PaymentService>().ReconcileAsync());
            await Step("İadeler", sp => sp.GetRequiredService<PaymentService>().ProcessRefundsAsync());
            await Step("Bildirim e-postaları", sp => sp.GetRequiredService<NotificationService>().SendPendingEmailsAsync());
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { break; }
        }
    }

    private async Task Step(string name, Func<IServiceProvider, Task> work)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await work(scope.ServiceProvider);
        }
        catch (Exception ex) { log.LogError(ex, "Arka plan adımı hatası: {Step}", name); }
    }
}
