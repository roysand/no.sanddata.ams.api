using Features.ElectricityCost.Queries;
using Features.ElectricityCost.Services;

namespace Features.ElectricityCost.Mappers;

/// <summary>
/// Turns the month's bill into what the workbook shows (spec 026). The one place that decides which types are in the
/// household: the water heater is on the house meter, so the house is the bill's total minus the heater; the car is a
/// household type only when it is counted with the house, otherwise it stands alone, outside the total.
/// </summary>
public static class InvoiceMapper
{
    public const string HouseColour = "1F4E79";
    public const string WaterHeaterColour = "ED7D31";
    public const string CarColour = "70AD47";

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["SupplierMonthlyFee"] = "Månedlig fastbeløp",
        ["SpotEnergy"] = "Strømpris",
        ["SupplierMarkup"] = "Påslag",
        ["GridEnergyDay"] = "Energiledd hverdager 06–22",
        ["GridEnergyNight"] = "Energiledd natt og helg",
        ["CapacityCharge"] = "Fastledd (kapasitet)",
        ["ElectricityTax"] = "Elavgift",
        ["EnovaFee"] = "Energifondet",
        ["NorgesPrisCredit"] = "Norgespris-kreditt",
    };

    public static InvoiceModel ToModel(MonthlyBillResponse bill, string locationName, DateOnly madeOn)
    {
        decimal? heaterCost = bill.WaterHeater?.Cost;
        decimal heaterKwh = bill.WaterHeater?.Kwh ?? 0m;
        bool carCounted = bill.EvCharger is { Included: true };

        // TotalKwh already holds the car's kWh when it is counted with the house.
        decimal houseKwh = bill.TotalKwh - (carCounted ? bill.EvCharger!.Kwh : 0m) - heaterKwh;
        var house = new InvoiceCostType(
            InvoiceTypeKind.House, "Hus", houseKwh, bill.Total.SoFar - (heaterCost ?? 0m), HouseColour);

        var household = new List<InvoiceCostType> { house };
        if (bill.WaterHeater is not null)
        {
            household.Add(new InvoiceCostType(
                InvoiceTypeKind.WaterHeater, "Varmtvannsbereder", heaterKwh, heaterCost, WaterHeaterColour));
        }

        InvoiceCostType? ownCar = null;
        if (bill.EvCharger is { } car)
        {
            var carType = new InvoiceCostType(InvoiceTypeKind.Car, "Elbil", car.Kwh, car.Cost, CarColour);
            if (car.Included)
            {
                household.Add(carType);
            }
            else
            {
                ownCar = carType;
            }
        }

        var priced = household.Where(t => t.Cost is not null).ToList();
        return new InvoiceModel(
            locationName,
            bill.Month,
            bill.Status,
            bill.PricingModel,
            bill.IsComplete,
            madeOn,
            [ToPart(bill.Strom), ToPart(bill.Nettleie)],
            new InvoiceTotals(
                bill.Total.AmountExclVat, bill.Total.Vat, bill.Total.Amount, bill.Total.SoFar, bill.Total.Projected),
            household,
            priced.Count == 0 ? null : priced.Sum(t => t.Cost!.Value),
            priced.Count == household.Count,
            ownCar);
    }

    private static InvoicePart ToPart(BillPartResponse part) =>
        new(part.Name, part.Lines.Select(ToLine).ToList(), part.AmountExclVat, part.Vat, part.Amount, part.SoFar,
            part.Projected);

    private static InvoiceLine ToLine(BillLineResponse line) =>
        new(
            Labels.GetValueOrDefault(line.Code, line.Code),
            line.Unit == "Month" ? "mnd" : line.Unit,
            line.Quantity,
            line.UnitPrice,
            line.VatRate,
            line.Set,
            line.AmountExclVat,
            line.Vat,
            line.Amount,
            line.SoFar,
            line.Projected);
}
