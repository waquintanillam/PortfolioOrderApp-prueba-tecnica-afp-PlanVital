using Microsoft.AspNetCore.Mvc;
using PortfolioOrderApp.Services;

namespace PortfolioOrderApp.Controllers
{
    // MALA PRACTICA ORIGINAL: el controller creaba su servicio con "new DepositRequestService()",
    // acoplandose a la implementacion y dificultando pruebas y control del ciclo de vida.
    // SOLUCION: inyeccion de dependencias por constructor (servicio registrado como Singleton).
    public class DepositsController(DepositRequestService depositService) : Controller
    {
        private readonly DepositRequestService _depositService = depositService;

        public IActionResult Index()
        {
            var deposits = _depositService.GetAll();
            return View(deposits);
        }

        // El limite es un poco mayor a 5 MB (archivo) para cubrir el resto del formulario;
        // el servicio es quien valida los 5 MB exactos y devuelve un mensaje amigable.
        [HttpPost]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public IActionResult Create(decimal amount, IFormFile receiptFile)
        {
            if (!_depositService.TryCreateDeposit(amount, receiptFile, out string error))
            {
                ModelState.AddModelError("receiptFile", error);
                return View("Index", _depositService.GetAll());
            }

            return RedirectToAction("Index");
        }
    }
}
