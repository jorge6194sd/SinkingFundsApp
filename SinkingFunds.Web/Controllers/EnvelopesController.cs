using Microsoft.AspNetCore.Mvc;
using SinkingFunds.Web.Dtos;
using SinkingFunds.Application.Services;
using System.Security.Claims;

namespace SinkingFunds.Web.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EnvelopesController : ControllerBase
    {
        private readonly EnvelopeService _envelopeService;
        public EnvelopesController(EnvelopeService envelopeService)
        {
            _envelopeService = envelopeService;
        }
        
        // GET api/envelope/5
        [HttpGet("{id}/balance")]
        public IActionResult GetBalance(Guid id)
        {
            decimal balance = _envelopeService.GetEnvelopeBalance(id);
            return Ok(balance);
        }

        // POST /api/envelopes/
        [HttpPost]
        public IActionResult CreateEnvelope([FromBody] CreateRequest request)
        {
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if(User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            var envelope = _envelopeService.CreateEnvelope(request.Name, ownerUserId);

            return Ok(envelope.Id);
        }

        // DELETE /api/envelopes/{id}
        [HttpDelete("{id}")]
        public IActionResult DeleteEnvelope(Guid id)
        {
            _envelopeService.DeleteEnvelope(id);
            return NoContent();
        }

        // POST /api/envelopes/{id}/withdraw
        [HttpPost("{id}/withdraw")]
        public IActionResult Withdraw(Guid id, [FromBody] WithdrawRequest request)
        {
            _envelopeService.WithdrawFromEnvelope(id, request.Description, request.Amount, DateTime.UtcNow);
            return NoContent();
        }

        // POST api/envelopes/{id}/deposit
        [HttpPost("{id}/deposit")]
        public IActionResult Deposit(Guid id, [FromBody] DepositRequest request)
        {
            _envelopeService.DepositToEnvelope(id, request.Description, request.Amount, DateTime.UtcNow);
            return NoContent();
        }


        // PUT api/envelopes/{id}/target
        [HttpPut("{id}/target")]
        public IActionResult UpdateTarget(Guid id, [FromBody] UpdateTargetAmountRequest request)
        {
            _envelopeService.UpdateTargetAmount(id, request.TargetAmount);
            return NoContent();
        }

        // PUT api/envelopes/{id}/monthly-contribution
        [HttpPut("{id}/monthly-contribution")]
        public IActionResult UpdateRule(Guid id, [FromBody] UpdateMonthlyContributionRequest request)
        {
            _envelopeService.SetMonthlyContribution(id, request.Amount);
            return NoContent();
        }

        [HttpGet]
        public IActionResult GetAllEnvelopes()
        {
            var envelopeSummaries = _envelopeService.GetAllEnvelopeSummaries();
            return Ok(envelopeSummaries);
        }
    }
}
