using EducationExam.Application.Abstractions;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace EducationExam.Infrastructure.Files;

public sealed class SkiaImageProcessor(ILogger<SkiaImageProcessor> logger) : IImageProcessor
{
    private const long MaxPixels = 40_000_000; // decompression-bomb guard (~40 MP)
    private const int WebpQuality = 80;

    private static readonly HashSet<SKEncodedImageFormat> AllowedFormats =
    [
        SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Png, SKEncodedImageFormat.Webp,
        SKEncodedImageFormat.Gif, SKEncodedImageFormat.Bmp
    ];

    /// <summary>Downsizes to maxWidth keeping the aspect ratio.</summary>
    public (ProcessedImage? Image, ImageProcessError? Error) Process(byte[] input, int maxWidth) =>
        Run(input, source =>
        {
            if (source.Width <= maxWidth)
                return null;
            var height = (int)Math.Round(source.Height * (maxWidth / (double)source.Width));
            return source.Resize(new SKImageInfo(maxWidth, Math.Max(1, height)), new SKSamplingOptions(SKCubicResampler.Mitchell));
        });

    /// <summary>Center-crops to a square, then scales to size x size (smaller images are not upscaled).</summary>
    public (ProcessedImage? Image, ImageProcessError? Error) ProcessSquare(byte[] input, int size) =>
        Run(input, source =>
        {
            var side = Math.Min(source.Width, source.Height);
            var target = Math.Min(side, size);
            var crop = SKRectI.Create((source.Width - side) / 2, (source.Height - side) / 2, side, side);
            var result = new SKBitmap(target, target);
            using var canvas = new SKCanvas(result);
            using var image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, crop, SKRect.Create(target, target), new SKSamplingOptions(SKCubicResampler.Mitchell), null);
            return result;
        });

    /// <summary>Validates and decodes (format from content), applies EXIF orientation, transforms, re-encodes as WebP
    /// (metadata is not carried over). transform returns a new bitmap or null to keep the source.</summary>
    private (ProcessedImage? Image, ImageProcessError? Error) Run(byte[] input, Func<SKBitmap, SKBitmap?> transform)
    {
        try
        {
            using var data = SKData.CreateCopy(input);
            using var codec = SKCodec.Create(data);
            if (codec is null || !AllowedFormats.Contains(codec.EncodedFormat))
                return (null, ImageProcessError.InvalidImage);

            if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
                return (null, ImageProcessError.TooManyPixels);

            using var decoded = SKBitmap.Decode(codec);
            if (decoded is null)
                return (null, ImageProcessError.InvalidImage);

            using var oriented = ApplyOrientation(decoded, codec.EncodedOrigin);
            var source = oriented ?? decoded;

            using var transformed = transform(source);
            var final = transformed ?? source;
            using var image = SKImage.FromBitmap(final);
            using var encoded = image.Encode(SKEncodedImageFormat.Webp, WebpQuality);
            if (encoded is null)
                return (null, ImageProcessError.InvalidImage);

            return (new ProcessedImage(encoded.ToArray(), final.Width, final.Height, ".webp"), null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Image could not be processed");
            return (null, ImageProcessError.InvalidImage);
        }
    }

    private static SKBitmap? ApplyOrientation(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
            return null;

        var rotate90 = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var result = rotate90 ? new SKBitmap(bitmap.Height, bitmap.Width) : new SKBitmap(bitmap.Width, bitmap.Height);
        using var canvas = new SKCanvas(result);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1, bitmap.Width / 2f, 0); break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180, bitmap.Width / 2f, bitmap.Height / 2f); break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1, 0, bitmap.Height / 2f); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(result.Width, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, result.Height); canvas.RotateDegrees(270); break;
            case SKEncodedOrigin.LeftTop: canvas.Translate(result.Width, 0); canvas.RotateDegrees(90); canvas.Scale(1, -1, 0, bitmap.Height / 2f); break;
            case SKEncodedOrigin.RightBottom: canvas.Translate(0, result.Height); canvas.RotateDegrees(270); canvas.Scale(1, -1, 0, bitmap.Height / 2f); break;
        }
        using var image = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        return result;
    }
}

public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _root;
    private readonly ILogger<LocalFileStorage> _logger;

    public LocalFileStorage(ILogger<LocalFileStorage> logger)
    {
        _logger = logger;
        _root = Path.GetFullPath(UploadsRoot);
        Directory.CreateDirectory(_root);
    }

    /// <summary>{app}/Uploads — next to the executable, as agreed.</summary>
    public static string UploadsRoot => Path.Combine(AppContext.BaseDirectory, "Uploads");

    public async Task<string> SaveAsync(string relativeDirectory, string fileName, byte[] data, CancellationToken ct)
    {
        var directory = Resolve(relativeDirectory);
        Directory.CreateDirectory(directory);

        var fullPath = Path.Combine(directory, Path.GetFileName(fileName));
        await File.WriteAllBytesAsync(fullPath, data, ct);

        return Path.GetRelativePath(_root, fullPath).Replace('\\', '/');
    }

    public void Delete(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return;

        try
        {
            var fullPath = Resolve(relativePath);
            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch (Exception ex)
        {
            // A leftover file must never break the business operation.
            _logger.LogWarning(ex, "File could not be deleted: {Path}", relativePath);
        }
    }

    /// <summary>Resolves under the uploads root and blocks path traversal ("..").</summary>
    private string Resolve(string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && full != _root)
            throw new InvalidOperationException("Path is outside the uploads folder.");
        return full;
    }
}
