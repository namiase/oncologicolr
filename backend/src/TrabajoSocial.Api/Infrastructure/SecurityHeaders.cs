namespace TrabajoSocial.Api.Infrastructure;

/// <summary>
/// Cabeceras de seguridad en todas las respuestas. Se agregan al enviar la respuesta (OnStarting),
/// así también quedan en las respuestas de error.
/// </summary>
internal static class SecurityHeaders
{
    // El API solo devuelve JSON e imágenes: no necesita ejecutar ni cargar nada.
    private const string ApiCsp = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>
    /// Las pantallas (el build del frontend que se sirve desde wwwroot en producción). Copia de la CSP de
    /// frontend/vite.config.ts más frame-ancestors: si cambia allá, cambiarla aquí.
    /// </summary>
    private const string AppCsp =
        "default-src 'self'; script-src 'self'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com; " +
        "img-src 'self' data: blob:; connect-src 'self'; frame-src 'self' blob:; object-src 'none'; " +
        "base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, bool isDevelopment)
        => app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var path = context.Request.Path;
                var headers = context.Response.Headers;

                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                headers["Cross-Origin-Resource-Policy"] = "same-site";

                var isApi = path.StartsWithSegments("/api");
                var isUpload = path.StartsWithSegments("/uploads");
                // La documentación interactiva (solo en desarrollo) necesita sus propios scripts.
                var isDocs = isDevelopment && (path.StartsWithSegments("/scalar") || path.StartsWithSegments("/openapi"));

                if (isApi || isUpload)
                {
                    headers.ContentSecurityPolicy = ApiCsp;
                }
                else if (!isDocs)
                {
                    headers.ContentSecurityPolicy = AppCsp;
                    // Los archivos de /assets llevan un hash en el nombre: no cambian nunca. Lo demás
                    // (index.html) se revisa en cada visita para que una versión nueva se vea enseguida.
                    headers.CacheControl = path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache";
                }

                // Respuestas con datos personales o tokens: nunca guardarlas en caché.
                if (isApi)
                {
                    headers.CacheControl = "no-store";
                    headers.Pragma = "no-cache";
                }

                return Task.CompletedTask;
            });

            await next();
        });
}
