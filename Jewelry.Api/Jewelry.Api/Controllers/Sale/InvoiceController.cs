using jewelry.Model.Exceptions;
using jewelry.Model.Master;
using Jewelry.Api.Extension;
using Jewelry.Data.Context;
using Jewelry.Service.Helper;
using Jewelry.Service.Sale.Invoice;
using Kendo.DynamicLinqCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Net;

namespace Jewelry.Api.Controllers.Sale
{
    [Route("/[controller]")]
    [ApiController]
    [Authorize]
    public class InvoiceController : ApiControllerBase
    {
        private readonly ILogger<InvoiceController> _logger;
        private readonly IInvoiceService _service;

        public InvoiceController(ILogger<InvoiceController> logger,
           IInvoiceService service,
           IOptions<ApiBehaviorOptions> apiBehaviorOptions)
           : base(apiBehaviorOptions)
        {
            _logger = logger;
            _service = service;
        }

        [HttpPost("Create")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> Create(jewelry.Model.Sale.Invoice.Create.Request request)
        {
            try
            {
                var result = await _service.Create(request);
                return Ok(new { invoiceNumber = result, message = "Invoice created successfully" });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error creating invoice");
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error creating invoice");
                return StatusCode((int)HttpStatusCode.InternalServerError, 
                    new { message = "An error occurred while creating invoice" });
            }
        }

        [HttpPost("CreateFromMaterialSale")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> CreateFromMaterialSale(jewelry.Model.Sale.Invoice.CreateFromMaterialSale.Request request)
        {
            try
            {
                var result = await _service.CreateFromMaterialSale(request);
                return Ok(new { invoiceNumber = result, message = "Invoice created successfully" });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error creating invoice from material sale");
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error creating invoice from material sale");
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while creating invoice" });
            }
        }

        [HttpPost("Get")]
        [RequirePermission("sale:view")]
        public async Task<IActionResult> Get(jewelry.Model.Sale.Invoice.Get.Request request)
        {
            try
            {
                var result = await _service.Get(request);
                return Ok(result);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error getting invoice: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error getting invoice: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError, 
                    new { message = "An error occurred while getting invoice" });
            }
        }

        [Route("List")]
        [HttpPost]
        [ProducesResponseType((int)HttpStatusCode.Accepted, Type = typeof(DataSourceResult))]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.Unauthorized)]
        [RequirePermission("sale:view")]
        public IActionResult List([FromBody] jewelry.Model.Sale.Invoice.List.Request request)
        {
            try
            {
                var query = _service.List(request);
                var response = query.ToDataSourceResult(request);
                return Ok(response);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error listing invoices");
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error listing invoices");
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while listing invoices" });
            }
        }

        [HttpPost("MoldSuggest")]
        [RequirePermission("sale:view")]
        public async Task<IActionResult> MoldSuggest(jewelry.Model.Sale.Invoice.MoldSuggest.Request request)
        {
            try
            {
                var result = await _service.MoldSuggest(request);
                return Ok(result);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error suggesting mold designs");
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error suggesting mold designs");
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while suggesting mold designs" });
            }
        }

        [HttpPost("SaleTeamSuggest")]
        [RequirePermission("sale:view")]
        public async Task<IActionResult> SaleTeamSuggest()
        {
            try
            {
                var result = await _service.SaleTeamSuggest();
                return Ok(result);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error suggesting sale team");
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error suggesting sale team");
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while suggesting sale team" });
            }
        }

        [HttpPost("Delete")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> Delete(jewelry.Model.Sale.Invoice.Delete.Request request)
        {
            try
            {
                var result = await _service.Delete(request);
                return Ok(new { message = result });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error deleting invoice: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error deleting invoice: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError, 
                    new { message = "An error occurred while deleting invoice" });
            }
        }

        [HttpPost("CancelWithSaleOrder")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> CancelWithSaleOrder(jewelry.Model.Sale.Invoice.CancelWithSaleOrder.Request request)
        {
            try
            {
                var result = await _service.CancelWithSaleOrder(request);
                return Ok(result);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error cancelling invoice with sale order: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error cancelling invoice with sale order: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while cancelling invoice with sale order" });
            }
        }

        [HttpPost("CancelAndUnconfirm")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> CancelAndUnconfirm(jewelry.Model.Sale.Invoice.CancelAndUnconfirm.Request request)
        {
            try
            {
                var result = await _service.CancelAndUnconfirm(request);
                return Ok(result);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error cancelling invoice and unconfirming stock: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error cancelling invoice and unconfirming stock: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while cancelling invoice and unconfirming stock" });
            }
        }

        [HttpGet("GenerateInvoiceNumber")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> GenerateInvoiceNumber()
        {
            try
            {
                var result = await _service.GenerateInvoiceNumber();
                return Ok(new { invoiceNumber = result });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating invoice number");
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while generating invoice number" });
            }
        }

        // Invoice Version Endpoints
        [HttpPost("Version/Upsert")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> UpsertVersion(jewelry.Model.Sale.InvoiceVersion.Upsert.Request request)
        {
            try
            {
                var result = await _service.UpsertVersion(request);
                return Ok(result);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error upserting invoice version for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error upserting invoice version for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while upserting invoice version" });
            }
        }

        [HttpPost("Version/Get")]
        [RequirePermission("sale:view")]
        public async Task<IActionResult> GetVersion(jewelry.Model.Sale.InvoiceVersion.Get.Request request)
        {
            try
            {
                var result = await _service.GetVersion(request);
                return Ok(result);
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error getting invoice version: {VersionNumber}", request.VersionNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error getting invoice version: {VersionNumber}", request.VersionNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while getting invoice version" });
            }
        }

        [HttpPost("Version/List")]
        [RequirePermission("sale:view")]
        public IActionResult ListVersions(jewelry.Model.Sale.InvoiceVersion.List.Request request)
        {
            try
            {
                var query = _service.ListVersions(request);
                var result = query.ToList();
                var total = result.Count;

                return Ok(new
                {
                    data = result,
                    total = total
                });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error listing invoice versions");
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error listing invoice versions");
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while listing invoice versions" });
            }
        }

        // Invoice Payment Endpoints
        [HttpPost("Payment/Create")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> CreatePayment([FromForm] jewelry.Model.Sale.InvoicePayment.Create.Request request)
        {
            try
            {
                var result = await _service.CreatePayment(request);
                return Ok(new { paymentRunning = result, message = "Payment record created successfully" });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error creating payment for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error creating payment for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while creating payment record" });
            }
        }

        [HttpPost("Payment/List")]
        [RequirePermission("sale:view")]
        public IActionResult GetPaymentList(jewelry.Model.Sale.InvoicePayment.List.Request request)
        {
            try
            {
                var query = _service.GetPaymentList(request);
                var result = query.ToList();
                var total = result.Count;

                return Ok(new
                {
                    data = result,
                    total = total
                });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error listing payments for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error listing payments");
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while listing payment records" });
            }
        }

        [HttpPost("Payment/Delete")]
        [RequirePermission("sale:create")]
        public async Task<IActionResult> DeletePayment(jewelry.Model.Sale.InvoicePayment.Delete.Request request)
        {
            try
            {
                var result = await _service.DeletePayment(request);
                return Ok(new { message = result });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error deleting payment: {PaymentRunning}", request.PaymentRunning);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error deleting payment: {PaymentRunning}", request.PaymentRunning);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while deleting payment record" });
            }
        }

        // Invoice Print Log Endpoints

        [Route("PrintLog/Create")]
        [HttpPost]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.BadRequest)]
        [ProducesResponseType((int)HttpStatusCode.Unauthorized)]
        [RequirePermission("sale:view")]
        public async Task<IActionResult> CreatePrintLog([FromBody] jewelry.Model.Sale.Invoice.PrintLog.Create.Request request)
        {
            try
            {
                var result = await _service.CreatePrintLog(request);
                return Ok(new { running = result });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error creating print log for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error creating print log for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while creating print log" });
            }
        }

        [Route("PrintLog/List")]
        [HttpPost]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.BadRequest)]
        [ProducesResponseType((int)HttpStatusCode.Unauthorized)]
        [RequirePermission("sale:view")]
        public IActionResult ListPrintLogs([FromBody] jewelry.Model.Sale.Invoice.PrintLog.List.Request request)
        {
            try
            {
                var query = _service.ListPrintLogs(request);
                var result = query.ToList();
                return Ok(new
                {
                    data = result,
                    total = result.Count
                });
            }
            catch (HandleException ex)
            {
                _logger.LogError(ex, "Error listing print logs for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error listing print logs for invoice: {InvoiceNumber}", request.InvoiceNumber);
                return StatusCode((int)HttpStatusCode.InternalServerError,
                    new { message = "An error occurred while listing print logs" });
            }
        }
    }
}