using PortfolioOrderApp.Models;

namespace PortfolioOrderApp.Infrastructure
{
    // MALA PRACTICA ORIGINAL: clase estatica que dependia de HttpContext.Current.Server.MapPath, escribia
    // con File.AppendAllText sin control de concurrencia y fallaba si App_Data no existia.
    // SOLUCION: servicio inyectable (IComplianceAuditLogger), ruta desde IWebHostEnvironment,
    // directorio creado en el constructor y escritura serializada con lock.
    public class ComplianceAuditLogger : IComplianceAuditLogger
    {
        private static readonly object _lock = new();
        private readonly string _logPath;

        public ComplianceAuditLogger(IWebHostEnvironment env)
        {
            var dir = Path.Combine(env.ContentRootPath, "App_Data");
            Directory.CreateDirectory(dir);
            _logPath = Path.Combine(dir, "compliance_audit.log");
        }

        public void LogOrderConfirmation(string ticker, OrderSide side, int quantity)
        {
            var line = $"{DateTime.UtcNow:o} - Orden confirmada: {side} {ticker} x{quantity}{Environment.NewLine}";
            lock (_lock) { File.AppendAllText(_logPath, line); }
        }
    }
}
