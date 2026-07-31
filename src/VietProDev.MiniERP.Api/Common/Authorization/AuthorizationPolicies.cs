namespace VietProDev.MiniERP.Api.Common.Authorization;

public static class AuthorizationPolicies
{
    public const string AdminOnly = "AdminOnly";
    public const string OrderRead = "OrderRead";
    public const string OrderCreate = "OrderCreate";
    public const string OrderApprove = "OrderApprove";
    public const string InventoryRead = "InventoryRead";
    public const string InventoryWrite = "InventoryWrite";
    public const string PaymentRead = "PaymentRead";
    public const string PaymentCreate = "PaymentCreate";
    public const string MasterDataRead = "MasterDataRead";
    public const string MasterDataWrite = "MasterDataWrite";
    public const string ReportRead = "ReportRead";
}
