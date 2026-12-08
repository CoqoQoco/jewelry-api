using jewelry.Model.Customer;
using jewelry.Model.Exceptions;
using jewelry.Model.Mold;
using Jewelry.Api.Extension;
using Jewelry.Service.Customer;
using Jewelry.Service.Stock;
using Kendo.DynamicLinqCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Net;

namespace Jewelry.Api.Controllers
{
    [Route("/[controller]")]
    [ApiController]
    [Authorize]
    public class CustomerController : ApiControllerBase
    {
        private readonly ILogger<MoldController> _logger;
        private readonly ICustomerService _service;

        public CustomerController(ILogger<MoldController> logger,
            ICustomerService service,
            IOptions<ApiBehaviorOptions> apiBehaviorOptions)
            : base(apiBehaviorOptions)
        {
            _logger = logger;
            _service = service;
        }

        [Route("Search")]
        [HttpPost]
        [ProducesResponseType((int)System.Net.HttpStatusCode.Accepted, Type = typeof(IQueryable<SearchCustomerResponse>))]
        [ProducesResponseType((int)System.Net.HttpStatusCode.OK, Type = typeof(DataSourceResult))]
        [ProducesResponseType((int)System.Net.HttpStatusCode.Unauthorized)]
        [RequirePermission("customer:view", "sale:view", "production:view")]
        public DataSourceResult Search([FromBody] SearchCustomerRequest request)
        {
            try
            {
                var report = _service.Search(request.Search);
                return report.ToDataSource(request);

            }
            catch (HandleException ex)
            {
                return new DataSourceResult() { Errors = BadRequest(new NotFoundResponse() { Message = ex.Message }), };
            }
        }

        [Route("SearchCustomer")]
        [HttpPost]
        [ProducesResponseType((int)System.Net.HttpStatusCode.Accepted, Type = typeof(IQueryable<SearchCustomerResponse>))]
        [ProducesResponseType((int)System.Net.HttpStatusCode.OK, Type = typeof(DataSourceResult))]
        [ProducesResponseType((int)System.Net.HttpStatusCode.Unauthorized)]
        [RequirePermission("customer:view", "sale:view", "production:view")]
        public DataSourceResult SearchCustomer([FromBody] SearchCustomerRequest request)
        {
            try
            {
                var report = _service.SearchCustomer(request.Search);
                return report.ToDataSource(request);

            }
            catch (HandleException ex)
            {
                return new DataSourceResult() { Errors = BadRequest(new NotFoundResponse() { Message = ex.Message }), };
            }
        }

        [Route("NextCode")]
        [HttpGet]
        [ProducesResponseType((int)HttpStatusCode.OK, Type = typeof(NextCustomerCodeResponse))]
        [ProducesResponseType((int)HttpStatusCode.Unauthorized)]
        [RequirePermission("customer:create", "sale:create")]
        public async Task<IActionResult> NextCode([FromQuery] string prefix)
        {
            try
            {
                var response = await _service.GetNextCode(prefix);
                return Ok(response);
            }
            catch (HandleException ex)
            {
                return BadRequest(new NotFoundResponse() { Message = ex.Message });
            }
        }

        [Route("CreateCustomer")]
        [HttpPost]
        [ProducesResponseType((int)HttpStatusCode.Accepted, Type = typeof(string))]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.Unauthorized)]
        [RequirePermission("customer:create", "sale:create")]
        public async Task<IActionResult> CreateCustomer([FromBody] CreateCustomerRequest request)
        {
            try
            {
                var response = await _service.CreateCustomer(request);
                return Ok(response);
            }
            catch (HandleException ex)
            {
                return BadRequest(new NotFoundResponse() { Message = ex.Message });
            }
        }

        [Route("UpdateCustomer")]
        [HttpPost]
        [ProducesResponseType((int)HttpStatusCode.Accepted, Type = typeof(string))]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.Unauthorized)]
        [RequirePermission("customer:edit", "sale:create")]
        public async Task<IActionResult> UpdateCustomer([FromBody] UpdateCustomerRequest request)
        {
            try
            {
                var response = await _service.UpdateCustomer(request);
                return Ok(response);
            }
            catch (HandleException ex)
            {
                return BadRequest(new NotFoundResponse() { Message = ex.Message });
            }
        }
    }
}
