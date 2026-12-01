using PortfolioOrderApp.Infrastructure;
using PortfolioOrderApp.Services;

var builder = WebApplication.CreateBuilder(args);

// MALA PRACTICA ORIGINAL: los POST no tenian proteccion CSRF (sin [ValidateAntiForgeryToken]).
// SOLUCION: validacion anti-CSRF global para todos los metodos no seguros (POST, etc.).
builder.Services.AddControllersWithViews(o =>
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddHttpContextAccessor();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromMinutes(30);
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
});

// MALA PRACTICA ORIGINAL: servicios instanciados con "new" y estado compartido en campos static.
// SOLUCION: registro en el contenedor de DI con lifetimes explicitos: Singleton para servicios que
// guardan estado en memoria y Scoped para el que depende de la sesion del request.
builder.Services.AddSingleton<InstrumentCatalogService>();
builder.Services.AddSingleton<DepositRequestService>();
builder.Services.AddSingleton<IComplianceAuditLogger, ComplianceAuditLogger>();
builder.Services.AddScoped<OrderTicketService>();

var app = builder.Build();

app.UseMiddleware<ComplianceTraceMiddleware>();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.MapControllerRoute("default", "{controller=Instruments}/{action=Index}/{id?}");

app.Run();