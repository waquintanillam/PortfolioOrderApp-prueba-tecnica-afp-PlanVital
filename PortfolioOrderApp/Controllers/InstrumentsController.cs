using Microsoft.AspNetCore.Mvc;
using PortfolioOrderApp.Services;

namespace PortfolioOrderApp.Controllers
{
    // MALA PRACTICA ORIGINAL: "new InstrumentCatalogService()" dentro del controller; cada controller
    // creaba su propia instancia, sin control del ciclo de vida ni posibilidad de reemplazarla en pruebas.
    // SOLUCION: inyeccion de dependencias por constructor (servicio Singleton registrado en Program.cs).
    public class InstrumentsController(InstrumentCatalogService catalogService) : Controller
    {
        private readonly InstrumentCatalogService _catalogService = catalogService;

        public IActionResult Index()
        {
            var instruments = _catalogService.GetInstruments();
            return View(instruments);
        }
    }
}
