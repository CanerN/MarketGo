using System.Globalization;
using Iyzipay.Model;
using Iyzipay.Request;
using Microsoft.Extensions.Options;
using IyziOptions = Iyzipay.Options;

namespace MarketGo.API.Services;

// ---------- Sağlayıcıdan bağımsız sözleşme ----------

public record BuyerInfo(long UserId, string FullName, string Email, string? Phone, string Ip);
public record AddressInfo(string ContactName, string City, string AddressText);
public record CheckoutInitRequest(string ConversationId, string BasketId, decimal Amount, string ItemName, string CallbackUrl,
    BuyerInfo Buyer, AddressInfo Address);
public record CheckoutInitResult(bool Success, string? Token, string? PageUrl, string? Error);

public enum CheckoutOutcome { Succeeded, Failed, Pending }
public record CheckoutResult(CheckoutOutcome Outcome, string? ProviderPaymentId, string? ProviderTransactionId, decimal? Price,
    decimal? PaidPrice, string? Currency, string? BasketId, string? CardLast4, string? CardAssociation, string? Error);

/// <param name="Uncertain">Çağrının sonucu bilinmiyor (zaman aşımı/ağ hatası). Otomatik tekrar denenmemeli.</param>
public record RefundResult(bool Success, string? Reference, string? Error, bool Uncertain = false);

/// <summary>
/// Ödeme kuruluşu. Kart bilgisi MarketGo'ya hiç gelmez: müşteri kuruluşun barındırdığı ödeme sayfasına yönlendirilir,
/// sonuç sunucudan sunucuya sorgulanarak doğrulanır.
/// </summary>
public interface IPaymentGateway
{
    string Name { get; }
    bool IsConfigured { get; }
    /// <summary>Sandbox/test ortamı: alınan ödemeler gerçek tahsilat değildir.</summary>
    bool IsTestMode { get; }
    Task<CheckoutInitResult> InitializeCheckoutAsync(CheckoutInitRequest req);
    Task<CheckoutResult> RetrieveCheckoutAsync(string token, string conversationId);
    Task<RefundResult> RefundAsync(string providerTransactionId, decimal amount, string conversationId, string ip);
}

// ---------- iyzico ----------

public class IyzicoOptions
{
    public string? ApiKey { get; set; }
    public string? SecretKey { get; set; }
    /// <summary>Test: https://sandbox-api.iyzipay.com · Canlı: https://api.iyzipay.com</summary>
    public string BaseUrl { get; set; } = "https://sandbox-api.iyzipay.com";
    /// <summary>iyzico alıcı için TCKN ister; uygulama TCKN toplamadığından iyzico'nun önerdiği yer tutucu gönderilir.</summary>
    public string IdentityNumberPlaceholder { get; set; } = "11111111111";
}

/// <summary>iyzico Ödeme Formu (Checkout Form) entegrasyonu. Resmî Iyzipay .NET SDK'sını kullanır.</summary>
public class IyzicoGateway(IOptions<IyzicoOptions> options, ILogger<IyzicoGateway> log) : IPaymentGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(30);
    private readonly IyzicoOptions o = options.Value;

    public string Name => "iyzico";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(o.ApiKey) && !string.IsNullOrWhiteSpace(o.SecretKey) && !string.IsNullOrWhiteSpace(o.BaseUrl);
    public bool IsTestMode => o.BaseUrl.Contains("sandbox", StringComparison.OrdinalIgnoreCase);

    private IyziOptions Opt => new() { ApiKey = o.ApiKey, SecretKey = o.SecretKey, BaseUrl = o.BaseUrl.TrimEnd('/') };
    private static string P(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static decimal? D(string? s) => decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    private static bool Ok(string? status) => string.Equals(status, "success", StringComparison.OrdinalIgnoreCase);

    public async Task<CheckoutInitResult> InitializeCheckoutAsync(CheckoutInitRequest req)
    {
        var (name, surname) = SplitName(req.Buyer.FullName);
        var address = new Address
        {
            ContactName = Trim(req.Address.ContactName, 100),
            City = Trim(req.Address.City, 50),
            Country = "Turkey",
            Description = Trim(req.Address.AddressText, 300)
        };
        var r = new CreateCheckoutFormInitializeRequest
        {
            Locale = Locale.TR.ToString(),
            ConversationId = req.ConversationId,
            Price = P(req.Amount),
            PaidPrice = P(req.Amount),
            Currency = Currency.TRY.ToString(),
            BasketId = req.BasketId,
            PaymentGroup = PaymentGroup.PRODUCT.ToString(),
            CallbackUrl = req.CallbackUrl,
            EnabledInstallments = [1],
            Buyer = new Buyer
            {
                Id = req.Buyer.UserId.ToString(CultureInfo.InvariantCulture),
                Name = name,
                Surname = surname,
                Email = req.Buyer.Email,
                GsmNumber = Gsm(req.Buyer.Phone),
                IdentityNumber = o.IdentityNumberPlaceholder,
                RegistrationAddress = address.Description,
                City = address.City,
                Country = "Turkey",
                Ip = req.Buyer.Ip
            },
            ShippingAddress = address,
            BillingAddress = address,
            // Tek kalem: toplam tutar = kalem toplamı (iyzico şartı) ve tam iade tek işlemle yapılır
            BasketItems =
            [
                new BasketItem
                {
                    Id = req.BasketId,
                    Name = Trim(req.ItemName, 100),
                    Category1 = "Market",
                    ItemType = BasketItemType.PHYSICAL.ToString(),
                    Price = P(req.Amount)
                }
            ]
        };

        var res = await CheckoutFormInitialize.Create(r, Opt).WaitAsync(CallTimeout);
        if (Ok(res.Status) && !string.IsNullOrEmpty(res.PaymentPageUrl) && !string.IsNullOrEmpty(res.Token))
            return new CheckoutInitResult(true, res.Token, res.PaymentPageUrl, null);
        log.LogWarning("iyzico ödeme formu başlatılamadı: {Code} {Message}", res.ErrorCode, res.ErrorMessage);
        // iyzico bazı (ör. ayrılmış/test uzantılı) e-posta adreslerini reddeder: müşteriye ne yapacağını söyle
        if (res.ErrorMessage?.Contains("email", StringComparison.OrdinalIgnoreCase) == true)
            return new CheckoutInitResult(false, null, null,
                "E-posta adresiniz ödeme kuruluşu tarafından kabul edilmedi. \"Profilim\" sayfasından e-posta adresinizi güncelleyip tekrar deneyin.");
        return new CheckoutInitResult(false, null, null, res.ErrorMessage ?? "Ödeme sayfası oluşturulamadı.");
    }

    public async Task<CheckoutResult> RetrieveCheckoutAsync(string token, string conversationId)
    {
        var res = await CheckoutForm.Retrieve(new RetrieveCheckoutFormRequest
        {
            Locale = Locale.TR.ToString(),
            ConversationId = conversationId,
            Token = token
        }, Opt).WaitAsync(CallTimeout);

        // Sorgunun kendisi başarısız (ör. geçici hata, tamamlanmamış/bilinmeyen token): sonuç BİLİNMİYOR.
        // "Başarısız" saymayız; aksi hâlde gerçekten çekilmiş bir ödeme kaybolabilir. Mutabakat tekrar sorgular.
        if (!Ok(res.Status))
            return new CheckoutResult(CheckoutOutcome.Pending, null, null, null, null, null, null, null, null,
                res.ErrorMessage ?? "Ödeme tamamlanmadı.");

        var paid = string.Equals(res.PaymentStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase);
        // fraudStatus: 1 onaylı, 0 incelemede, -1 reddedildi
        var outcome = !paid || res.FraudStatus == -1 ? CheckoutOutcome.Failed
            : res.FraudStatus == 0 ? CheckoutOutcome.Pending
            : CheckoutOutcome.Succeeded;
        return new CheckoutResult(outcome, res.PaymentId, res.PaymentItems?.FirstOrDefault()?.PaymentTransactionId,
            D(res.Price), D(res.PaidPrice), res.Currency, res.BasketId, res.LastFourDigits, res.CardAssociation,
            outcome == CheckoutOutcome.Failed ? res.ErrorMessage ?? "Ödeme onaylanmadı." : null);
    }

    public async Task<RefundResult> RefundAsync(string providerTransactionId, decimal amount, string conversationId, string ip)
    {
        Iyzipay.Model.Refund res;
        try
        {
            res = await Iyzipay.Model.Refund.Create(new CreateRefundRequest
            {
                Locale = Locale.TR.ToString(),
                ConversationId = conversationId,
                PaymentTransactionId = providerTransactionId,
                Price = P(amount),
                Currency = Currency.TRY.ToString(),
                Ip = ip
            }, Opt).WaitAsync(CallTimeout);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "iyzico iade çağrısı sonuçsuz kaldı");
            return new RefundResult(false, null, "Ödeme kuruluşuna ulaşılamadı veya yanıt alınamadı.", Uncertain: true);
        }
        if (Ok(res.Status)) return new RefundResult(true, res.PaymentTransactionId ?? res.PaymentId, null);
        log.LogWarning("iyzico iade reddetti: {Code} {Message}", res.ErrorCode, res.ErrorMessage);
        return new RefundResult(false, null, $"{res.ErrorCode} {res.ErrorMessage}".Trim());
    }

    private static (string, string) SplitName(string full)
    {
        var parts = (full ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return ("Müşteri", "MarketGo");
        if (parts.Length == 1) return (parts[0], parts[0]);
        return (string.Join(' ', parts[..^1]), parts[^1]);
    }

    /// <summary>iyzico +90XXXXXXXXXX biçimi bekler.</summary>
    private static string? Gsm(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var d = new string(phone.Where(char.IsDigit).ToArray());
        if (d.Length == 10 && d[0] == '5') return "+90" + d;
        if (d.Length == 11 && d[0] == '0') return "+9" + d;
        if (d.Length == 12 && d.StartsWith("90")) return "+" + d;
        return null;
    }

    private static string Trim(string? s, int max)
    {
        s = string.IsNullOrWhiteSpace(s) ? "-" : s.Trim();
        return s.Length <= max ? s : s[..max];
    }
}
