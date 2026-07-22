namespace VietProDev.MiniERP.Api.Features.Health;

public sealed record HealthResponse(
    string Status,
    string Service,
    DateTimeOffset TimestampUtc);
