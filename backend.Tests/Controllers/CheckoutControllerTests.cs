using System.Security.Claims;
using backend.Controllers;
using backend.Models;
using backend.Services;
using backend.Tests.Helpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using Stripe;
using Stripe.Checkout;

namespace backend.Tests.Controllers
{
    public class CheckoutControllerTests : SqliteTestBase
    {
        private const int TestUserId = 1;
        private readonly CheckoutController _controller;
        private readonly ICartService _cartService;
        private readonly IConfiguration _config;
        private readonly Mock<SessionService> _mockSessionService;

        public CheckoutControllerTests()
        {
            _cartService = new CartService(_context);
            _config = new ConfigurationBuilder().Build();
            _mockSessionService = new Mock<SessionService>();

            _controller = new CheckoutController(
                _context,
                _cartService,
                _config,
                _mockSessionService.Object
            )
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(
                            new ClaimsIdentity(
                                new[]
                                {
                                    new Claim(ClaimTypes.NameIdentifier, TestUserId.ToString()),
                                },
                                "TestAuth"
                            )
                        ),
                    },
                },
            };
        }

        [Fact]
        public async Task CreateCheckoutSession_EmptyCart_ReturnsBadRequest()
        {
            var result = await _controller.CreateCheckoutSession();

            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task CreateCheckoutSession_InsufficientStock_ReturnsBadRequest()
        {
            _context.Categories.Add(new Category { Id = 1, Name = "Category" });
            _context.Products.Add(
                new Models.Product
                {
                    Id = 1,
                    Title = "Product",
                    Price = 10m,
                    Description = "",
                    CategoryId = 1,
                    Stock = 1,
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
            _context.CartItems.Add(
                new CartItem
                {
                    UserId = TestUserId,
                    ProductId = 1,
                    Quantity = 3,
                }
            );
            await _context.SaveChangesAsync();

            var result = await _controller.CreateCheckoutSession();
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);

            Assert.NotNull(product);
            Assert.Equal(1, product.Stock);
            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task CreateCheckoutSession_SecondItemOutOfStock_RollsBackFirstItem()
        {
            _context.Categories.Add(new Category { Id = 1, Name = "Category" });
            _context.Products.Add(
                new Models.Product
                {
                    Id = 1,
                    Title = "Product",
                    Price = 10m,
                    Description = "",
                    CategoryId = 1,
                    Stock = 5,
                }
            );
            _context.Products.Add(
                new Models.Product
                {
                    Id = 2,
                    Title = "Product 2",
                    Price = 15m,
                    Description = "",
                    CategoryId = 1,
                    Stock = 0,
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
            _context.CartItems.Add(
                new CartItem
                {
                    UserId = TestUserId,
                    ProductId = 1,
                    Quantity = 3,
                }
            );
            _context.CartItems.Add(
                new CartItem
                {
                    UserId = TestUserId,
                    ProductId = 2,
                    Quantity = 1,
                }
            );
            await _context.SaveChangesAsync();

            var result = await _controller.CreateCheckoutSession();
            var product1 = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);

            Assert.NotNull(product1);
            Assert.Equal(5, product1.Stock);
            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task CreateCheckoutSession_StripeFailure_RollsBackStock()
        {
            _context.Categories.Add(new Category { Id = 1, Name = "Category" });
            _context.Products.Add(
                new Models.Product
                {
                    Id = 1,
                    Title = "Product",
                    Price = 10m,
                    Description = "",
                    CategoryId = 1,
                    Stock = 5,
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
            _context.CartItems.Add(
                new CartItem
                {
                    UserId = TestUserId,
                    ProductId = 1,
                    Quantity = 3,
                }
            );
            await _context.SaveChangesAsync();

            _mockSessionService
                .Setup(s => s.CreateAsync(It.IsAny<SessionCreateOptions>(), null, default))
                .ThrowsAsync(new StripeException("Stripe API error"));

            await Assert.ThrowsAsync<StripeException>(() => _controller.CreateCheckoutSession());
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);
            Assert.NotNull(product);
            Assert.Equal(5, product.Stock);
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.UserId == TestUserId);
            Assert.Null(order);
        }

        [Fact]
        public async Task CreateCheckoutSession_ValidCart_ReserveStockAndCreateOrder()
        {
            _context.Categories.Add(new Category { Id = 1, Name = "Category" });
            _context.Products.Add(
                new Models.Product
                {
                    Id = 1,
                    Title = "Product",
                    Price = 10m,
                    Description = "",
                    CategoryId = 1,
                    Stock = 5,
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
            _context.CartItems.Add(
                new CartItem
                {
                    UserId = TestUserId,
                    ProductId = 1,
                    Quantity = 3,
                }
            );
            await _context.SaveChangesAsync();

            var session = new Session
            {
                Id = "session_id",
                Url = "https://checkout.stripe.com/pay/session_id",
            };

            _mockSessionService
                .Setup(s => s.CreateAsync(It.IsAny<SessionCreateOptions>(), null, default))
                .ReturnsAsync(session);

            var result = await _controller.CreateCheckoutSession();
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.UserId == TestUserId);

            var value = Assert.IsType<OkObjectResult>(result).Value;
            Assert.NotNull(value);
            var url = value.GetType().GetProperty("url")?.GetValue(value) as string;
            var product = await _context
                .Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == 1);
            Assert.NotNull(product);
            Assert.Equal(2, product.Stock);
            Assert.Equal(session.Url, url);
            Assert.NotNull(order);
            Assert.Equal(session.Id, order.StripeSessionId);
        }
    }
}
