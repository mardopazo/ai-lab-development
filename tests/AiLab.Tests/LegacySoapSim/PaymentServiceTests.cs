using LegacySoapSim;
using LegacySoapSim.Domain;
using LegacySoapSim.Services;
using AiLab.Tests.PaymentsProxy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace AiLab.Tests.LegacySoapSim;

public class PaymentServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ExpiresAfter = TimeSpan.FromMinutes(15);

    private readonly FakeTimeProvider _clock = new(Start);
    private readonly PaymentService _sut;

    public PaymentServiceTests()
    {
        var options = Options.Create(new LegacySoapSimOptions { ExpiresAfter = ExpiresAfter });
        _sut = new PaymentService(_clock, options, NullLogger<PaymentService>.Instance);
    }

    private string CreateValidOrder() =>
        _sut.CreatePaymentRequest("CUST-0001", 100.00m, "ARS", "Cuota ficticia").OrderCode;

    // ---- CreatePaymentRequest ----

    [Fact]
    public void CreatePaymentRequest_ValidInput_ReturnsPendingWithCodeAndExpiry()
    {
        var result = _sut.CreatePaymentRequest("CUST-0001", 1500.50m, "USD", "Demo");

        Assert.Equal(ResultCodes.Ok, result.ResultCode);
        Assert.Equal("PR00000001", result.OrderCode);
        Assert.Equal(PaymentStatus.Pending, result.Status);
        Assert.Equal((Start + ExpiresAfter).UtcDateTime, result.ExpiresAt);
    }

    [Fact]
    public void CreatePaymentRequest_TwoOrders_GetSequentialCodes()
    {
        var first = CreateValidOrder();
        var second = CreateValidOrder();

        Assert.Equal("PR00000001", first);
        Assert.Equal("PR00000002", second);
    }

    [Fact]
    public void CreatePaymentRequest_ClockWithMilliseconds_ExpiryHasWholeSeconds()
    {
        _clock.Advance(TimeSpan.FromMilliseconds(750));

        var result = _sut.CreatePaymentRequest("CUST-0001", 10m, "EUR", "Demo");

        Assert.Equal((Start + ExpiresAfter).UtcDateTime, result.ExpiresAt);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.005")]
    public void CreatePaymentRequest_InvalidAmount_Returns01AndNoOrder(string amount)
    {
        var result = _sut.CreatePaymentRequest("CUST-0001", decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), "ARS", "Demo");

        Assert.Equal(ResultCodes.InvalidAmount, result.ResultCode);
        Assert.Equal(string.Empty, result.OrderCode);
        Assert.Null(result.Status);
        Assert.Null(result.ExpiresAt);
    }

    [Fact]
    public void CreatePaymentRequest_SmallestValidAmount_ReturnsOk()
    {
        var result = _sut.CreatePaymentRequest("CUST-0001", 0.01m, "ARS", "Demo");

        Assert.Equal(ResultCodes.Ok, result.ResultCode);
    }

    [Theory]
    [InlineData("GBP")]
    [InlineData("usd")]
    public void CreatePaymentRequest_UnsupportedCurrency_Returns04(string currency)
    {
        var result = _sut.CreatePaymentRequest("CUST-0001", 10m, currency, "Demo");

        Assert.Equal(ResultCodes.InvalidCurrency, result.ResultCode);
    }

    [Theory]
    [InlineData(null, "ARS")]
    [InlineData("  ", "ARS")]
    [InlineData("CUST-0001", null)]
    public void CreatePaymentRequest_MissingField_Returns05(string? customerRef, string? currency)
    {
        var result = _sut.CreatePaymentRequest(customerRef!, 10m, currency!, "Demo");

        Assert.Equal(ResultCodes.MissingField, result.ResultCode);
    }

    [Fact]
    public void CreatePaymentRequest_RejectedRequest_DoesNotConsumeSequence()
    {
        _sut.CreatePaymentRequest("CUST-0001", -5m, "ARS", "Demo");

        Assert.Equal("PR00000001", CreateValidOrder());
    }

    // ---- GetPaymentStatus and expiry ----

    [Fact]
    public void GetPaymentStatus_UnknownCode_Returns02()
    {
        var result = _sut.GetPaymentStatus("PR99999999");

        Assert.Equal(ResultCodes.OrderNotFound, result.ResultCode);
        Assert.Null(result.Status);
    }

    [Fact]
    public void GetPaymentStatus_ExistingOrder_ReturnsStoredData()
    {
        var code = CreateValidOrder();

        var result = _sut.GetPaymentStatus(code);

        Assert.Equal(ResultCodes.Ok, result.ResultCode);
        Assert.Equal(PaymentStatus.Pending, result.Status);
        Assert.Equal(100.00m, result.Amount);
        Assert.Equal("ARS", result.Currency);
    }

    [Fact]
    public void GetPaymentStatus_OneSecondBeforeExpiry_StillPending()
    {
        var code = CreateValidOrder();
        _clock.Advance(ExpiresAfter - TimeSpan.FromSeconds(1));

        Assert.Equal(PaymentStatus.Pending, _sut.GetPaymentStatus(code).Status);
    }

    [Fact]
    public void GetPaymentStatus_ExactlyAtExpiry_ReturnsExpired()
    {
        var code = CreateValidOrder();
        _clock.Advance(ExpiresAfter);

        Assert.Equal(PaymentStatus.Expired, _sut.GetPaymentStatus(code).Status);
    }

    [Fact]
    public void GetPaymentStatus_PaidOrderAfterDeadline_StaysPaid()
    {
        var code = CreateValidOrder();
        _sut.MarkAsPaid(code);
        _clock.Advance(ExpiresAfter * 2);

        Assert.Equal(PaymentStatus.Paid, _sut.GetPaymentStatus(code).Status);
    }

    // ---- CancelPaymentRequest ----

    [Fact]
    public void CancelPaymentRequest_PendingOrder_Returns00AndCancels()
    {
        var code = CreateValidOrder();

        var result = _sut.CancelPaymentRequest(code);

        Assert.Equal(ResultCodes.Ok, result.ResultCode);
        Assert.Equal(PaymentStatus.Cancelled, result.Status);
        Assert.Equal(PaymentStatus.Cancelled, _sut.GetPaymentStatus(code).Status);
    }

    [Fact]
    public void CancelPaymentRequest_UnknownCode_Returns02()
    {
        Assert.Equal(ResultCodes.OrderNotFound, _sut.CancelPaymentRequest("NOPE").ResultCode);
    }

    [Fact]
    public void CancelPaymentRequest_AlreadyCancelled_Returns03()
    {
        var code = CreateValidOrder();
        _sut.CancelPaymentRequest(code);

        var result = _sut.CancelPaymentRequest(code);

        Assert.Equal(ResultCodes.NotCancellable, result.ResultCode);
        Assert.Equal(PaymentStatus.Cancelled, result.Status);
    }

    [Fact]
    public void CancelPaymentRequest_PaidOrder_Returns03AndStaysPaid()
    {
        var code = CreateValidOrder();
        _sut.MarkAsPaid(code);

        var result = _sut.CancelPaymentRequest(code);

        Assert.Equal(ResultCodes.NotCancellable, result.ResultCode);
        Assert.Equal(PaymentStatus.Paid, result.Status);
    }

    [Fact]
    public void CancelPaymentRequest_ExpiredOrder_Returns03AndStaysExpired()
    {
        var code = CreateValidOrder();
        _clock.Advance(ExpiresAfter);

        var result = _sut.CancelPaymentRequest(code);

        Assert.Equal(ResultCodes.NotCancellable, result.ResultCode);
        Assert.Equal(PaymentStatus.Expired, result.Status);
    }

    // ---- MarkAsPaid (admin hook) ----

    [Fact]
    public void MarkAsPaid_PendingOrder_ReturnsPaid()
    {
        var code = CreateValidOrder();

        var (outcome, status) = _sut.MarkAsPaid(code);

        Assert.Equal(AdminPayOutcome.Paid, outcome);
        Assert.Equal(PaymentStatus.Paid, status);
    }

    [Fact]
    public void MarkAsPaid_ExpiredOrder_IsRejected()
    {
        var code = CreateValidOrder();
        _clock.Advance(ExpiresAfter);

        var (outcome, status) = _sut.MarkAsPaid(code);

        Assert.Equal(AdminPayOutcome.NotPending, outcome);
        Assert.Equal(PaymentStatus.Expired, status);
    }

    [Fact]
    public void MarkAsPaid_UnknownCode_ReturnsNotFound()
    {
        Assert.Equal(AdminPayOutcome.NotFound, _sut.MarkAsPaid("NOPE").Outcome);
    }

    // ---- Logs ----

    [Fact]
    public void CancelPaymentRequest_UnknownCode_DoesNotWriteTheCallerTextInTheLog()
    {
        var log = new LogCapture();
        using var loggers = new LoggerFactory([log]);
        var sut = new PaymentService(_clock, Options.Create(new LegacySoapSimOptions()), loggers.CreateLogger<PaymentService>());
        var code = sut.CreatePaymentRequest("CUST-0001", 100.00m, "ARS", "Cuota ficticia").OrderCode;

        sut.CancelPaymentRequest("SECRET\nFAKE");
        sut.CancelPaymentRequest(code);

        Assert.DoesNotContain(log.Lines, l => l.Contains("SECRET") || l.Contains("FAKE"));
        Assert.Contains($"CancelPaymentRequest {code} -> 00", log.Lines);
    }
}
