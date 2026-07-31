namespace VietProDev.MiniERP.Api.Features.Reports.Dtos;

public sealed record SalesReportExportResult(
    byte[] Content,
    string ContentType,
    string FileName);
