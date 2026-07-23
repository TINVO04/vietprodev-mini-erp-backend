namespace VietProDev.MiniERP.Api.Common.Exceptions;

public sealed class ConflictException(
    string message,
    IReadOnlyDictionary<string, string[]>? errors = null) : Exception(message)
{
    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;
}
