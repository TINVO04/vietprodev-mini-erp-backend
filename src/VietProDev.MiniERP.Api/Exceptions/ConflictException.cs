namespace VietProDev.MiniERP.Api.Exceptions;

public sealed class ConflictException(
    string message,
    IReadOnlyDictionary<string, string[]>? errors = null) : Exception(message)
{
    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;
}
