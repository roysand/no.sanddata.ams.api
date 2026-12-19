using Features.ElectricityCost.Mappers;
using Features.ElectricityCost.Services;
using static Features.Tests.ElectricityCost.InvoiceTestData;

namespace Features.Tests.ElectricityCost;

public class InvoiceMapperTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);

    [Fact]
    public void Parts_KeepTheBillsOrderAndGetNorwegianLabels()
    {
        InvoiceModel model = InvoiceMapper.ToModel(Bill(), "Hjemme", Today);

        Assert.Equal(["Strom", "Nettleie"], model.Parts.Select(p => p.Name));
        Assert.Equal(["Månedlig fastbeløp", "Strømpris"], model.Parts[0].Lines.Select(l => l.Label));
        Assert.Equal("mnd", model.Parts[0].Lines[0].Unit);
        Assert.Equal(700m, model.Total.Amount);
        Assert.Equal("Final", model.Status);
        Assert.True(model.IsComplete);
    }

    [Fact]
    public void LineThatIsNotSet_KeepsNullAmounts()
    {
        InvoiceModel model = InvoiceMapper.ToModel(Bill(setLine: false, complete: false), "Hjemme", Today);

        InvoiceLine line = model.Parts[1].Lines.Single();
        Assert.False(line.Set);
        Assert.Null(line.Amount);
        Assert.False(model.IsComplete);
    }

    [Fact]
    public void House_IsTheTotalMinusTheHeater()
    {
        InvoiceModel model = InvoiceMapper.ToModel(Bill(heater: Heater(100m)), "Hjemme", Today);

        InvoiceCostType house = model.HouseholdTypes[0];
        Assert.Equal(InvoiceTypeKind.House, house.Kind);
        Assert.Equal(600m, house.Cost);
        Assert.Equal(260m, house.Kwh);
        Assert.Equal(100m, model.HouseholdTypes[1].Cost);
        Assert.Equal(700m, model.HouseholdTotal);
    }

    [Fact]
    public void NoHeaterAndNoCar_LeavesOnlyTheHouse()
    {
        InvoiceModel model = InvoiceMapper.ToModel(Bill(), "Hjemme", Today);

        InvoiceCostType house = Assert.Single(model.HouseholdTypes);
        Assert.Equal(700m, house.Cost);
        Assert.Null(model.OwnCar);
    }

    [Fact]
    public void UnpricedHeater_StaysNullAndFlagsTheTotal()
    {
        InvoiceModel model = InvoiceMapper.ToModel(Bill(heater: Heater(null)), "Hjemme", Today);

        InvoiceCostType heater = model.HouseholdTypes.Single(t => t.Kind == InvoiceTypeKind.WaterHeater);
        Assert.Null(heater.Cost);
        Assert.False(model.HouseholdComplete);
        Assert.Equal(700m, model.HouseholdTotal);
    }

    [Fact]
    public void CarCountedWithTheHouse_IsAHouseholdTypeAndInTheTotal()
    {
        InvoiceModel model = InvoiceMapper.ToModel(
            Bill(heater: Heater(), car: Car(included: true)), "Hjemme", Today);

        Assert.Equal(
            [InvoiceTypeKind.House, InvoiceTypeKind.WaterHeater, InvoiceTypeKind.Car],
            model.HouseholdTypes.Select(t => t.Kind));
        Assert.Equal(750m, model.HouseholdTotal);
        Assert.Null(model.OwnCar);
        // TotalKwh holds the car's kWh when it is counted in: the house's kWh are what is left.
        Assert.Equal(230m, model.HouseholdTypes[0].Kwh);
    }

    [Fact]
    public void CarOnItsOwnAgreement_IsOutsideTheHouseholdTotal()
    {
        InvoiceModel counted = InvoiceMapper.ToModel(Bill(heater: Heater(), car: Car(true)), "Hjemme", Today);
        InvoiceModel own = InvoiceMapper.ToModel(Bill(heater: Heater(), car: Car(false)), "Hjemme", Today);

        Assert.DoesNotContain(own.HouseholdTypes, t => t.Kind == InvoiceTypeKind.Car);
        Assert.Equal(700m, own.HouseholdTotal);
        Assert.Equal(own.Total.SoFar, own.HouseholdTotal);
        Assert.Equal(50m, own.OwnCar!.Cost);
        Assert.Equal(InvoiceMapper.CarColour, own.OwnCar.Colour);

        // The setting moves the car only: nothing else changes (SC-004).
        Assert.Equal(counted.Parts.SelectMany(p => p.Lines), own.Parts.SelectMany(p => p.Lines));
        Assert.Equal(counted.Total, own.Total);
        Assert.Equal(counted.HouseholdTypes[0].Cost, own.HouseholdTypes[0].Cost);
    }

    [Fact]
    public void Colours_AreFixedPerType()
    {
        InvoiceModel model = InvoiceMapper.ToModel(Bill(heater: Heater(), car: Car(true)), "Hjemme", Today);

        Assert.Equal(["1F4E79", "ED7D31", "70AD47"], model.HouseholdTypes.Select(t => t.Colour));
    }
}
