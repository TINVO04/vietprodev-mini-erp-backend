namespace VietProDev.MiniERP.Api.Contracts;

public sealed record ApiResponse<T>(
    bool Success,
    string Message,
    T? Data,
    object? Errors)
{
    public static ApiResponse<T> SuccessResult(T data, string message = "Success") =>
        new(true, message, data, null);

    public static ApiResponse<T> FailureResult(string message, object? errors = null) =>
        new(false, message, default, errors);
}
