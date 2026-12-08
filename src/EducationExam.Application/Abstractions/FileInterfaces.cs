namespace EducationExam.Application.Abstractions;

public sealed record ProcessedImage(byte[] Data, int Width, int Height, string Extension);

public enum ImageProcessError
{
    InvalidImage,
    TooManyPixels
}

public interface IImageProcessor
{
    /// <summary>Decodes (format detected from content, not extension), downsizes to <paramref name="maxWidth"/>,
    /// strips metadata and re-encodes as WebP. Returns null + error when the content is not a supported image.</summary>
    (ProcessedImage? Image, ImageProcessError? Error) Process(byte[] input, int maxWidth);

    /// <summary>Same checks as <see cref="Process"/>, but center-crops to a square of <paramref name="size"/> px (avatars).</summary>
    (ProcessedImage? Image, ImageProcessError? Error) ProcessSquare(byte[] input, int size);
}

/// <summary>Files under {app}/Uploads. Paths are relative with forward slashes (e.g. "Images/Questions/2026/12/x.webp").</summary>
public interface IFileStorage
{
    Task<string> SaveAsync(string relativeDirectory, string fileName, byte[] data, CancellationToken ct);
    void Delete(string? relativePath);
}
