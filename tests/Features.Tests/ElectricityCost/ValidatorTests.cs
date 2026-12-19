using Features.ElectricityCost.Endpoints;
using Features.ElectricityCost.Validators;

namespace Features.Tests.ElectricityCost;

public class ValidatorTests
{
    private static readonly DateTime Earlier = new(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Later = Earlier.AddDays(1);

    [Fact]
    public void Hourly_DefaultRequest_Passes() =>
        Assert.True(new GetHourlyCostValidator().Validate(new GetHourlyCostRequest(Guid.NewGuid())).IsValid);

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 2001)]
    public void Hourly_PagingOutOfBounds_Fails(int page, int pageSize) =>
        Assert.False(new GetHourlyCostValidator()
            .Validate(new GetHourlyCostRequest(Guid.NewGuid(), Page: page, PageSize: pageSize)).IsValid);

    [Fact]
    public void Hourly_ToBeforeFrom_Fails() =>
        Assert.False(new GetHourlyCostValidator()
            .Validate(new GetHourlyCostRequest(Guid.NewGuid(), Later, Earlier)).IsValid);

    [Fact]
    public void Daily_ToBeforeFrom_Fails() =>
        Assert.False(new GetDailyCostValidator().Validate(new GetDailyCostRequest(Guid.NewGuid(), Later, Earlier)).IsValid);

    [Fact]
    public void Daily_ValidRange_Passes() =>
        Assert.True(new GetDailyCostValidator().Validate(new GetDailyCostRequest(Guid.NewGuid(), Earlier, Later)).IsValid);

    [Theory]
    [InlineData("minute")]
    [InlineData("hour")]
    public void Consumption_SupportedGranularity_Passes(string granularity) =>
        Assert.True(new GetConsumptionValidator()
            .Validate(new GetConsumptionRequest(Guid.NewGuid(), granularity)).IsValid);

    [Theory]
    [InlineData("day")]
    [InlineData("")]
    [InlineData("Hour")]
    public void Consumption_UnsupportedGranularity_Fails(string granularity) =>
        Assert.False(new GetConsumptionValidator()
            .Validate(new GetConsumptionRequest(Guid.NewGuid(), granularity)).IsValid);

    [Fact]
    public void Consumption_ToBeforeFrom_Fails() =>
        Assert.False(new GetConsumptionValidator()
            .Validate(new GetConsumptionRequest(Guid.NewGuid(), "hour", From: Later, To: Earlier)).IsValid);

    // ---- Price averages (spec 024) ----

    private static FluentValidation.Results.ValidationResult PriceAverages(
        string? from, string? to, string? granularity) =>
        new GetPriceAveragesValidator().Validate(new GetPriceAveragesRequest(
            Guid.NewGuid(),
            from is null ? null : DateTime.Parse(from),
            to is null ? null : DateTime.Parse(to),
            granularity));

    private static void AssertFailsWith(FluentValidation.Results.ValidationResult result, string code)
    {
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorCode == code);
    }

    [Theory]
    [InlineData("2026-11-30", "2026-12-06", "day")]
    [InlineData("2026-01-01", "2026-12-31", "month")]
    [InlineData("2026-01-01", "2026-12-31", "DAY")]
    [InlineData("2026-01-01", "2026-12-31", "Month")]
    [InlineData("2026-10-25", "2026-10-25", "day")] // to equal to from
    public void PriceAverages_ValidRequest_Passes(string from, string to, string granularity) =>
        Assert.True(PriceAverages(from, to, granularity).IsValid);

    [Theory]
    [InlineData(null, "2026-12-06")]
    [InlineData("2026-11-30", null)]
    [InlineData(null, null)]
    public void PriceAverages_MissingDate_Fails(string? from, string? to) =>
        AssertFailsWith(PriceAverages(from, to, "day"), "Validation.Required");

    [Fact]
    public void PriceAverages_ToBeforeFrom_Fails() =>
        AssertFailsWith(PriceAverages("2026-12-06", "2026-11-30", "day"), "Validation.InvalidRange");

    [Theory]
    [InlineData("week")]
    [InlineData("")]
    [InlineData(null)]
    public void PriceAverages_UnknownGranularity_Fails(string? granularity) =>
        AssertFailsWith(PriceAverages("2026-11-30", "2026-12-06", granularity), "Validation.InvalidGranularity");

    [Fact]
    public void PriceAverages_400DaysByDay_Passes() =>
        Assert.True(PriceAverages("2025-01-01", "2026-02-04", "day").IsValid);

    [Fact]
    public void PriceAverages_401DaysByDay_Fails() =>
        AssertFailsWith(PriceAverages("2025-01-01", "2026-02-05", "day"), "Validation.RangeTooLong");

    [Fact]
    public void PriceAverages_36MonthsByMonth_Passes() =>
        Assert.True(PriceAverages("2024-01-15", "2026-12-01", "month").IsValid);

    [Fact]
    public void PriceAverages_37MonthsByMonth_Fails() =>
        AssertFailsWith(PriceAverages("2023-12-31", "2026-12-01", "month"), "Validation.RangeTooLong");

    [Fact]
    public void PriceAverages_ALongRangeByMonth_IsNotLimitedTo400Days() =>
        Assert.True(PriceAverages("2025-01-01", "2026-12-31", "month").IsValid);

    [Theory]
    [InlineData(null, true)]
    [InlineData("2026-11", true)]
    [InlineData("2026-13", false)]
    [InlineData("November", false)]
    public void InvoiceExport_Month_IsYearAndMonth(string? month, bool valid) =>
        Assert.Equal(valid, new GetInvoiceExportValidator()
            .Validate(new GetInvoiceExportRequest(Guid.NewGuid(), month)).IsValid);
}
