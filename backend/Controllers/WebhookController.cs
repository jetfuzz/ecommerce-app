using backend.Data;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using Stripe;

namespace backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class WebhookController : ControllerBase
    {
        private readonly IConfiguration _config;
        private readonly IOrderService _orderService;

        public WebhookController(
            IConfiguration config,
            IOrderService orderService
        )
        {
            _config = config;
            _orderService = orderService;
        }

        [HttpPost]
        public async Task<IActionResult> HandleWebhook()
        {
            var json = await new StreamReader(HttpContext.Request.Body).ReadToEndAsync();
            var webhookSecret = _config["Stripe:WebhookSecret"];

            Event stripeEvent;
            try
            {
                stripeEvent = EventUtility.ConstructEvent(
                    json,
                    Request.Headers["Stripe-Signature"],
                    webhookSecret
                );
            }
            catch (StripeException)
            {
                return BadRequest();
            }

            switch (stripeEvent.Type)
            {
                case EventTypes.CheckoutSessionCompleted:
                    var session = stripeEvent.Data.Object as Stripe.Checkout.Session;
                    await _orderService.MarkOrderPaidAsync(session.Id);
                    break;

                case EventTypes.CheckoutSessionExpired:
                    var expiredSession = stripeEvent.Data.Object as Stripe.Checkout.Session;
                    await _orderService.CancelExpiredOrderAsync(expiredSession.Id);
                    break;

                default:
                    break;
            }

            return Ok();
        }
    }
}
