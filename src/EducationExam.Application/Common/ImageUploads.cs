using EducationExam.Application.Abstractions;

namespace EducationExam.Application.Common;

/// <summary>Shared rules for image uploads (question images, avatars).</summary>
public static class ImageUploads
{
    /// <summary>Public URL of a stored upload (served by the API at /uploads, proxied by the Web site).</summary>
    public static string? Url(string? relativePath) => relativePath is null ? null : $"/uploads/{relativePath}";

    public static Error Invalid(string message) =>
        Error.Validation(new Dictionary<string, string[]> { ["File"] = [message] });

    /// <summary>Reads the upload with a hard size cap (Content-Length can lie).</summary>
    public static async Task<Result<byte[]>> ReadAsync(Stream content, long length, int maxSizeKb, CancellationToken ct)
    {
        var maxBytes = maxSizeKb * 1024L;
        var tooLarge = Invalid($"Görsel en fazla {maxSizeKb / 1024.0:0.#} MB olabilir.");
        if (length <= 0)
            return Invalid("Dosya seçilmedi veya boş.");
        if (length > maxBytes)
            return tooLarge;

        using var buffer = new MemoryStream((int)Math.Min(length, maxBytes));
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > maxBytes)
                return tooLarge;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    public static Error ProcessError(ImageProcessError? error) =>
        Invalid(error == ImageProcessError.TooManyPixels
            ? "Görselin çözünürlüğü çok yüksek."
            : "Geçersiz görsel. Desteklenen biçimler: JPG, PNG, WEBP, GIF, BMP.");
}
