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

        private static readonly Dictionary<OrderStatus, OrderStatus> AllowedTransitions = new()
        {
            [OrderStatus.Paid] = OrderStatus.Processing,
            [OrderStatus.Processing] = OrderStatus.Shipped,
            [OrderStatus.Shipped] = OrderStatus.Delivered,
        };

        public async Task MarkOrderPaidAsync(string sessionId)
        {
            var order = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.StripeSessionId == sessionId);

            if (order is null)
                return;

            await using var transaction = await _context.Database.BeginTransactionAsync();

            var rows = await _context
                .Orders.Where(o =>
                    o.StripeSessionId == sessionId && o.Status == OrderStatus.Pending
                )
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Paid));

            if (rows == 0)
            {
                await transaction.RollbackAsync();
                return;
            }

            await _cartService.ClearCartAsync(order.UserId);
            await transaction.CommitAsync();
        }

        public async Task CancelExpiredOrderAsync(string sessionId)
        {
            var order = await _context
                .Orders.Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.StripeSessionId == sessionId);
            if (order != null && order.Status == OrderStatus.Pending)
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                int rows = await _context
                    .Orders.Where(o =>
                        o.StripeSessionId == sessionId && o.Status == OrderStatus.Pending
                    )
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));

                if (rows == 0)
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

        public async Task<UpdateStatusResult> UpdateStatusAsync(int orderId, OrderStatus newStatus)
        {
            var order = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order is null)
                return UpdateStatusResult.NotFound;

            if (
                !AllowedTransitions.TryGetValue(order.Status, out var allowedStatus)
                || allowedStatus != newStatus
            )
                return UpdateStatusResult.InvalidTransition;

            var rows = await _context
                .Orders.Where(o => o.Id == orderId && o.Status == order.Status)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, newStatus));

            return rows == 0 ? UpdateStatusResult.Conflict : UpdateStatusResult.Updated;
        }
    }
}
