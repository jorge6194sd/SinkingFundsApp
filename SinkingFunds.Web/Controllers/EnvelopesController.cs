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
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            decimal balance = _envelopeService.GetEnvelopeBalance(id, ownerUserId);
            return Ok(balance);
        }

        // POST /api/envelopes/
        [HttpPost]
        public IActionResult CreateEnvelope([FromBody] CreateRequest request)
        {
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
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
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            _envelopeService.DeleteEnvelope(id, ownerUserId);
            return NoContent();
        }

        // POST /api/envelopes/{id}/withdraw
        [HttpPost("{id}/withdraw")]
        public IActionResult Withdraw(Guid id, [FromBody] WithdrawRequest request)
        {
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            _envelopeService.WithdrawFromEnvelope(id, request.Description, request.Amount, DateTime.UtcNow, ownerUserId);
            return NoContent();
        }

        // POST api/envelopes/{id}/deposit
        [HttpPost("{id}/deposit")]
        public IActionResult Deposit(Guid id, [FromBody] DepositRequest request)
        {
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            _envelopeService.DepositToEnvelope(id, request.Description, request.Amount, DateTime.UtcNow, ownerUserId);
            return NoContent();
        }


        // PUT api/envelopes/{id}/target
        [HttpPut("{id}/target")]
        public IActionResult UpdateTarget(Guid id, [FromBody] UpdateTargetAmountRequest request)
        {
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            _envelopeService.UpdateTargetAmount(id, request.TargetAmount, ownerUserId);
            return NoContent();
        }

        // PUT api/envelopes/{id}/monthly-contribution
        [HttpPut("{id}/monthly-contribution")]
        public IActionResult UpdateRule(Guid id, [FromBody] UpdateMonthlyContributionRequest request)
        {
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            _envelopeService.SetMonthlyContribution(id, request.Amount, ownerUserId);
            return NoContent();
        }

        [HttpGet]
        public IActionResult GetAllEnvelopes()
        {
            string? ownerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(ownerUserId))
            {
                return Unauthorized();
            }

            var envelopeSummaries = _envelopeService.GetAllEnvelopeSummaries(ownerUserId);
            return Ok(envelopeSummaries);
        }
    }
}
