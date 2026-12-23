using backend.Models;

namespace backend.DTOs.Order
{
    public class AdminOrderDto
    {
        public int Id { get; set; }
        public OrderStatus Status { get; set; }
        public decimal TotalAmount { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<OrderItemDto> Items { get; set; } = [];
        public AdminOrderCustomerDto Customer { get; set; } = new();
    }
}
