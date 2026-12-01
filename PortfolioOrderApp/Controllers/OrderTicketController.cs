using Microsoft.AspNetCore.Mvc;
using PortfolioOrderApp.Models;
using PortfolioOrderApp.Services;

namespace PortfolioOrderApp.Controllers
{
    // MALA PRACTICA ORIGINAL: "new OrderTicketService()" y "new InstrumentCatalogService()" dentro del
    // controller (acoplamiento directo, sin posibilidad de reemplazar dependencias en pruebas).
    // SOLUCION: inyeccion de dependencias por constructor.
    public class OrderTicketController(OrderTicketService ticketService, InstrumentCatalogService catalogService) : Controller
    {
        private readonly OrderTicketService _ticketService = ticketService;
        private readonly InstrumentCatalogService _catalogService = catalogService;

        public IActionResult Index()
        {
            var draft = _ticketService.GetDraft();
            ViewBag.EstimatedTotal = _ticketService.GetEstimatedTotal(_catalogService.GetInstruments());
            return View(draft);
        }

        // MALA PRACTICA ORIGINAL: el ticker llegaba desde el formulario (campo oculto), asi que un
        // usuario podia alterarlo y registrar una linea con un ticker que no corresponde al instrumento.
        // Tampoco se validaba que la cantidad fuera positiva ni que el instrumento existiera.
        // SOLUCION: el cliente solo envia el id; el ticker se obtiene del catalogo del servidor
        // (fuente de verdad) y se valida la entrada antes de agregar la linea.
        [HttpPost]
        public IActionResult Add(int instrumentId, OrderSide side, int quantity)
        {
            var instrument = _catalogService.GetById(instrumentId);
            if (instrument == null)
            {
                return NotFound($"El instrumento {instrumentId} no existe.");
            }

            if (quantity <= 0)
            {
                return BadRequest("La cantidad debe ser mayor a cero.");
            }

            _ticketService.AddLine(new OrderLine
            {
                InstrumentId = instrument.Id,
                Side = side,
                Quantity = quantity,
                Ticker = instrument.Ticker
            });
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult Confirm()
        {
            var catalog = _catalogService.GetInstruments();

            // Se calcula ANTES de confirmar, porque confirmar vacia el borrador.
            var lines = _ticketService.GetDraft().Count;
            var total = _ticketService.GetEstimatedTotal(catalog);

            _ticketService.ConfirmTicket(catalog);

            // MEJORA DE USABILIDAD (fuera del alcance original): al confirmar, el borrador se vacia y la
            // pantalla quedaba en blanco sin avisar. TempData sobrevive al redirect y se lee una sola vez.
            TempData["ConfirmationMessage"] = lines > 0
                ? $"Orden confirmada: {lines} línea(s), total estimado {total:C}."
                : "No hay líneas en la orden para confirmar.";

            return RedirectToAction("Index");
        }
    }
}
