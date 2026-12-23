using backend.Models;

namespace backend.Services
{
    public interface IOrderService
    {
        Task MarkOrderPaidAsync(string sessionId);
        Task CancelExpiredOrderAsync(string sessionId);
        Task<UpdateStatusResult> UpdateStatusAsync(int orderId, OrderStatus newStatus);
    }
}
