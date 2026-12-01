using Microsoft.AspNetCore.Http;
using PortfolioOrderApp.Models;
using PortfolioOrderApp.Services;
using PortfolioOrderApp.Tests.Fakes;

namespace PortfolioOrderApp.Tests
{
    public class OrderTicketServiceTests
    {
        private static readonly List<Instrument> Catalog =
        [
            new Instrument { Id = 1, Ticker = "AAPL", Name = "Apple Inc.", AssetType = "Accion", Price = 100m },
            new Instrument { Id = 2, Ticker = "TLT", Name = "Bond ETF", AssetType = "ETF", Price = 50.5m }
        ];

        // Crea el servicio con una sesion y un logger falsos (sin servidor ni HTTP real).
        private static OrderTicketService CreateService(FakeSession session, FakeAuditLogger audit)
        {
            var context = new DefaultHttpContext { Session = session };
            var accessor = new HttpContextAccessor { HttpContext = context };
            return new OrderTicketService(accessor, audit);
        }

        private static OrderLine Line(int instrumentId, OrderSide side, int quantity, string ticker = "X")
            => new() { InstrumentId = instrumentId, Side = side, Quantity = quantity, Ticker = ticker };

        [Fact]
        public void GetDraft_SinLineas_DevuelveListaVacia()
        {
            var service = CreateService(new FakeSession(), new FakeAuditLogger());

            Assert.Empty(service.GetDraft());
        }

        [Fact]
        public void AddLine_PersisteEnSesion_YSeRecuperaConOtraInstancia()
        {
            // Verifica el viaje completo por JSON: el servicio es Scoped, asi que cada request
            // crea una instancia nueva y el borrador debe sobrevivir solo gracias a la sesion.
            var session = new FakeSession();
            CreateService(session, new FakeAuditLogger()).AddLine(Line(1, OrderSide.Compra, 3, "AAPL"));

            var draft = CreateService(session, new FakeAuditLogger()).GetDraft();

            var line = Assert.Single(draft);
            Assert.Equal(1, line.InstrumentId);
            Assert.Equal("AAPL", line.Ticker);
            Assert.Equal(3, line.Quantity);
        }

        [Fact]
        public void AddLine_VariasVeces_AcumulaLasLineas()
        {
            var service = CreateService(new FakeSession(), new FakeAuditLogger());

            service.AddLine(Line(1, OrderSide.Compra, 1));
            service.AddLine(Line(2, OrderSide.Venta, 2));

            Assert.Equal(2, service.GetDraft().Count);
        }

        [Fact]
        public void AddLine_ConservaElLadoVenta_TrasSerializar()
        {
            // OrderSide es un enum: se comprueba que no se pierde en la ida y vuelta a JSON.
            var service = CreateService(new FakeSession(), new FakeAuditLogger());

            service.AddLine(Line(1, OrderSide.Venta, 5));

            Assert.Equal(OrderSide.Venta, service.GetDraft()[0].Side);
        }

        [Fact]
        public void GetDraft_DistintasSesiones_NoSeMezclan()
        {
            var sessionA = new FakeSession();
            var sessionB = new FakeSession();

            CreateService(sessionA, new FakeAuditLogger()).AddLine(Line(1, OrderSide.Compra, 1));

            Assert.Empty(CreateService(sessionB, new FakeAuditLogger()).GetDraft());
        }

        [Fact]
        public void GetEstimatedTotal_SumaCantidadPorPrecio()
        {
            var service = CreateService(new FakeSession(), new FakeAuditLogger());
            service.AddLine(Line(1, OrderSide.Compra, 2)); // 2 x 100   = 200
            service.AddLine(Line(2, OrderSide.Compra, 4)); // 4 x 50.5  = 202

            Assert.Equal(402m, service.GetEstimatedTotal(Catalog));
        }

        [Fact]
        public void GetEstimatedTotal_InstrumentoInexistente_AportaCero()
        {
            var service = CreateService(new FakeSession(), new FakeAuditLogger());
            service.AddLine(Line(999, OrderSide.Compra, 10));
            service.AddLine(Line(1, OrderSide.Compra, 1));

            Assert.Equal(100m, service.GetEstimatedTotal(Catalog));
        }

        [Fact]
        public void GetEstimatedTotal_SinLineas_EsCero()
        {
            var service = CreateService(new FakeSession(), new FakeAuditLogger());

            Assert.Equal(0m, service.GetEstimatedTotal(Catalog));
        }

        [Fact]
        public void ConfirmTicket_LimpiaElBorrador()
        {
            var service = CreateService(new FakeSession(), new FakeAuditLogger());
            service.AddLine(Line(1, OrderSide.Compra, 1));

            service.ConfirmTicket(Catalog);

            Assert.Empty(service.GetDraft());
        }

        [Fact]
        public void ConfirmTicket_RegistraUnaAuditoriaPorCadaLinea()
        {
            var audit = new FakeAuditLogger();
            var service = CreateService(new FakeSession(), audit);
            service.AddLine(Line(1, OrderSide.Compra, 3));
            service.AddLine(Line(2, OrderSide.Venta, 7));

            service.ConfirmTicket(Catalog);

            Assert.Equal(2, audit.Entries.Count);
            Assert.Contains(("AAPL", OrderSide.Compra, 3), audit.Entries);
            Assert.Contains(("TLT", OrderSide.Venta, 7), audit.Entries);
        }

        [Fact]
        public void ConfirmTicket_InstrumentoInexistente_AuditaConTickerNA()
        {
            var audit = new FakeAuditLogger();
            var service = CreateService(new FakeSession(), audit);
            service.AddLine(Line(999, OrderSide.Compra, 1));

            service.ConfirmTicket(Catalog);

            Assert.Equal("N/A", Assert.Single(audit.Entries).Ticker);
        }

        [Fact]
        public void ConfirmTicket_OrdenVacia_NoGeneraAuditoria()
        {
            var audit = new FakeAuditLogger();
            var service = CreateService(new FakeSession(), audit);

            service.ConfirmTicket(Catalog);

            Assert.Empty(audit.Entries);
        }

        [Fact]
        public void ConfirmTicket_DosVeces_NoDuplicaAuditoria()
        {
            // Tras confirmar, el borrador queda vacio: una segunda confirmacion no repite registros.
            var audit = new FakeAuditLogger();
            var service = CreateService(new FakeSession(), audit);
            service.AddLine(Line(1, OrderSide.Compra, 1));

            service.ConfirmTicket(Catalog);
            service.ConfirmTicket(Catalog);

            Assert.Single(audit.Entries);
        }
    }
}
