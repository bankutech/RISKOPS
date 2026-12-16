namespace RiskOps.Domain.Common;

public class DomainException : Exception
{
    public string Code { get; }

    public DomainException(string message, string code = "domain_error") : base(message)
    {
        Code = code;
    }
}

public class NotFoundException : DomainException
{
    public NotFoundException(string entityName, object key)
        : base($"{entityName} with identifier '{key}' was not found.", "not_found")
    {
    }
}

public class ForbiddenException : DomainException
{
    public ForbiddenException(string message = "You do not have permission to perform this action.")
        : base(message, "forbidden")
    {
    }
}

public class ConflictException : DomainException
{
    public ConflictException(string message, string code = "conflict")
        : base(message, code)
    {
    }
}

public class ValidationDomainException : DomainException
{
    public IDictionary<string, string[]> Errors { get; }

    public ValidationDomainException(string message, IDictionary<string, string[]>? errors = null)
        : base(message, "validation_error")
    {
        Errors = errors ?? new Dictionary<string, string[]>();
    }
}

public class ServiceUnavailableException : DomainException
{
    public int RetryAfterSeconds { get; }

    public ServiceUnavailableException(string message, string code = "service_unavailable", int retryAfterSeconds = 5)
        : base(message, code)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}
