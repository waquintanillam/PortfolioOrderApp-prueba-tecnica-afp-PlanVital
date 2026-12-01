using PortfolioOrderApp.Models;

namespace PortfolioOrderApp.Services
{
    // Registrar como Singleton: guarda el estado en memoria.
    public class DepositRequestService(IWebHostEnvironment env)
    {
        private const long MaxFileBytes = 5 * 1024 * 1024; // 5 MB segun el enunciado
        private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".pdf"];

        // MALA PRACTICA ORIGINAL: los comprobantes se guardaban en ~/Content/uploads, una carpeta
        // publica; cualquiera con la URL podia descargar documentos financieros.
        // SOLUCION: se guardan en App_Data, fuera de wwwroot, sin acceso directo por URL.
        private readonly string _uploadsPath = Path.Combine(env.ContentRootPath, "App_Data", "uploads", "deposits");
        // MALA PRACTICA ORIGINAL: _deposits y _nextId eran static y sin sincronizacion; dos requests
        // simultaneos podian generar el mismo Id (y sobrescribir el mismo archivo) o corromper la lista.
        // SOLUCION: estado de instancia (servicio Singleton) protegido con _lock.
        private readonly List<DepositRequest> _deposits = [];
        private readonly object _lock = new();
        private int _nextId = 1;

        public List<DepositRequest> GetAll()
        {
            lock (_lock)
            {
                return [.. _deposits.OrderByDescending(d => d.RequestedAtUtc)];
            }
        }

        public bool TryCreateDeposit(decimal amount, IFormFile receiptFile, out string error)
        {
            error = null;

            if (amount <= 0)
            {
                error = "El monto debe ser mayor a cero.";
                return false;
            }

            if (receiptFile == null || receiptFile.Length == 0)
            {
                error = "Debes adjuntar el comprobante de la transferencia.";
                return false;
            }

            // MALA PRACTICA ORIGINAL: no se validaba el tamano; el requisito pide maximo 5 MB y la
            // configuracion permitia 50 MB (maxRequestLength / maxAllowedContentLength).
            // SOLUCION: validacion explicita del tamano en el servicio.
            if (receiptFile.Length > MaxFileBytes)
            {
                error = "El comprobante no puede superar los 5 MB.";
                return false;
            }

            // MALA PRACTICA ORIGINAL: no se validaba el tipo de archivo y la extension se tomaba tal cual
            // del nombre enviado por el cliente (se podia subir cualquier archivo, p. ej. un .exe).
            // SOLUCION: lista blanca de extensiones (JPEG, PNG, PDF) + verificacion del contenido real.
            var extension = Path.GetExtension(receiptFile.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(extension))
            {
                error = "El comprobante debe ser JPEG, PNG o PDF.";
                return false;
            }

            if (!ContentMatchesExtension(receiptFile, extension))
            {
                error = "El contenido del archivo no corresponde a su extension.";
                return false;
            }

            int id;
            lock (_lock)
            {
                id = _nextId++;
            }

            // MALA PRACTICA ORIGINAL: el nombre del archivo se armaba con datos del cliente y un _nextId
            // no atomico, con riesgo de colisiones.
            // SOLUCION: nombre generado por el servidor con el Id unico; evita path traversal y colisiones.
            var fileName = $"deposit-{id}{extension}";

            Directory.CreateDirectory(_uploadsPath);
            using (var stream = new FileStream(Path.Combine(_uploadsPath, fileName), FileMode.Create))
            {
                receiptFile.CopyTo(stream);
            }

            lock (_lock)
            {
                _deposits.Add(new DepositRequest
                {
                    Id = id,
                    Amount = amount,
                    ReceiptFileName = fileName,
                    RequestedAtUtc = DateTime.UtcNow,
                    // MALA PRACTICA ORIGINAL: estado escrito como texto sin tilde ("validacion") y
                    // distinto al del requisito. SOLUCION: texto exacto del enunciado.
                    Status = "Pendiente de validación"
                });
            }

            return true;
        }

        // SOLUCION (ver validacion de tipo): se verifican los magic bytes de la cabecera, de modo que
        // un .exe renombrado a .pdf no pasa la validacion aunque la extension sea valida.
        private static bool ContentMatchesExtension(IFormFile file, string extension)
        {
            var header = new byte[8];
            int read;
            using (var stream = file.OpenReadStream())
            {
                read = stream.Read(header, 0, header.Length);
            }

            return extension switch
            {
                ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
                ".png" => read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E
                          && header[3] == 0x47 && header[4] == 0x0D && header[5] == 0x0A
                          && header[6] == 0x1A && header[7] == 0x0A,
                ".pdf" => read >= 4 && header[0] == 0x25 && header[1] == 0x50
                          && header[2] == 0x44 && header[3] == 0x46, // "%PDF"
                _ => false
            };
        }
    }
}
