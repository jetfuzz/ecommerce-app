using backend.Controllers;
using backend.DTOs;
using backend.DTOs.Order;
using backend.Models;
using backend.Services;
using backend.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Moq;

namespace backend.Tests.Controllers
{
    public class AdminOrderControllerTests : SqliteTestBase
    {
        private readonly AdminOrderController _controller;

        public AdminOrderControllerTests()
        {
            _controller = new AdminOrderController(_context, Mock.Of<IOrderService>());
        }

        [Fact]
        public async Task GetOrders_Pagination_WorksCorrectly()
        {
            await SeedUserWithOrders();
            var response = await _controller.GetOrders(page: 2, pageSize: 1);
            var ok = Assert.IsType<OkObjectResult>(response.Result);
            var paged = Assert.IsType<PagedResult<AdminOrderDto>>(ok.Value);

            var order = Assert.Single(paged.Items);
            Assert.Equal(1, order.Id);
            Assert.Equal(2, paged.TotalCount);
            Assert.Equal(2, paged.PageNumber);
            Assert.Equal(1, paged.PageSize);
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1000, 100)]
        public async Task GetOrders_OutOfRangePageSize_IsClamped(int pageSize, int expected)
        {
            await SeedUserWithOrders();
            var response = await _controller.GetOrders(page: 1, pageSize: pageSize);
            var ok = Assert.IsType<OkObjectResult>(response.Result);
            var paged = Assert.IsType<PagedResult<AdminOrderDto>>(ok.Value);

            Assert.Equal(expected, paged.PageSize);
        }

        [Fact]
        public async Task GetOrder_ExistingOrder_ReturnsCorrectOrder()
        {
            await SeedUserWithOrders();
            var response = await _controller.GetOrder(1);
            var ok = Assert.IsType<OkObjectResult>(response.Result);
            var order = Assert.IsType<AdminOrderDto>(ok.Value);

            Assert.Equal(1, order.Id);
            Assert.Equal(1, order.Customer.Id);
            Assert.Equal(OrderStatus.Pending, order.Status);
            Assert.Single(order.Items);
            Assert.Equal("testuser", order.Customer.Username);
            Assert.Equal("test@test.com", order.Customer.Email);
        }

        [Fact]
        public async Task GetOrder_NonExistentOrder_ReturnsNotFound()
        {
            await SeedUserWithOrders();
            var response = await _controller.GetOrder(999);
            Assert.IsType<NotFoundObjectResult>(response.Result);
        }

        [Theory]
        [InlineData(UpdateStatusResult.Updated, 204)]
        [InlineData(UpdateStatusResult.InvalidTransition, 400)]
        [InlineData(UpdateStatusResult.NotFound, 404)]
        [InlineData(UpdateStatusResult.Conflict, 409)]
        public async Task UpdateOrderStatus_ServiceResult_ReturnsStatusCode(
            UpdateStatusResult serviceResult,
            int expected
        )
        {
            var service = new Mock<IOrderService>();
            service
                .Setup(s => s.UpdateStatusAsync(1, OrderStatus.Processing))
                .ReturnsAsync(serviceResult);
            var controller = new AdminOrderController(_context, service.Object);

            var response = await controller.UpdateOrderStatus(
                1,
                new UpdateOrderStatusDto { Status = OrderStatus.Processing }
            );

            var result = Assert.IsAssignableFrom<IStatusCodeActionResult>(response);
            Assert.Equal(expected, result.StatusCode);
        }

        private async Task SeedUserWithOrders()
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
                    Stock = 3,
                }
            );
            _context.Users.Add(
                new User
                {
                    Id = 1,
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
                    UserId = 1,
                    Status = OrderStatus.Pending,
                    TotalAmount = 30m,
                    CreatedAt = DateTime.UtcNow.AddDays(-1),
                    StripeSessionId = "session_id",
                }
            );
            _context.Orders.Add(
                new Order
                {
                    Id = 2,
                    UserId = 1,
                    Status = OrderStatus.Paid,
                    TotalAmount = 20m,
                    CreatedAt = DateTime.UtcNow,
                    StripeSessionId = "session_id_2",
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
