using PortfolioOrderApp.Infrastructure;
using PortfolioOrderApp.Models;

namespace PortfolioOrderApp.Tests.Fakes
{
    // Logger de auditoria falso: guarda las llamadas en memoria para poder verificarlas.
    // Esto solo es posible porque el logger paso de estatico a interfaz inyectable.
    public class FakeAuditLogger : IComplianceAuditLogger
    {
        public List<(string Ticker, OrderSide Side, int Quantity)> Entries { get; } = new();

        public void LogOrderConfirmation(string ticker, OrderSide side, int quantity)
            => Entries.Add((ticker, side, quantity));
    }
}
