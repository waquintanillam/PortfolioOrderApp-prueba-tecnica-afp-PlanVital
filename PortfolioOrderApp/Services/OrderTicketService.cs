using PortfolioOrderApp.Infrastructure;
using PortfolioOrderApp.Models;

namespace PortfolioOrderApp.Services
{
    public class OrderTicketService(IHttpContextAccessor accessor, IComplianceAuditLogger audit)
    {
        private const string SessionKey = "CurrentOrderTicket";
        // MALA PRACTICA ORIGINAL: lista estatica compartida entre requests sin ninguna sincronizacion
        // (List<T> no es thread-safe: dos confirmaciones simultaneas podian corromperla).
        // SOLUCION: todo acceso a _confirmedOrders se protege con _lock.
        private static readonly List<OrderLine> _confirmedOrders = [];
        private readonly IHttpContextAccessor _accessor = accessor;
        private readonly IComplianceAuditLogger _audit = audit;
        private ISession Session => _accessor.HttpContext.Session;
        private static readonly object _lock = new();

        public List<OrderLine> GetDraft()
        {
            var json = Session.GetString(SessionKey);
            // ISession solo guarda string/byte[]: el borrador se guarda como JSON.
            // Cada llamada devuelve una copia, por eso los cambios se persisten con Save().
            return string.IsNullOrEmpty(json)
                ? []
                : System.Text.Json.JsonSerializer.Deserialize<List<OrderLine>>(json) ?? [];
        }

        public void AddLine(OrderLine line)
        {
            var draft = GetDraft();
            draft.Add(line);
            Save(draft);
        }

        public decimal GetEstimatedTotal(IEnumerable<Instrument> catalog)
        {
            var draft = GetDraft();
            return draft.Sum(l =>
            {
                var instrument = catalog.FirstOrDefault(i => i.Id == l.InstrumentId);
                return instrument == null ? 0 : l.Quantity * instrument.Price;
            });
        }

        public void ConfirmTicket(IEnumerable<Instrument> catalog)
        {
            var draft = GetDraft();

            // MALA PRACTICA ORIGINAL: confirmar una orden vacia no hacia nada ni avisaba.
            // SOLUCION: se corta el flujo temprano y no se generan registros de auditoria vacios.
            if (draft.Count == 0)
            {
                return;
            }

            foreach (var line in draft)
            {
                lock (_lock)
                {
                    _confirmedOrders.Add(line);
                }

                var instrument = catalog.FirstOrDefault(i => i.Id == line.InstrumentId);
                // MALA PRACTICA ORIGINAL: logger estatico (ComplianceAuditLogger.LogOrderConfirmation)
                // acoplado a HttpContext.Current, imposible de reemplazar o probar en tests unitarios.
                // SOLUCION: se usa IComplianceAuditLogger inyectado por constructor (DI).
                _audit.LogOrderConfirmation(
                    instrument != null ? instrument.Ticker : "N/A",
                    line.Side,
                    line.Quantity);
            }

            Save([]);
        }

        private void Save(List<OrderLine> draft) =>
        Session.SetString(SessionKey, System.Text.Json.JsonSerializer.Serialize(draft));
    }
}
