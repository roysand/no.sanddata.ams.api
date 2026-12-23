using Features.ElectricityCost.Queries;

namespace Features.Tests.ElectricityCost;

/// <summary>A small bill for the invoice tests: total so far 700, heater 100, car 50.</summary>
internal static class InvoiceTestData
{
    public static BillLineResponse Line(string code, decimal amount, bool set = true) =>
        new(code, code == "SupplierMonthlyFee" ? "Month" : "kWh", 10m, set ? amount / 10m : null, 0.25m, set, true,
            set ? amount : null, set ? 0m : null, set ? amount : null, set ? amount * 0.8m : null, set ? amount * 0.2m : null);

    public static BillPartResponse Part(string name, params BillLineResponse[] lines) =>
        new(name, lines, lines.Sum(l => l.SoFar ?? 0m), 0m, lines.Sum(l => l.Amount ?? 0m),
            lines.Sum(l => l.AmountExclVat ?? 0m), lines.Sum(l => l.Vat ?? 0m));

    public static MonthlyBillResponse Bill(
        string status = "Final",
        bool complete = true,
        WaterHeaterBillResponse? heater = null,
        EvChargerBillResponse? car = null,
        bool setLine = true) =>
        new(
            "2026-11",
            status,
            "NorgesPris",
            complete,
            new BillHoursResponse(720, 720, 720, 720),
            null,
            new BillCapacityResponse(false, 6m, null),
            Part("Strom", Line("SupplierMonthlyFee", 34m), Line("SpotEnergy", 366m)),
            Part("Nettleie", Line("CapacityCharge", 300m, setLine)),
            new BillTotalResponse(700m, 0m, 700m, 560m, 140m),
            heater,
            300m,
            car);

    public static WaterHeaterBillResponse Heater(decimal? cost = 100m) =>
        new(40m, cost, 1000, false, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc), false);

    public static EvChargerBillResponse Car(bool included, decimal? cost = 50m) =>
        new(30m, false, included, 0, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc), cost,
            included ? "HousePrice" : "NorgesPrisWithGrid");
}
