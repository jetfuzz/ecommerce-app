namespace backend.Services
{
    public interface IOrderService
    {
        Task MarkOrderPaidAsync(string sessionId);
        Task CancelExpiredOrderAsync(string sessionId);
    }
}
