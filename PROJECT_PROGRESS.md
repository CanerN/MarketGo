# Geliştirme Günlüğü

## Aşamalar (veritabanı migration'larına göre)

| Tarih | Migration | Kapsam |
|---|---|---|
| 17.11.2026 | `InitialCreate` | Kimlik (Identity + JWT/refresh token), market başvurusu ve onayı, kategoriler, ürün/stok, POS satış, sipariş durum makinesi |
| 17.11.2026 | `PerMarketCatalog` | Ortak katalog yerine her marketin kendi ürün kataloğu; barkod/isim benzersizliği market içinde |
| 17.11.2026 | `Accounting` | Cari hesaplar, cari hareketleri, alış faturaları, fatura düzenleme/iptal |
| 17.11.2026 | `OnlinePaymentAndDelivery` | iyzico online ödeme, ödeme denemeleri, iade outbox'ı, eve teslimat, kurye adımı, bildirimler |
| 17.11.2026 | `CustomerAddresses` | Kayıtlı adresler (en fazla 5), siparişe adres kopyası, teslimat bölgesi kontrolü |
| 17.11.2026 | `WorkingHoursFavoritesReviews` | Çalışma saatleri ve geçici kapanış, favoriler, yorum/puan ve moderasyon geçmişi |

## Doğrulama ve teslim hazırlığı (27.11.2026)

Uygulama yerelde uçtan uca test edildi (müşteri kaydı → market başvurusu → yönetici onayı → ürün/stok → eve teslimat ve kapıda ödeme → teslim → yorum; Gel-Al ve iyzico sandbox ödemesi → iptal → iade).

Bulunan ve düzeltilen hatalar:
- **İade takılması:** Ödenmiş sipariş iptal/red edildiğinde iade iyzico'da yapılıyor fakat sonucu kaydedilmiyor, iade "İşleniyor"da kalıyordu
  (aynı DbContext'te izlenen bayat kayıt). `PaymentService.ProcessRefundsAsync` her iadeden önce değişiklik izleyicisini temizliyor; sonuç yazılamazsa artık log bırakılıyor.
  Regresyon testi: `T6_Odenmis_siparis_iptalinde_iade_hemen_tamamlanir`.
- **Dashboard cirosu:** "Son 30 gün ciro" teslimat ücretini dışarıda bırakıyordu (bugünkü ciro ile tutarsız). Artık satış toplamından hesaplanıyor.
- **7 günlük ciro grafiği** çubukları çizilmiyordu: React 19 ile recharts için `react-is` sürümü `package.json` `overrides` ile React'e sabitlendi.
- **iyzico e-posta hatası:** ödeme kuruluşu e-posta adresini reddederse müşteriye ne yapacağını söyleyen Türkçe mesaj gösteriliyor.
- **Onay pencereleri:** tarayıcının `window.confirm` penceresi yerine uygulamanın kendi modal'ı (`ConfirmContext`) — 9 kullanım yeri.
- **Erişilebilirlik:** giriş/kayıt formlarında etiketler alanlara bağlandı (`htmlFor`/`id`); market başvurusunda konumun zorunlu olduğu belirtildi.

Eklenenler:
- Etkileşimli API dokümantasyonu (Scalar, `/scalar`) ve OpenAPI belgesine JWT Bearer şeması.
- Docker ile çalıştırma: `docker-compose.yml` (MySQL + API + nginx), `.env.example`.
- Belgeler: `docs/MIMARI.md`, `docs/VERITABANI.md` (ER diyagramı), `docs/API.md`, ekran görüntüleri.
- Entegrasyon testlerinde gerçek ödeme kuruluşu yerine sahte gateway.

## Sonraki adımlar (fikir)

- Özel gün/tatil takvimi, gün başına birden fazla çalışma aralığı
- SKT/FEFO arayüzü (parti altyapısı hazır)
- Kısmi iade, iyzico webhook
- Frontend testleri (ör. Vitest + Testing Library)
