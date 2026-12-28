using backend.Models;
using backend.Services;
using backend.Tests.Helpers;
using Microsoft.EntityFrameworkCore;

namespace backend.Tests.Services
{
    public class OrderServiceTests : SqliteTestBase
    {
        private const int TestUserId = 1;
        private const string StripeSessionId = "session_id";
        private readonly OrderService _orderService;
        private readonly CartService _cartService;

        public OrderServiceTests()
        {
            _cartService = new CartService(_context);
            _orderService = new OrderService(_context, _cartService);
        }

        [Fact]
        public async Task CancelExpiredOrderAsync_PendingOrder_CancelsAndReturnsStock()
        {
            await SeedPendingOrderAsync();
            await _orderService.CancelExpiredOrderAsync(StripeSessionId);

            var order = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == TestUserId);
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);

            Assert.NotNull(product);
            Assert.NotNull(order);
            Assert.Equal(StripeSessionId, order.StripeSessionId);
            Assert.Equal(OrderStatus.Cancelled, order.Status);
            Assert.Equal(10, product.Stock);
        }

        [Fact]
        public async Task CancelExpiredOrderAsync_CalledTwice_RestocksOnce()
        {
            await SeedPendingOrderAsync();
            await _orderService.CancelExpiredOrderAsync(StripeSessionId);
            await _orderService.CancelExpiredOrderAsync(StripeSessionId);

            var order = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == TestUserId);
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);

            Assert.NotNull(product);
            Assert.NotNull(order);
            Assert.Equal(StripeSessionId, order.StripeSessionId);
            Assert.Equal(OrderStatus.Cancelled, order.Status);
            Assert.Equal(10, product.Stock);
        }

        [Fact]
        public async Task CancelExpiredOrderAsync_AlreadyPaidOrder_DoesNothing()
        {
            await SeedPendingOrderAsync();
            var order = await _context.Orders.FirstAsync(o => o.UserId == TestUserId);
            order.Status = OrderStatus.Paid;
            await _context.SaveChangesAsync();
            await _orderService.CancelExpiredOrderAsync(StripeSessionId);
            var updatedOrder = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == TestUserId);
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);
            Assert.NotNull(product);
            Assert.NotNull(updatedOrder);
            Assert.Equal(StripeSessionId, updatedOrder.StripeSessionId);
            Assert.Equal(OrderStatus.Paid, updatedOrder.Status);
            Assert.Equal(7, product.Stock);
        }

        [Fact]
        public async Task BothMethods_UnknownSessionId_DoNothing()
        {
            await SeedPendingOrderAsync();
            await _orderService.CancelExpiredOrderAsync("non_existent_session_id");
            await _orderService.MarkOrderPaidAsync("non_existent_session_id");
            var order = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == TestUserId);
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);
            Assert.NotNull(product);
            Assert.NotNull(order);
            Assert.Equal(StripeSessionId, order.StripeSessionId);
            Assert.Equal(OrderStatus.Pending, order.Status);
            Assert.Equal(7, product.Stock);
        }

        [Fact]
        public async Task MarkOrderPaidAsync_PendingOrder_MarksPaidAndClearsCart()
        {
            await SeedPendingOrderAsync();
            _context.CartItems.Add(
                new CartItem
                {
                    UserId = TestUserId,
                    ProductId = 1,
                    Quantity = 3,
                }
            );
            await _context.SaveChangesAsync();
            await _orderService.MarkOrderPaidAsync(StripeSessionId);

            var order = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == TestUserId);
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);

            Assert.NotNull(product);
            Assert.NotNull(order);
            Assert.Equal(StripeSessionId, order.StripeSessionId);
            Assert.Equal(OrderStatus.Paid, order.Status);
            Assert.Equal(7, product.Stock);
            Assert.Empty(
                await _context
                    .CartItems.AsNoTracking()
                    .Where(c => c.UserId == TestUserId)
                    .ToListAsync()
            );
        }

        [Theory]
        [InlineData(OrderStatus.Paid, OrderStatus.Processing)]
        [InlineData(OrderStatus.Processing, OrderStatus.Shipped)]
        [InlineData(OrderStatus.Shipped, OrderStatus.Delivered)]
        public async Task UpdateStatusAsync_ValidTransitions_Succeeds(
            OrderStatus initialStatus,
            OrderStatus newStatus
        )
        {
            await SeedPendingOrderAsync();
            var order = await _context.Orders.FirstAsync(o => o.UserId == TestUserId);
            order.Status = initialStatus;
            await _context.SaveChangesAsync();

            var result = await _orderService.UpdateStatusAsync(order.Id, newStatus);
            Assert.Equal(UpdateStatusResult.Updated, result);
            var updatedOrder = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == TestUserId);
            Assert.NotNull(updatedOrder);
            Assert.Equal(newStatus, updatedOrder.Status);
        }

        [Theory]
        [InlineData(OrderStatus.Paid, OrderStatus.Shipped)] // skipping ahead
        [InlineData(OrderStatus.Processing, OrderStatus.Paid)] // going back
        [InlineData(OrderStatus.Pending, OrderStatus.Paid)] // only webhook should mark paid
        [InlineData(OrderStatus.Cancelled, OrderStatus.Processing)] // revives a cancelled order
        public async Task UpdateStatusAsync_InvalidTransitions_Fails(
            OrderStatus initialStatus,
            OrderStatus newStatus
        )
        {
            await SeedPendingOrderAsync();
            var order = await _context.Orders.FirstAsync(o => o.UserId == TestUserId);
            order.Status = initialStatus;
            await _context.SaveChangesAsync();

            var result = await _orderService.UpdateStatusAsync(order.Id, newStatus);
            Assert.Equal(UpdateStatusResult.InvalidTransition, result);

            var updatedOrder = await _context
                .Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.UserId == TestUserId);
            Assert.NotNull(updatedOrder);
            Assert.Equal(initialStatus, updatedOrder.Status);
        }

        [Fact]
        public async Task UpdateStatusAsync_UnknownOrderId_ReturnsNotFound()
        {
            var result = await _orderService.UpdateStatusAsync(999, OrderStatus.Paid);
            Assert.Equal(UpdateStatusResult.NotFound, result);
        }

        private async Task SeedPendingOrderAsync()
        {
            _context.Categories.Add(new Category { Id = 1, Name = "Category" });
            _context.Products.Add(
                new Product
                {
                    Id = 1,
                    Title = "Product",
                    Price = 10m,
                    Description = "",
                    CategoryId = 1,
                    Stock = 7,
                }
            );
            _context.Users.Add(
                new User
                {
                    Id = TestUserId,
                    Email = "test@test.com",
                    Username = "testuser",
                    PasswordHash = "password",
                    Role = UserRole.User,
                }
            );
            _context.Orders.Add(
                new Order
                {
                    Id = 1,
                    UserId = TestUserId,
                    Status = OrderStatus.Pending,
                    TotalAmount = 30m,
                    CreatedAt = DateTime.UtcNow,
                    StripeSessionId = StripeSessionId,
                }
            );
            _context.OrderItems.Add(
                new OrderItem
                {
                    Id = 1,
                    OrderId = 1,
                    ProductId = 1,
                    Quantity = 3,
                    Price = 10m,
                }
            );
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
        }
    }
}
