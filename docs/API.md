# API Uç Noktaları

Etkileşimli dokümantasyon (geliştirme ortamında): **http://localhost:5273/scalar** · OpenAPI belgesi: `/openapi/v1.json`

Yetkili uçları denemek için önce `POST /api/auth/login` ile giriş yapın, yanıttaki `accessToken` değerini Scalar'da
**Authentication → Bearer** alanına yapıştırın. Tüm hatalar RFC 7807 `ProblemDetails` biçiminde döner.

| Grup | Yetki | Uç noktalar |
|---|---|---|
| Kimlik | herkese açık (istek sınırlı) | `POST /api/auth/email-code/send`, `email-code/verify`, `register-customer`, `register-owner`, `login`, `refresh`, `logout` |
| Kimlik | giriş yapmış | `GET /api/auth/me`, `POST change-password`, `change-email/send-code`, `change-email/confirm` |
| Profil | giriş yapmış | `GET/PUT /api/me/profile`, `GET /api/me/notifications`, `POST /api/me/notifications/read-all`, `GET /api/geo/reverse` |
| Adresler | Customer | `GET/POST /api/me/addresses`, `PUT/DELETE /api/me/addresses/{id}`, `POST {id}/default`, `GET /api/shop/markets/{id}/delivery-check` |
| Mağaza | herkese açık | `GET /api/shop/markets`, `markets/{id}`, `markets/{id}/products`, `markets/{id}/working-hours`, `markets/{id}/reviews`, `categories`, `products/search`, `payment-config` |
| Sipariş | Customer | `POST /api/shop/orders`, `GET orders`, `GET orders/{id}`, `POST orders/{id}/pay`, `POST orders/{id}/cancel` |
| Etkileşim | Customer | `GET/POST /api/shop/favorites`, `DELETE favorites/{marketId}`, `POST orders/{id}/review`, `PUT/DELETE reviews/{id}` |
| Ödeme | iyzico | `POST /api/payments/iyzico/callback` (form-urlencoded, sonuç sunucudan doğrulanır) |
| Market paneli | MarketOwner | `GET /api/panel/market`, `PUT market/settings`, `PATCH market/accepting-orders`, `POST market/temporary-close`, `POST/DELETE market/image`, `GET/PUT working-hours`, `GET dashboard` |
| Ürün & stok | MarketOwner | `GET/POST /api/panel/products`, `GET/PUT products/{id}`, `POST/DELETE products/{id}/image`, `GET categories`, `POST stock/{id}/in`, `stock/{id}/out`, `stock/{id}/adjust`, `GET stock/movements` |
| Satış & sipariş | MarketOwner | `POST/GET /api/panel/sales` (POS), `GET orders`, `POST orders/{id}/approve`, `reject`, `preparing`, `ready`, `out-for-delivery`, `deliver`, `cancel`, `GET reviews` |
| Muhasebe | MarketOwner | `GET/POST /api/panel/cari`, `GET/PUT/DELETE cari/{id}`, `POST cari/{id}/movements`, `DELETE cari/{id}/movements/{mid}`, `POST purchases`, `GET invoices`, `GET/PUT/DELETE invoices/sale/{id}`, `GET/PUT/DELETE invoices/purchase/{id}` |
| Yönetim | Admin | `GET /api/admin/markets`, `POST markets/{id}/approve`, `reject`, `suspend`, `GET/POST categories`, `PATCH categories/{id}/toggle`, `GET refunds`, `POST refunds/{id}/retry`, `refunds/{id}/mark-manual` |
| Yorum moderasyonu | Admin | `GET /api/admin/reviews`, `GET moderation-rules`, `PATCH {id}/visibility`, `GET {id}/history` |
| Sağlık | herkese açık | `GET /api/health` (veritabanı bağlantısı) |
