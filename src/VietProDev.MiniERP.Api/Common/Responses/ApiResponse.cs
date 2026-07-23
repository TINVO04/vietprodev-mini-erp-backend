namespace VietProDev.MiniERP.Api.Common.Responses;

public sealed record ApiResponse<T>(
    bool Success,
    string Message,
    T? Data,
    IReadOnlyDictionary<string, string[]>? Errors)
{
    public static ApiResponse<T> SuccessResult(T data, string message = "Success") =>
        new(true, message, data, null);
}

public static class ApiResponse
{
    public static ApiResponse<object?> FailureResult(
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(false, message, null, errors);
}
