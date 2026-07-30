using VietProDev.MiniERP.Api.Features.Payments.Dtos;

namespace VietProDev.MiniERP.Api.Features.Payments;

public interface IPaymentService
{
    Task<PaymentResponse> CreateAsync(
        Guid salesOrderId,
        CreatePaymentRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PaymentResponse>> GetAllAsync(
        Guid salesOrderId,
        CancellationToken cancellationToken = default);

    Task<PaymentResponse> GetByIdAsync(
        Guid salesOrderId,
        Guid id,
        CancellationToken cancellationToken = default);
}
