using EducationExam.Infrastructure.Files;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace EducationExam.Api.Files;

public static class UploadsStaticFiles
{
    /// <summary>
    /// Serves {app}/Uploads at /uploads. Only .webp is served (all uploads are converted), file names are random GUIDs,
    /// so responses are cached for a year (immutable). No directory browsing.
    /// </summary>
    public static IApplicationBuilder UseUploadsStaticFiles(this IApplicationBuilder app)
    {
        Directory.CreateDirectory(LocalFileStorage.UploadsRoot);

        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings.Clear();
        contentTypes.Mappings[".webp"] = "image/webp";

        return app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(LocalFileStorage.UploadsRoot),
            RequestPath = "/uploads",
            ContentTypeProvider = contentTypes,
            ServeUnknownFileTypes = false,
            OnPrepareResponse = ctx =>
            {
                var headers = ctx.Context.Response.Headers;
                headers.CacheControl = "public, max-age=31536000, immutable";
                headers.XContentTypeOptions = "nosniff";
                // Images are embedded by the web UI (another origin on the same site).
                headers["Cross-Origin-Resource-Policy"] = "same-site";
            }
        });
    }
}
