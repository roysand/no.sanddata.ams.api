using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using Features.ElectricityCost.Mappers;
using Features.ElectricityCost.Services;
using static Features.Tests.ElectricityCost.InvoiceTestData;
using A = DocumentFormat.OpenXml.Drawing;
using C = DocumentFormat.OpenXml.Drawing.Charts;

namespace Features.Tests.ElectricityCost;

public class InvoiceWorkbookWriterTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);

    private static byte[] Make(Features.ElectricityCost.Queries.MonthlyBillResponse bill) =>
        InvoiceWorkbookWriter.Write(InvoiceMapper.ToModel(bill, "Hjemme", Today));

    private static SpreadsheetDocument Open(byte[] bytes) => SpreadsheetDocument.Open(new MemoryStream(bytes), false);

    private static List<Cell> Cells(SpreadsheetDocument doc) =>
        doc.WorkbookPart!.WorksheetParts.Single().Worksheet.Descendants<Cell>().ToList();

    private static string Text(Cell c) => c.InlineString?.Text?.Text ?? c.CellValue?.Text ?? "";

    private static List<C.BarChartSeries> Series(SpreadsheetDocument doc) =>
        doc.WorkbookPart!.WorksheetParts.Single().DrawingsPart?.ChartParts
            .SelectMany(p => p.ChartSpace.Descendants<C.BarChartSeries>()).ToList() ?? [];

    private static decimal Value(C.BarChartSeries s) =>
        decimal.Parse(s.Descendants<C.NumericValue>().Last().Text, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void File_OpensAndAmountsAreNumbers()
    {
        using SpreadsheetDocument doc = Open(Make(Bill()));

        List<Cell> cells = Cells(doc);
        Cell total = cells.First(c => Text(c) == "700");
        Assert.True(total.DataType?.Value == CellValues.Number || total.DataType is null);
        Assert.Contains(cells, c => Text(c) == "Total");
        Assert.Contains(cells, c => Text(c) == "Final");
        Assert.Contains(cells, c => Text(c) == "2026-11");
        Assert.Contains(cells, c => Text(c) == "Strømpris");
    }

    [Fact]
    public void LineThatIsNotSet_ReadsNotSet_AndTheTotalIsFlagged()
    {
        using SpreadsheetDocument doc = Open(Make(Bill(setLine: false, complete: false)));

        List<Cell> cells = Cells(doc);
        Assert.Contains(cells, c => Text(c) == InvoiceWorkbookWriter.NotSet);
        Assert.Contains(cells, c => Text(c).StartsWith("The total is incomplete"));
    }

    [Fact]
    public void Estimate_IsMarked()
    {
        using SpreadsheetDocument doc = Open(Make(Bill(status: "Estimate")));

        Assert.Contains(Cells(doc), c => Text(c).StartsWith("Estimate"));
    }

    [Fact]
    public void Chart_HasOneSeriesPerPricedType_WithItsColourAndValue()
    {
        using SpreadsheetDocument doc = Open(Make(Bill(heater: Heater(), car: Car(true))));

        List<C.BarChartSeries> series = Series(doc);
        Assert.Equal(3, series.Count);
        Assert.Equal(
            ["1F4E79", "ED7D31", "70AD47"],
            series.Select(s => s.ChartShapeProperties!.Descendants<A.RgbColorModelHex>().Single().Val!.Value));
        Assert.Equal([600m, 100m, 50m], series.Select(Value));
        Assert.Single(doc.WorkbookPart!.WorksheetParts.Single().DrawingsPart!.ChartParts);
    }

    [Fact]
    public void Chart_ValuesEqualTheSummaryCells()
    {
        using SpreadsheetDocument doc = Open(Make(Bill(heater: Heater(), car: Car(true))));

        var cells = Cells(doc).ToDictionary(c => c.CellReference!.Value!);
        foreach (C.BarChartSeries s in Series(doc))
        {
            string reference = s.Descendants<C.Values>().Single().Descendants<C.Formula>().Single().Text
                .Split('!')[1].Replace("$", "");
            Assert.Equal(Value(s), decimal.Parse(
                Text(cells[reference]), System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void UnpricedType_HasNoBar_AndReadsNotPriced()
    {
        using SpreadsheetDocument doc = Open(Make(Bill(heater: Heater(null))));

        Assert.Single(Series(doc));
        Assert.Contains(Cells(doc), c => Text(c) == InvoiceWorkbookWriter.NotPriced);
    }

    [Fact]
    public void CarOnItsOwnAgreement_HasASecondChartAndALineOutsideTheTotal()
    {
        using SpreadsheetDocument doc = Open(Make(Bill(heater: Heater(), car: Car(false))));

        List<Cell> cells = Cells(doc);
        Assert.Contains(cells, c => Text(c) == "Car charging (own agreement)");
        Assert.Equal(2, doc.WorkbookPart!.WorksheetParts.Single().DrawingsPart!.ChartParts.Count());
        List<C.BarChartSeries> series = Series(doc);
        Assert.Equal(3, series.Count); // house + heater, then the car alone
        Assert.Equal(50m, Value(series[^1]));
        Assert.Equal(
            InvoiceMapper.CarColour,
            series[^1].ChartShapeProperties!.Descendants<A.RgbColorModelHex>().Single().Val!.Value);
        Assert.DoesNotContain(series.Take(2), s => Value(s) == 50m);
    }

    [Fact]
    public void CarCountedIn_HasOneChartAndNoOwnLine()
    {
        using SpreadsheetDocument doc = Open(Make(Bill(heater: Heater(), car: Car(true))));

        Assert.DoesNotContain(Cells(doc), c => Text(c) == "Car charging (own agreement)");
        Assert.Single(doc.WorkbookPart!.WorksheetParts.Single().DrawingsPart!.ChartParts);
    }

    // Excel shows a "repair" prompt when the XML breaks the schema (element order, missing parts): check it here.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void File_IsValidAgainstTheOpenXmlSchema(bool withHeater, bool carCounted)
    {
        Features.ElectricityCost.Queries.MonthlyBillResponse bill = withHeater
            ? Bill(status: "Estimate", heater: Heater(), car: Car(carCounted))
            : Bill(setLine: false, complete: false);
        using SpreadsheetDocument doc = Open(Make(bill));

        var errors = new OpenXmlValidator().Validate(doc).ToList();

        Assert.True(errors.Count == 0, string.Join("\n", errors.Select(e => $"{e.Path?.XPath}: {e.Description}")));
    }
}
