using System.Diagnostics;

namespace PortfolioOrderApp.Infrastructure
{
    // Reemplaza al IHttpModule ComplianceTraceModule (BeginRequest/EndRequest) de .NET Framework.
    public class ComplianceTraceMiddleware(RequestDelegate next, ILogger<ComplianceTraceMiddleware> logger)
    {
        private readonly RequestDelegate _next = next;
        private readonly ILogger<ComplianceTraceMiddleware> _logger = logger;

        public async Task InvokeAsync(HttpContext context)
        {
            var sw = Stopwatch.StartNew();
            // MALA PRACTICA ORIGINAL: la medicion usaba Trace.WriteLine (sin destino util en produccion) y,
            // si la request fallaba con excepcion, podia no registrarse el tiempo.
            // SOLUCION: ILogger estructurado y try/finally para medir siempre, incluso con errores.
            try { await _next(context); }
            finally
            {
                sw.Stop();
                _logger.LogInformation("{Path} tomo {Elapsed} ms (HTTP {Status})",
                    context.Request.Path, sw.ElapsedMilliseconds, context.Response.StatusCode);
            }
        }
    }
}
