using Microsoft.Extensions.FileProviders;

namespace ReportsDashboard.Configuration;

/// <summary>Logos y archivos de marca blanca de la carpeta montada en <c>BRANDING_DIR</c>, publicados en <c>/branding</c>.</summary>
public static class BrandingFiles
{
    public static WebApplication UseBrandingFiles(this WebApplication app)
    {
        var folder = app.Configuration["BRANDING_DIR"] ?? "/branding";
        if (!Directory.Exists(folder)) return app;
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(folder),
            RequestPath = "/branding",
            OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
        });
        return app;
    }
}
