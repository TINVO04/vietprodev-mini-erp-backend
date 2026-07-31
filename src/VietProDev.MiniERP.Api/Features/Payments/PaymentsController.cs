using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Payments.Dtos;

namespace VietProDev.MiniERP.Api.Features.Payments;

[ApiController]
[Authorize]
[Route("api/sales-orders/{salesOrderId:guid}/payments")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
public sealed class PaymentsController(IPaymentService paymentService) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.PaymentCreate)]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<PaymentResponse>>> Create(
        [FromRoute] Guid salesOrderId,
        [FromBody] CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var payment = await paymentService.CreateAsync(
            salesOrderId,
            request,
            cancellationToken);
        var response = ApiResponse<PaymentResponse>.SuccessResult(
            payment,
            "Payment created successfully.");

        return CreatedAtAction(
            nameof(GetById),
            new { salesOrderId, id = payment.Id },
            response);
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.PaymentRead)]
    [ProducesResponseType(
        typeof(ApiResponse<IReadOnlyList<PaymentResponse>>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PaymentResponse>>>> GetAll(
        [FromRoute] Guid salesOrderId,
        CancellationToken cancellationToken)
    {
        var payments = await paymentService.GetAllAsync(salesOrderId, cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<PaymentResponse>>.SuccessResult(
            payments,
            "Payments retrieved successfully."));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.PaymentRead)]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<PaymentResponse>>> GetById(
        [FromRoute] Guid salesOrderId,
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var payment = await paymentService.GetByIdAsync(
            salesOrderId,
            id,
            cancellationToken);

        return Ok(ApiResponse<PaymentResponse>.SuccessResult(
            payment,
            "Payment retrieved successfully."));
    }
}
