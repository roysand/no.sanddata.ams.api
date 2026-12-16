using Application.CQRS;
using Domain.Common;
using Features.Pricing.Queries;

namespace Features.Pricing.Commands;

/// <param name="ConfirmPastDate">Must be true when ValidFrom is today or earlier: past costs are recalculated.</param>
public record AddPriceRateCommand(
    PriceRateKind Kind, DateOnly ValidFrom, decimal Value, bool ConfirmPastDate, Guid ActingUserId)
    : ICommand<Result<PriceRateResponse>>;

public record DeletePriceRateCommand(Guid Id, Guid ActingUserId) : ICommand<Result<PricingDeleted>>;

public record CreateGridTariffCommand(string Name, Guid ActingUserId) : ICommand<Result<GridTariffResponse>>;

public record AddGridTariffRateCommand(
    Guid GridTariffId,
    DateOnly ValidFrom,
    decimal DayRatePerKwh,
    decimal NightRatePerKwh,
    bool ConfirmPastDate,
    Guid ActingUserId) : ICommand<Result<GridTariffRateResponse>>;

public record DeleteGridTariffRateCommand(Guid GridTariffId, Guid RateId, Guid ActingUserId)
    : ICommand<Result<PricingDeleted>>;

/// <param name="ElectricityTaxExempt">Null keeps the current value.</param>
/// <param name="VatExempt">Null keeps the current value.</param>
/// <param name="IsHolidayHome">Null keeps the current value.</param>
/// <param name="SupplierMonthlyFee">NOK per month excluding VAT; null keeps the current value.</param>
/// <param name="IsAdmin">False: the caller must own the location (spec 025).</param>
public record SetLocationPricingCommand(
    Guid LocationId,
    Guid? GridTariffId,
    decimal SupplierMarkupPerKwh,
    bool? ElectricityTaxExempt,
    bool? VatExempt,
    bool? IsHolidayHome,
    Guid ActingUserId,
    bool IsAdmin,
    decimal? SupplierMonthlyFee = null)
    : ICommand<Result<LocationPricingResponse>>;

/// <param name="UpperKw">Null for the top step.</param>
/// <param name="MonthlyAmount">NOK per month excluding VAT.</param>
public record CapacityStepInput(decimal LowerKw, decimal? UpperKw, decimal MonthlyAmount);

/// <param name="Steps">The whole table, lowest step first.</param>
/// <param name="ConfirmPastDate">Must be true when ValidFrom is today or earlier: past charges are recalculated.</param>
public record AddCapacityStepsCommand(
    Guid GridTariffId,
    DateOnly ValidFrom,
    IReadOnlyList<CapacityStepInput> Steps,
    bool ConfirmPastDate,
    Guid ActingUserId) : ICommand<Result<CapacityStepTableResponse>>;

public record DeleteCapacityStepsCommand(Guid GridTariffId, DateOnly ValidFrom, Guid ActingUserId)
    : ICommand<Result<CapacityStepsDeleted>>;

public record CapacityStepsDeleted(Guid GridTariffId, DateOnly ValidFrom);

public record PricingDeleted(Guid Id);
