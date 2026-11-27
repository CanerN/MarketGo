using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MarketGo.API.Common;

/// <summary>
/// OpenAPI belgesine başlık/açıklama ve JWT Bearer güvenlik şeması ekler.
/// Böylece API arayüzünde (/scalar) giriş yanıtındaki accessToken yapıştırılarak yetkili uçlar denenebilir.
/// </summary>
internal sealed class MarketGoOpenApiTransformer : IOpenApiDocumentTransformer
{
    public const string SchemeName = "Bearer";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info.Title = "MarketGo API";
        document.Info.Version = "v1";
        document.Info.Description =
            "Akıllı mahalle marketi yönetim ve online sipariş platformu.\n\n" +
            "Yetkili uçlar için: `POST /api/auth/login` yanıtındaki `accessToken` değerini Authentication bölümüne Bearer token olarak girin. " +
            "Roller: Admin (`/api/admin/*`), MarketOwner (`/api/panel/*`), Customer (`/api/shop/*` sipariş uçları, `/api/me/*`).";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Giriş (login) yanıtındaki accessToken (15 dk geçerli)."
        };
        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(SchemeName, document)] = [] });
        return Task.CompletedTask;
    }
}
