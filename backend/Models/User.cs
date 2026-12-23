namespace backend.Models
{
    public class User
    {
        public int Id { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public UserRole Role { get; set; } = UserRole.User;
        public List<CartItem> CartItems { get; set; } = [];
        public List<Order> Orders { get; set; } = [];
    }

    public enum UserRole
    {
        Admin,
        User,
        Demo,
    }
}
