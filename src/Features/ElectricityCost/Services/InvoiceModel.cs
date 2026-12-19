namespace Features.ElectricityCost.Services;

public enum InvoiceTypeKind
{
    House,
    WaterHeater,
    Car,
}

/// <summary>One cost type of the summary and the chart. A null <see cref="Cost"/> means not priced, never zero.</summary>
/// <param name="Colour">Hex RGB of its chart series, fixed per type.</param>
public record InvoiceCostType(InvoiceTypeKind Kind, string Label, decimal Kwh, decimal? Cost, string Colour);

/// <summary>One invoice line. A line that is not set has null amounts.</summary>
public record InvoiceLine(
    string Label,
    string Unit,
    decimal Quantity,
    decimal? UnitPrice,
    decimal VatRate,
    bool Set,
    decimal? AmountExclVat,
    decimal? Vat,
    decimal? Amount,
    decimal? SoFar,
    decimal? Projected);

public record InvoicePart(
    string Name,
    IReadOnlyList<InvoiceLine> Lines,
    decimal AmountExclVat,
    decimal Vat,
    decimal Amount,
    decimal SoFar,
    decimal Projected);

public record InvoiceTotals(decimal AmountExclVat, decimal Vat, decimal Amount, decimal SoFar, decimal Projected);

/// <summary>Everything the workbook shows. The writer draws it and decides nothing.</summary>
/// <param name="HouseholdTypes">The types in the household chart and total; the car only when counted with the house.</param>
/// <param name="HouseholdTotal">The sum of the priced household types, so far; null when none is priced.</param>
/// <param name="HouseholdComplete">False when a household type is not priced.</param>
/// <param name="OwnCar">The car on its own agreement: outside the household total and chart; null otherwise.</param>
public record InvoiceModel(
    string LocationName,
    string Month,
    string Status,
    string PricingModel,
    bool IsComplete,
    DateOnly MadeOn,
    IReadOnlyList<InvoicePart> Parts,
    InvoiceTotals Total,
    IReadOnlyList<InvoiceCostType> HouseholdTypes,
    decimal? HouseholdTotal,
    bool HouseholdComplete,
    InvoiceCostType? OwnCar);
