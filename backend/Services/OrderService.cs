using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Services
{
    public class OrderService : IOrderService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICartService _cartService;

        public OrderService(ApplicationDbContext context, ICartService cartService)
        {
            _context = context;
            _cartService = cartService;
        }

        public async Task MarkOrderPaidAsync(string sessionId)
        {
            var order = await _context.Orders.FirstOrDefaultAsync(o =>
                o.StripeSessionId == sessionId
            );
            if (order != null && order.Status == OrderStatus.Pending)
            {
                order.Status = OrderStatus.Paid;
                await _cartService.ClearCartAsync(order.UserId);
                await _context.SaveChangesAsync();
            }
        }

        public async Task CancelExpiredOrderAsync(string sessionId)
        {
            var order = await _context
                .Orders.Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.StripeSessionId == sessionId);
            if (order != null && order.Status == OrderStatus.Pending)
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                int rowsAffected = await _context
                    .Orders.Where(o =>
                        o.StripeSessionId == sessionId && o.Status == OrderStatus.Pending
                    )
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));

                if (rowsAffected == 0)
                {
                    await transaction.RollbackAsync();
                    return;
                }

                foreach (var item in order.Items)
                {
                    await _context
                        .Products.Where(p => p.Id == item.ProductId)
                        .ExecuteUpdateAsync(s =>
                            s.SetProperty(p => p.Stock, p => p.Stock + item.Quantity)
                        );
                }

                await transaction.CommitAsync();
            }
        }
    }
}
