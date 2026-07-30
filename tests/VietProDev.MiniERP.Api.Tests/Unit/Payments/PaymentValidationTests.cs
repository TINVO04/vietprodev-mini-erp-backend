using System.Globalization;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Payments.Dtos;
using VietProDev.MiniERP.Api.Features.Payments.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class PaymentValidationTests
{
    [Fact]
    public async Task CreatePayment_ValidRequest_IsValid()
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest();

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task CreatePayment_NonPositiveAmount_IsInvalid(string amountText)
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest(
            amount: decimal.Parse(amountText, CultureInfo.InvariantCulture));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Amount));
    }

    [Theory]
    [InlineData("1.001")]
    [InlineData("10000000000000000")]
    public async Task CreatePayment_AmountOutsideNumeric18Scale2_IsInvalid(string amountText)
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest(
            amount: decimal.Parse(amountText, CultureInfo.InvariantCulture));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Amount));
    }

    [Fact]
    public async Task CreatePayment_MaximumNumeric18Scale2Amount_IsValid()
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest(amount: 9_999_999_999_999_999.99m);

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task CreatePayment_InvalidMethod_IsInvalid()
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest(method: (PaymentMethod)999);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Method));
    }

    [Fact]
    public async Task CreatePayment_ReferenceNumberExceedsMaximumLength_IsInvalid()
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest(referenceNumber: new string('r', 101));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(
            result.Errors,
            error => error.PropertyName == nameof(request.ReferenceNumber));
    }

    [Fact]
    public async Task CreatePayment_NoteExceedsMaximumLength_IsInvalid()
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest(note: new string('n', 501));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Note));
    }

    [Theory]
    [InlineData(PaymentMethod.Cash)]
    [InlineData(PaymentMethod.BankTransfer)]
    [InlineData(PaymentMethod.Other)]
    public async Task CreatePayment_DefinedMethod_IsValid(PaymentMethod method)
    {
        var validator = new CreatePaymentRequestValidator();
        var request = CreateRequest(method: method);

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    private static CreatePaymentRequest CreateRequest(
        decimal amount = 100.50m,
        PaymentMethod method = PaymentMethod.Cash,
        string? referenceNumber = "PAY-001",
        string? note = "Customer payment") =>
        new(amount, method, referenceNumber, note);
}
