using backend.Data;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;

namespace backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class WebhookController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _config;
        private readonly ICartService _cartService;

        public WebhookController(
            ApplicationDbContext context,
            IConfiguration config,
            ICartService cartService
        )
        {
            _context = context;
            _config = config;
            _cartService = cartService;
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
                    var order = await _context.Orders.FirstOrDefaultAsync(o =>
                        o.StripeSessionId == session.Id
                    );

                    if (order != null && order.Status == OrderStatus.Pending)
                    {
                        order.Status = OrderStatus.Paid;
                        await _cartService.ClearCartAsync(order.UserId);
                        await _context.SaveChangesAsync();
                    }
                    break;

                case EventTypes.CheckoutSessionExpired:
                    var expiredSession = stripeEvent.Data.Object as Stripe.Checkout.Session;
                    var expiredOrder = await _context
                        .Orders.Include(o => o.Items)
                        .FirstOrDefaultAsync(o => o.StripeSessionId == expiredSession.Id);

                    if (expiredOrder != null && expiredOrder.Status == OrderStatus.Pending)
                    {
                        await using var transaction =
                            await _context.Database.BeginTransactionAsync();

                        int rows = await _context
                            .Orders.Where(o =>
                                o.Id == expiredOrder.Id && o.Status == OrderStatus.Pending
                            )
                            .ExecuteUpdateAsync(s =>
                                s.SetProperty(o => o.Status, o => OrderStatus.Cancelled)
                            );

                        if (rows == 0)
                        {
                            return Ok(); // Order was already processed, no further action needed
                        }

                        foreach (var item in expiredOrder.Items)
                        {
                            await _context
                                .Products.Where(p => p.Id == item.ProductId)
                                .ExecuteUpdateAsync(p =>
                                    p.SetProperty(
                                        prod => prod.Stock,
                                        prod => prod.Stock + item.Quantity
                                    )
                                );
                        }
                        await transaction.CommitAsync();
                    }
                    break;

                default:
                    break;
            }

            return Ok();
        }
    }
}
