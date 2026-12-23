namespace backend.Services
{
    public enum UpdateStatusResult
    {
        Updated,
        NotFound,
        InvalidTransition,
        Conflict,
    }
}
