using Features.Pricing.Endpoints;
using Features.Pricing.Validators;

namespace Features.Tests.Pricing;

public class PricingValidatorTests
{
    private static readonly DateOnly Date = new(2027, 1, 1);

    // ---- national rates ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("ElectricityTax")]
    [InlineData("EnovaFee")]
    [InlineData("Vat")]
    [InlineData("vat")]
    [InlineData("ENOVAFEE")]
    public void AddPriceRate_AKnownKindInAnyCase_Passes(string kind) =>
        Assert.True(new AddPriceRateValidator().Validate(new AddPriceRateRequest(kind, Date, 0.05m)).IsValid);

    [Theory]
    [InlineData("")]
    [InlineData("Tax")]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("99")]
    public void AddPriceRate_AnUnknownKindOrANumber_IsRefused(string kind) =>
        Assert.False(new AddPriceRateValidator().Validate(new AddPriceRateRequest(kind, Date, 0.05m)).IsValid);

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.0001)]
    [InlineData(0.07131)]
    public void AddPriceRate_AFeeThatIsNegativeTooBigOrHasTooManyDecimals_IsRefused(double value) =>
        Assert.False(
            new AddPriceRateValidator().Validate(new AddPriceRateRequest("ElectricityTax", Date, (decimal)value)).IsValid);

    public static TheoryData<decimal> BoundaryFees => new() { 0m, 100m, 0.0713m };

    [Theory]
    [MemberData(nameof(BoundaryFees))]
    public void AddPriceRate_TheBoundaryFees_Pass(decimal value) =>
        Assert.True(
            new AddPriceRateValidator().Validate(new AddPriceRateRequest("EnovaFee", Date, value)).IsValid);

    [Fact]
    public void AddPriceRate_ACapIsKwhPerMonth_AboveZeroAndAtMost99999()
    {
        foreach (string kind in new[] { "NorgesPrisCapHome", "NorgesPrisCapHolidayHome" })
        {
            Assert.True(new AddPriceRateValidator().Validate(new AddPriceRateRequest(kind, Date, 1000m)).IsValid);
            Assert.True(new AddPriceRateValidator().Validate(new AddPriceRateRequest(kind, Date, 99999m)).IsValid);
            Assert.False(new AddPriceRateValidator().Validate(new AddPriceRateRequest(kind, Date, 0m)).IsValid);
            Assert.False(new AddPriceRateValidator().Validate(new AddPriceRateRequest(kind, Date, 100000m)).IsValid);
            Assert.False(new AddPriceRateValidator().Validate(new AddPriceRateRequest(kind, Date, 1000.00001m)).IsValid);
        }

        // A fee keeps its limit of 100 NOK per kWh.
        Assert.False(new AddPriceRateValidator().Validate(new AddPriceRateRequest("EnovaFee", Date, 1000m)).IsValid);
    }

    [Fact]
    public void AddPriceRate_VatIsAFraction_SoAboveOneIsRefused()
    {
        Assert.True(new AddPriceRateValidator().Validate(new AddPriceRateRequest("Vat", Date, 0.25m)).IsValid);
        Assert.True(new AddPriceRateValidator().Validate(new AddPriceRateRequest("Vat", Date, 1m)).IsValid);
        Assert.False(new AddPriceRateValidator().Validate(new AddPriceRateRequest("Vat", Date, 25m)).IsValid);
        Assert.False(new AddPriceRateValidator().Validate(new AddPriceRateRequest("Vat", Date, 1.0001m)).IsValid);
    }

    [Fact]
    public void AddPriceRate_NoStartDate_IsRefused() =>
        Assert.False(
            new AddPriceRateValidator().Validate(new AddPriceRateRequest("Vat", default, 0.25m)).IsValid);

    [Fact]
    public void ListPriceRates_NoKindOrAKnownKind_Passes_AnUnknownKindIsRefused()
    {
        var validator = new ListPriceRatesValidator();

        Assert.True(validator.Validate(new ListPriceRatesRequest()).IsValid);
        Assert.True(validator.Validate(new ListPriceRatesRequest("vat")).IsValid);
        Assert.False(validator.Validate(new ListPriceRatesRequest("Tax")).IsValid);
        Assert.False(validator.Validate(new ListPriceRatesRequest("1")).IsValid);
    }

    // ---- grid tariffs -----------------------------------------------------------------------------------------

    [Fact]
    public void CreateGridTariff_TheNameLimits()
    {
        var validator = new CreateGridTariffValidator();

        Assert.True(validator.Validate(new CreateGridTariffRequest("Elvia household")).IsValid);
        Assert.True(validator.Validate(new CreateGridTariffRequest(new string('a', 100))).IsValid);
        Assert.False(validator.Validate(new CreateGridTariffRequest("")).IsValid);
        Assert.False(validator.Validate(new CreateGridTariffRequest("   ")).IsValid);
        Assert.False(validator.Validate(new CreateGridTariffRequest(new string('a', 101))).IsValid);
    }

    [Theory]
    [InlineData(-0.01, 0.2)]
    [InlineData(0.3, -0.01)]
    [InlineData(100.0001, 0.2)]
    [InlineData(0.3, 100.0001)]
    [InlineData(0.30001, 0.2)]
    [InlineData(0.3, 0.20001)]
    public void AddGridTariffRate_ARateThatIsNegativeTooBigOrHasTooManyDecimals_IsRefused(double day, double night) =>
        Assert.False(
            new AddGridTariffRateValidator()
                .Validate(new AddGridTariffRateRequest(Guid.NewGuid(), Date, (decimal)day, (decimal)night)).IsValid);

    [Fact]
    public void AddGridTariffRate_ValidRatesAndNoDate()
    {
        var validator = new AddGridTariffRateValidator();

        Assert.True(validator.Validate(new AddGridTariffRateRequest(Guid.NewGuid(), Date, 0.3641m, 0.2641m)).IsValid);
        Assert.True(validator.Validate(new AddGridTariffRateRequest(Guid.NewGuid(), Date, 0m, 100m)).IsValid);
        Assert.False(validator.Validate(new AddGridTariffRateRequest(Guid.NewGuid(), default, 0.3m, 0.2m)).IsValid);
    }

    // ---- location pricing -------------------------------------------------------------------------------------

    public static TheoryData<decimal, bool> MarkupLimits => new()
    {
        { 0m, true },
        { 0.0250m, true },
        { 100m, true },
        { -0.01m, false },
        { 100.0001m, false },
        { 0.02501m, false },
    };

    [Theory]
    [MemberData(nameof(MarkupLimits))]
    public void SetLocationPricing_TheMarkupLimits(decimal markup, bool valid) =>
        Assert.Equal(
            valid,
            new SetLocationPricingValidator()
                .Validate(new SetLocationPricingRequest(Guid.NewGuid(), null, markup)).IsValid);

    public static TheoryData<decimal?, bool> MonthlyFeeLimits => new()
    {
        { null, true },
        { 0m, true },
        { 27.20m, true },
        { 10000m, true },
        { -0.01m, false },
        { 10000.01m, false },
        { 27.20001m, false },
    };

    [Theory]
    [MemberData(nameof(MonthlyFeeLimits))]
    public void SetLocationPricing_TheMonthlyFeeLimits(decimal? fee, bool valid)
    {
        FluentValidation.Results.ValidationResult result = new SetLocationPricingValidator().Validate(
            new SetLocationPricingRequest(Guid.NewGuid(), null, 0m, SupplierMonthlyFee: fee));

        Assert.Equal(valid, result.IsValid);
        if (!valid)
        {
            Assert.Equal("Validation.InvalidMonthlyFee", Assert.Single(result.Errors).ErrorCode);
        }
    }
}
