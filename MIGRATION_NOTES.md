# Notas de migración — PortfolioOrderApp (.NET Framework 4.7 → .NET 8)

## 1. Resumen

La aplicación se migró **en el mismo proyecto** (sin crear uno nuevo y copiar) de ASP.NET MVC 5 sobre
.NET Framework 4.7 a **ASP.NET Core 8 (MVC)**, conservando el comportamiento funcional:

1. Listar el catálogo de instrumentos.
2. Armar una orden en curso, persistida por sesión de usuario.
3. Confirmar la orden dejando un registro de auditoría en disco.
4. Solicitar un depósito con comprobante (JPEG, PNG o PDF, máx. 5 MB) en estado "Pendiente de validación".
5. Medir el tiempo de cada request (trazabilidad).

Cómo ejecutar:

```powershell
dotnet run --project PortfolioOrderApp
dotnet test
```

## 2. Decisiones de enfoque

### 2.1 Migración directa a net8.0 (sin saltos intermedios)
No se migró por versiones (Framework → Core 2/3 → 5 → 6 → 8). El único salto costoso es salir de
`System.Web` hacia .NET moderno: ahí cambian el modelo de aplicación, la sesión, el pipeline y la
configuración. Una vez en .NET moderno, subir de versión es cambiar `<TargetFramework>`. Las versiones
intermedias están fuera de soporte y no aportan un estado intermedio útil. Se hizo **un solo salto**.

### 2.2 Por qué MVC clásico sobre Core (y no Razor Pages ni Minimal API)
- La app original ya es MVC con controllers y vistas Razor: los controllers y las vistas se portan casi 1 a 1,
  lo que reduce el riesgo y mantiene el diff legible.
- Razor Pages o Minimal API implicarían reorganizar la app (páginas, handlers, rutas) sin aportar valor al
  objetivo de la prueba, que es la migración técnica y no el rediseño.
- Es también el camino más cercano a lo que ocurriría al migrar el sistema completo.

### 2.3 Migración in-place
El `.csproj` se reemplazó por formato SDK-style en el mismo archivo y se conservaron nombres, namespaces y
carpetas. La copia de seguridad original (generada por Visual Studio al abrir el proyecto) quedó en `Backup/`.

## 3. Cambios realizados y por qué

| Antes (.NET Framework) | Ahora (.NET 8) | Por qué |
|---|---|---|
| `.csproj` clásico con `packages.config` y referencias a `System.Web.*` | `.csproj` SDK-style `Microsoft.NET.Sdk.Web`, `net8.0` | `System.Web` no existe en .NET moderno; el SDK incluye ASP.NET Core y compila los `.cs` automáticamente |
| `Global.asax` + `Application_Start` + `RouteConfig` | `Program.cs` (DI, sesión, middleware, ruta por defecto) | El ciclo de vida de IIS/System.Web no existe en Core; todo se configura en el `Program.cs` |
| `Session_Start` que inicializaba la orden | Eliminado; `GetDraft()` devuelve una lista vacía si no hay datos | Core no tiene ese evento y no hace falta: el borrador se crea bajo demanda |
| `HttpContext.Current.Session` | `IHttpContextAccessor` + `ISession` | `HttpContext.Current` no existe en Core |
| Objetos guardados en sesión (`List<OrderLine>`) | Serialización JSON (`System.Text.Json`) | `ISession` solo guarda `string`/`byte[]` (ver 3.1) |
| `ComplianceTraceModule` (`IHttpModule`, `BeginRequest`/`EndRequest`, `Trace.WriteLine`) | `ComplianceTraceMiddleware` + `ILogger` | Los módulos HTTP no existen en Core; el middleware es el equivalente |
| `Server.MapPath("~/App_Data/...")` | `IWebHostEnvironment.ContentRootPath` | `MapPath` no existe en Core |
| `HttpPostedFileBase` / `SaveAs` | `IFormFile` / `CopyTo` | Tipos de System.Web no disponibles |
| `ActionResult` | `IActionResult` | Convención de Core |
| `Html.BeginForm`, `Html.ActionLink`, `Html.TextBox`, `Html.ValidationSummary` | Tag helpers (`asp-controller`, `asp-action`, `asp-validation-summary`) | Más legibles y generan el token anti-CSRF automáticamente en formularios POST |
| `Views/Web.config` | `Views/_ViewImports.cshtml` | Reemplaza namespaces y registro de helpers de Razor |
| `Web.config` (`appSettings`, `sessionState`, `modules`, límites, `trace`) | `appsettings.json` + `Program.cs` | Ver tabla de la sección 3.2 |
| `new Servicio()` en los controllers | Inyección de dependencias por constructor | Ver sección 5 |

### 3.1 La trampa principal: sesión y objetos mutables
En .NET Framework, `Session` guardaba la **referencia** a la lista; modificarla en memoria bastaba. En Core,
`ISession` solo guarda bytes, así que `GetDraft()` devuelve una **copia deserializada** en cada llamada. Por eso
`AddLine` y `ConfirmTicket` deben llamar explícitamente a `Save(...)`: olvidarlo no da error, simplemente la orden
"no se acumula". Hay tests que cubren este recorrido completo (ver sección 6).

Además, `OrderTicketService` es **Scoped**: cada request crea una instancia nueva, y el borrador solo sobrevive
gracias a la sesión.

### 3.2 `Web.config` → destino de cada sección

| Sección del `Web.config` | Destino |
|---|---|
| `appSettings` (`MaxOrderAmountUSD`, `DefaultCurrency`) | `appsettings.json` |
| `sessionState` InProc, 30 min | `AddSession` con `IdleTimeout` de 30 min (cookie `HttpOnly` y `IsEssential`) |
| `modules` (`ComplianceTraceModule`) | `app.UseMiddleware<ComplianceTraceMiddleware>()` |
| `maxRequestLength` / `maxAllowedContentLength` (50 MB) | Reemplazado por `[RequestSizeLimit]` en el endpoint de depósitos y validación de 5 MB en el servicio (ver 4.4) |
| `bindingRedirect`, `compilation debug`, `trace enabled`, `executionTimeout=3600` | Eliminados: no aplican en Core o eran malas prácticas (ver sección 4) |
| `connectionStrings` | Se conservó en `appsettings.json` sin uso (ver 7) |

### 3.3 Middleware de trazabilidad
`ComplianceTraceMiddleware` mide cada request con `Stopwatch` y registra con `ILogger`:
`{Path} tomo {Elapsed} ms (HTTP {Status})`. Se registra **primero** en el pipeline para medir toda la cadena, y usa
`try/finally` para medir también las requests que terminan en excepción.

### 3.4 Auditoría
`ComplianceAuditLogger` ya no es estático: implementa `IComplianceAuditLogger`, obtiene la ruta de
`IWebHostEnvironment` y escribe en `App_Data/compliance_audit.log`. El formato es una línea por línea de orden
(`{fecha UTC ISO-8601} - Orden confirmada: {lado} {ticker} x{cantidad}`), consultable como texto plano.

### 3.5 Mejora de usabilidad (fuera del alcance original): mensaje de confirmación con `TempData`
Al confirmar una orden, el borrador se vacía y se redirige a la pantalla "Orden en curso", que quedaba en blanco
(con "Total estimado: $0") sin avisar que la confirmación había funcionado. Esto era igual en la app original: la
confirmación sí quedaba registrada en el log de auditoría, pero el usuario no lo veía.

- `OrderTicketController.Confirm` calcula el número de líneas y el total estimado **antes** de confirmar (después
  el borrador ya está vacío) y guarda un mensaje en `TempData["ConfirmationMessage"]`. Si no había líneas, el
  mensaje lo indica.
- `Views/OrderTicket/Index.cshtml` muestra el mensaje si existe.
- Se usa `TempData` porque sobrevive exactamente a un redirect y se lee una sola vez: no queda en pantalla al
  recargar. Es el patrón Post/Redirect/Get habitual.

No altera el comportamiento funcional exigido por el enunciado; es solo retroalimentación visual.

## 4. Malas prácticas detectadas en el código original (y cómo se resolvieron)

Cada una está también comentada en el código con el formato `MALA PRACTICA ORIGINAL` / `SOLUCION`.

| # | Mala práctica original | Solución aplicada | Dónde |
|---|---|---|---|
| 1 | **Estado estático sin sincronización** (`_deposits`, `_nextId`, `_confirmedOrders`): `List<T>` no es thread-safe y dos requests simultáneos podían duplicar el Id o corromper la lista | Estado de instancia en servicios Singleton protegido con `lock`; el Id se asigna dentro del lock | `DepositRequestService`, `OrderTicketService` |
| 2 | **Sin validación del comprobante**: no se revisaba el tipo ni el tamaño, y la extensión se tomaba del nombre que enviaba el cliente | Lista blanca de extensiones (`.jpg`, `.jpeg`, `.png`, `.pdf`), tamaño máx. 5 MB y verificación de *magic bytes* (un `.exe` renombrado a `.pdf` se rechaza) | `DepositRequestService` |
| 3 | **Comprobantes en carpeta pública** (`~/Content/uploads`): cualquiera con la URL podía descargar documentos financieros | Se guardan en `App_Data/uploads/deposits`, fuera de `wwwroot` | `DepositRequestService` |
| 4 | **Límite de 50 MB en la configuración** frente al requisito de 5 MB | Validación explícita de 5 MB en el servicio y `[RequestSizeLimit]` algo mayor (6 MB) para cubrir el resto del formulario, de modo que el usuario reciba un mensaje claro y no un 413 | `DepositsController`, `DepositRequestService` |
| 5 | **Nombre de archivo con datos del cliente** y Id no atómico (riesgo de colisión y *path traversal*) | Nombre generado por el servidor: `deposit-{id}{ext}` | `DepositRequestService` |
| 6 | **Estado "Pendiente de validacion"** sin tilde, distinto al del requisito | Texto exacto: "Pendiente de validación" | `DepositRequestService` |
| 7 | **El ticker lo enviaba el cliente** (campo oculto): se podía alterar y registrar un ticker que no corresponde al instrumento. Tampoco se validaba cantidad ni existencia | El cliente envía solo el `instrumentId`; el ticker se obtiene del catálogo del servidor; se valida que el instrumento exista (404) y que la cantidad sea > 0 (400) | `OrderTicketController.Add`, vista de instrumentos |
| 8 | **Sin protección CSRF** en los POST | `AutoValidateAntiforgeryTokenAttribute` global + tag helpers que insertan el token | `Program.cs`, vistas |
| 9 | **`new Servicio()` dentro de los controllers** y logger estático | Inyección de dependencias con lifetimes explícitos | Controllers, `Program.cs` |
| 10 | **Auditoría frágil**: `File.AppendAllText` sin control de concurrencia y fallaba si `App_Data` no existía | `lock` para serializar la escritura y creación del directorio en el constructor | `ComplianceAuditLogger` |
| 11 | **Confirmar una orden vacía** no hacía nada ni avisaba | Se corta el flujo temprano y no se generan registros de auditoría vacíos | `OrderTicketService.ConfirmTicket` |
| 12 | **Trazabilidad con `Trace.WriteLine`** (sin destino útil en producción) y sin garantía de medir ante errores | `ILogger` estructurado y `try/finally` | `ComplianceTraceMiddleware` |
| 13 | **Configuración riesgosa en `Web.config`**: `debug="true"`, `trace enabled`, `executionTimeout=3600` | No se migraron | Sección 3.2 |

## 5. Inyección de dependencias

| Servicio | Lifetime | Motivo |
|---|---|---|
| `InstrumentCatalogService` | Singleton | Catálogo en memoria compartido |
| `DepositRequestService` | Singleton | Guarda los depósitos en memoria |
| `IComplianceAuditLogger` | Singleton | Sin estado por request; un único lock para el archivo |
| `OrderTicketService` | Scoped | Depende de la sesión del request actual |

Esto además hizo posible probar `OrderTicketService` sin servidor ni HTTP.

## 6. Pruebas unitarias

Proyecto `PortfolioOrderApp.Tests` con **xUnit** (el predeterminado de `dotnet new` y el más extendido en el
ecosistema .NET). No se usa librería de mocks: bastan dos fakes escritos a mano.

- `FakeSession`: `ISession` en memoria que, igual que la real, solo guarda `byte[]`, de modo que se ejercita la
  serialización JSON.
- `FakeAuditLogger`: registra las llamadas para verificarlas; solo es posible porque el logger pasó de estático
  a interfaz.

Casos cubiertos (13): borrador vacío al inicio; persistencia entre instancias del servicio; acumulación de líneas;
conservación del enum `Venta` tras el viaje por JSON; aislamiento entre sesiones; total estimado (suma, instrumento
inexistente, sin líneas); confirmar limpia el borrador; una auditoría por línea; ticker `N/A` si no existe el
instrumento; orden vacía sin auditoría; confirmar dos veces sin duplicar.

## 7. Qué quedó fuera o pendiente

- **Sin base de datos**: catálogo, órdenes confirmadas y depósitos siguen en memoria, como permite el enunciado.
  Por eso los datos se pierden al reiniciar la app. `_confirmedOrders` se escribe pero no se consulta.
- **`ConnectionStrings:PortfolioDb`** se mantiene en `appsettings.json` sin uso. Con una BD real no debería
  llevar credenciales ni servidor en el repositorio (usar *user secrets* o variables de entorno).
- **`Deposits:MaxFileBytes`** está en `appsettings.json`, pero el servicio usa una constante de 5 MB. Pendiente
  conectarlo con `IOptions` para tener una sola fuente de verdad.
- **`MaxOrderAmountUSD` y `DefaultCurrency`** se migraron pero ninguna lógica los usa (el enunciado excluye la
  lógica financiera).
- **Sesión `InMemory`**: igual que el `InProc` original, no sirve con varias instancias del servidor. Para escalar
  habría que usar una caché distribuida (por ejemplo Redis).
- **Cobertura de pruebas**: solo `OrderTicketService`. Faltan pruebas de `DepositRequestService` (validaciones de
  tamaño y tipo) y de los controllers.
- **Subida de archivos síncrona** (`CopyTo`): aceptable aquí, pero con volumen convendría `async`/`CopyToAsync`.
- **Los comprobantes no se pueden descargar**: se guardan fuera de `wwwroot` por seguridad; un flujo de validación
  real necesitaría un endpoint autenticado para consultarlos.
- **Verificación**: la solución compila sin errores y los 13 tests unitarios pasan. Además, el autor ejecutó la
  aplicación con `dotnet run` y comprobó manualmente el comportamiento en el navegador (catálogo, orden en curso
  por sesión, confirmación con registro en `App_Data/compliance_audit.log`, depósitos y tiempos por request en el
  log). Durante esa prueba se detectó que la pantalla quedaba en blanco al confirmar, lo que originó la mejora de
  la sección 3.5.

## 8. Uso de IA

Se utilizó un asistente de IA (Claude) como apoyo para planificar la migración, redactar parte del código y estas
notas. Tal como pide el enunciado, la conversación se comparte junto con la entrega. Las decisiones y la revisión
del resultado final son del autor.
