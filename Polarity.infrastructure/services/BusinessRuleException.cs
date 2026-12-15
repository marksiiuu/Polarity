namespace Polarity.infrastructure.services
{
    /// <summary>Identity of the user performing an operation (from JWT claims).</summary>
    public record Actor(string UserId, string Name, string Role = "", int? BranchId = null);

    /// <summary>A rule violation the client can fix. Mapped to HTTP 400/404/409.</summary>
    public class BusinessRuleException : Exception
    {
        public int StatusCode { get; }

        public BusinessRuleException(string message, int statusCode = 400)
            : base(message)
        {
            StatusCode = statusCode;
        }

        public static BusinessRuleException NotFound(string message) => new(message, 404);
        public static BusinessRuleException Conflict(string message) => new(message, 409);
    }
}

