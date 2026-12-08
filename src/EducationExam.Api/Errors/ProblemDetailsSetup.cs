namespace EducationExam.Api.Errors;

public static class ProblemDetailsSetup
{
    private static readonly Dictionary<int, string> TurkishTitles = new()
    {
        [400] = "Geçersiz istek.",
        [401] = "Bu işlem için oturum açmanız gerekiyor.",
        [403] = "Bu işlem için yetkiniz yok.",
        [404] = "Aradığınız kaynak bulunamadı.",
        [405] = "Bu işlem desteklenmiyor.",
        [409] = "İşlem mevcut verilerle çakışıyor.",
        [413] = "Gönderilen veri çok büyük.",
        [415] = "Desteklenmeyen içerik türü.",
        [429] = "Çok fazla istek gönderdiniz. Lütfen biraz bekleyip tekrar deneyin.",
        [500] = "Beklenmeyen bir hata oluştu."
    };

    /// <summary>All error responses are ProblemDetails with Turkish titles and the request correlation id.</summary>
    public static IServiceCollection AddTurkishProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
        {
            var pd = ctx.ProblemDetails;
            pd.Extensions["correlationId"] = ctx.HttpContext.TraceIdentifier;
            pd.Extensions.Remove("traceId");

            // Business errors already carry a Turkish title ("code" extension); framework errors get a default one.
            if (!pd.Extensions.ContainsKey("code") && pd.Status is { } status &&
                TurkishTitles.TryGetValue(status, out var title) && pd.Title != "Beklenmeyen bir hata oluştu.")
            {
                pd.Title = title;
                pd.Detail = null;
            }

            pd.Type = null;
        });
}
