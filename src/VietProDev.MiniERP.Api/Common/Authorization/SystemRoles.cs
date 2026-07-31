namespace VietProDev.MiniERP.Api.Common.Authorization;

public static class SystemRoles
{
    public const string Admin = "ADMIN";
    public const string Manager = "MANAGER";
    public const string Staff = "STAFF";
    public const string Accountant = "ACCOUNTANT";

    public static IReadOnlyList<string> All { get; } =
    [
        Admin,
        Manager,
        Staff,
        Accountant
    ];
}
