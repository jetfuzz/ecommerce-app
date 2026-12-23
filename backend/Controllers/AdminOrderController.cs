using System.Linq.Expressions;
using backend.Data;
using backend.DTOs;
using backend.DTOs.Order;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers
{
    [Route("api/admin/orders")]
    [Authorize(Roles = "Admin")]
    [ApiController]
    public class AdminOrderController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IOrderService _orderService;

        public AdminOrderController(ApplicationDbContext context, IOrderService orderService)
        {
            _context = context;
            _orderService = orderService;
        }

        private static readonly Expression<Func<Order, AdminOrderDto>> ToAdminOrderDto =
            order => new AdminOrderDto
            {
                Id = order.Id,
                Status = order.Status,
                TotalAmount = order.TotalAmount,
                CreatedAt = order.CreatedAt,
                Items = order
                    .Items.Select(i => new OrderItemDto
                    {
                        Id = i.Id,
                        ProductId = i.ProductId,
                        ProductTitle = i.ProductTitle,
                        ProductImage = i.ProductImage,
                        Quantity = i.Quantity,
                        PriceAtPurchase = i.Price,
                    })
                    .ToList(),
                Customer = new AdminOrderCustomerDto
                {
                    Id = order.UserId,
                    Username = order.User!.Username,
                    Email = order.User.Email,
                },
            };

        // GET: api/admin/orders
        [HttpGet]
        public async Task<ActionResult<PagedResult<AdminOrderDto>>> GetOrders(
            int page = 1,
            int pageSize = 50
        )
        {
            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 100);

            var totalCount = await _context.Orders.CountAsync();

            var dto = await _context
                .Orders.OrderByDescending(o => o.CreatedAt)
                .ThenByDescending(o => o.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(ToAdminOrderDto)
                .ToListAsync();

            var pagedResult = new PagedResult<AdminOrderDto>
            {
                Items = dto,
                TotalCount = totalCount,
                PageNumber = page,
                PageSize = pageSize,
            };

            return Ok(pagedResult);
        }

        // GET: api/admin/orders/{id}
        [HttpGet("{id}")]
        public async Task<ActionResult<AdminOrderDto>> GetOrder(int id)
        {
            var dto = await _context
                .Orders.Where(o => o.Id == id)
                .Select(ToAdminOrderDto)
                .FirstOrDefaultAsync();

            if (dto is null)
                return NotFound(new { Message = "Order not found." });

            return Ok(dto);
        }

        [HttpPatch("{id}/status")]
        public async Task<ActionResult> UpdateOrderStatus(
            int id,
            [FromBody] UpdateOrderStatusDto dto
        )
        {
            var result = await _orderService.UpdateStatusAsync(id, dto.Status);

            return result switch
            {
                UpdateStatusResult.Updated => NoContent(),
                UpdateStatusResult.NotFound => NotFound(new { Message = "Order not found." }),
                UpdateStatusResult.InvalidTransition => BadRequest(
                    new { Message = "Invalid status transition." }
                ),
                UpdateStatusResult.Conflict => Conflict(
                    new { Message = "Order status was changed by another request." }
                ),
                _ => throw new InvalidOperationException("Unexpected update result."),
            };
        }
    }
}
