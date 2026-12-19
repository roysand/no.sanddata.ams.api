using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using A = DocumentFormat.OpenXml.Drawing;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;

namespace Features.ElectricityCost.Services;

/// <summary>
/// Draws an <see cref="InvoiceModel"/> as one .xlsx sheet with native bar charts (spec 026). It decides nothing about
/// what is in the household: that is the mapper's. Amounts are numeric cells; an amount that is unknown is text.
/// </summary>
public static class InvoiceWorkbookWriter
{
    public const string SheetName = "Invoice";
    public const string NotSet = "not set";
    public const string NotPriced = "not priced";

    // Cell formats, in the order of the stylesheet below.
    private const uint Plain = 0, Bold = 1, Amount = 2, AmountBold = 3, Quantity = 4, Percent = 5, Title = 6, HeaderStyle = 7;

    private const int LastColumn = 10;

    public static byte[] Write(InvoiceModel model)
    {
        using var stream = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            WorkbookPart workbookPart = doc.AddWorkbookPart();
            workbookPart.Workbook = new Workbook(new Sheets());
            workbookPart.AddNewPart<WorkbookStylesPart>().Stylesheet = BuildStylesheet();

            WorksheetPart sheetPart = workbookPart.AddNewPart<WorksheetPart>();
            workbookPart.Workbook.GetFirstChild<Sheets>()!.Append(new Sheet
            {
                Id = workbookPart.GetIdOfPart(sheetPart),
                SheetId = 1,
                Name = SheetName,
            });

            var sheetData = new SheetData();
            List<ChartSpec> charts = Fill(sheetData, model);

            var worksheet = new Worksheet(
                new Columns(
                    new Column { Min = 1, Max = 1, Width = 36, CustomWidth = true },
                    new Column { Min = 2, Max = LastColumn, Width = 15, CustomWidth = true }),
                sheetData);
            sheetPart.Worksheet = worksheet;

            if (charts.Count > 0)
            {
                AddCharts(sheetPart, worksheet, charts, sheetData.Elements<Row>().Count());
            }

            sheetPart.Worksheet.Save();
            workbookPart.Workbook.Save();
        }

        return stream.ToArray();
    }

    // One chart: its title and the summary rows (1-based) whose cost cell is a bar, with the category header row.
    private sealed record ChartSpec(string Title, int CategoryRow, IReadOnlyList<(InvoiceCostType Type, int Row)> Bars);

    private static List<ChartSpec> Fill(SheetData sheetData, InvoiceModel model)
    {
        var rows = new RowWriter(sheetData);

        rows.Text(1, "Faktura – strømforbruk", Title);
        rows.Next();
        rows.Text(1, "Location", Bold);
        rows.Text(2, model.LocationName);
        rows.Next();
        rows.Text(1, "Month", Bold);
        rows.Text(2, model.Month);
        rows.Next();
        rows.Text(1, "Status", Bold);
        rows.Text(2, model.Status == "Final" ? "Final" : "Estimate (the month is not over)");
        rows.Next();
        rows.Text(1, "Pricing model", Bold);
        rows.Text(2, model.PricingModel);
        rows.Next();
        rows.Text(1, "Made on", Bold);
        rows.Text(2, model.MadeOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        rows.Next();
        if (!model.IsComplete)
        {
            rows.Text(1, "The total is incomplete: a line is not set or some hours could not be priced.", Bold);
            rows.Next();
        }

        rows.Next();

        foreach (InvoicePart part in model.Parts)
        {
            rows.Header(["", "Unit", "Quantity", "Unit price", "VAT", "Excl. VAT", "VAT amount", "Amount", "So far", "Projected"],
                part.Name);
            rows.Next();
            foreach (InvoiceLine line in part.Lines)
            {
                rows.Text(1, line.Label);
                rows.Text(2, line.Unit);
                rows.Number(3, line.Quantity, Quantity);
                rows.AmountOrText(4, line.UnitPrice, line.Set, Amount);
                rows.Number(5, line.VatRate, Percent);
                rows.AmountOrText(6, line.AmountExclVat, line.Set, Amount);
                rows.AmountOrText(7, line.Vat, line.Set, Amount);
                rows.AmountOrText(8, line.Amount, line.Set, Amount);
                rows.AmountOrText(9, line.SoFar, line.Set, Amount);
                rows.AmountOrText(10, line.Projected, line.Set, Amount);
                rows.Next();
            }

            rows.Text(1, $"Sum {part.Name}", Bold);
            rows.Number(6, part.AmountExclVat, AmountBold);
            rows.Number(7, part.Vat, AmountBold);
            rows.Number(8, part.Amount, AmountBold);
            rows.Number(9, part.SoFar, AmountBold);
            rows.Number(10, part.Projected, AmountBold);
            rows.Next();
            rows.Next();
        }

        rows.Text(1, "Total", Bold);
        rows.Number(6, model.Total.AmountExclVat, AmountBold);
        rows.Number(7, model.Total.Vat, AmountBold);
        rows.Number(8, model.Total.Amount, AmountBold);
        rows.Number(9, model.Total.SoFar, AmountBold);
        rows.Number(10, model.Total.Projected, AmountBold);
        rows.Next();
        rows.Next();

        // The cost per type, so far, including VAT: what the chart draws.
        rows.Header(["Cost per type (so far, incl. VAT)", "kWh", "Cost (NOK)"]);
        int categoryRow = rows.Current;
        rows.Next();
        var bars = new List<(InvoiceCostType, int)>();
        foreach (InvoiceCostType type in model.HouseholdTypes)
        {
            rows.Text(1, type.Label);
            rows.Number(2, type.Kwh, Quantity);
            rows.AmountOrText(3, type.Cost, true, Amount, NotPriced);
            if (type.Cost is not null)
            {
                bars.Add((type, rows.Current));
            }

            rows.Next();
        }

        rows.Text(1, "Household total", Bold);
        rows.AmountOrText(3, model.HouseholdTotal, true, AmountBold, NotPriced);
        if (!model.HouseholdComplete)
        {
            rows.Text(4, "incomplete: a type is not priced");
        }

        rows.Next();

        var charts = new List<ChartSpec>();
        if (bars.Count > 0)
        {
            charts.Add(new ChartSpec("Cost per type (NOK)", categoryRow, bars));
        }

        if (model.OwnCar is { } car)
        {
            rows.Next();
            rows.Text(1, "Car charging (own agreement)", Bold);
            rows.Number(2, car.Kwh, Quantity);
            rows.AmountOrText(3, car.Cost, true, Amount, NotPriced);
            int carRow = rows.Current;
            rows.Text(4, "not part of the household total");
            rows.Next();
            if (car.Cost is not null)
            {
                charts.Add(new ChartSpec("Car charging (NOK)", categoryRow, [(car, carRow)]));
            }
        }

        rows.Next();
        return charts;
    }

    private sealed class RowWriter(SheetData sheetData)
    {
        private Row _row = new() { RowIndex = 1 };

        public int Current => (int)_row.RowIndex!.Value;

        public void Next()
        {
            sheetData.Append(_row);
            _row = new Row { RowIndex = (uint)(Current + 1) };
        }

        public void Text(int column, string text, uint style = Plain) =>
            _row.Append(new Cell
            {
                CellReference = Ref(column, Current),
                DataType = CellValues.InlineString,
                StyleIndex = style,
                InlineString = new InlineString(new Text(text) { Space = SpaceProcessingModeValues.Preserve }),
            });

        public void Number(int column, decimal value, uint style) =>
            _row.Append(new Cell
            {
                CellReference = Ref(column, Current),
                DataType = CellValues.Number,
                StyleIndex = style,
                CellValue = new CellValue(value.ToString(CultureInfo.InvariantCulture)),
            });

        public void AmountOrText(int column, decimal? value, bool known, uint style, string text = NotSet)
        {
            if (value is { } v && known)
            {
                Number(column, v, style);
            }
            else
            {
                Text(column, text);
            }
        }

        public void Header(string[] titles, string? firstTitle = null)
        {
            for (int i = 0; i < titles.Length; i++)
            {
                Text(i + 1, i == 0 && firstTitle is not null ? firstTitle : titles[i], HeaderStyle);
            }
        }
    }

    private static string Ref(int column, int row) => $"{(char)('A' + column - 1)}{row}";

    private static Stylesheet BuildStylesheet() =>
        new(
            new NumberingFormats(
                new NumberingFormat { NumberFormatId = 164, FormatCode = "#,##0.00" },
                new NumberingFormat { NumberFormatId = 165, FormatCode = "#,##0.000" }),
            new Fonts(
                new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
                new Font(new Bold(), new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
                new Font(new Bold(), new FontSize { Val = 16 }, new FontName { Val = "Calibri" })),
            new Fills(
                new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                new Fill(new PatternFill(new ForegroundColor { Rgb = "FFD9E1F2" }) { PatternType = PatternValues.Solid })),
            new Borders(new Border()),
            new CellStyleFormats(new CellFormat()),
            new CellFormats(
                new CellFormat(),
                new CellFormat { FontId = 1, ApplyFont = true },
                new CellFormat { NumberFormatId = 164, ApplyNumberFormat = true },
                new CellFormat { NumberFormatId = 164, FontId = 1, ApplyNumberFormat = true, ApplyFont = true },
                new CellFormat { NumberFormatId = 165, ApplyNumberFormat = true },
                new CellFormat { NumberFormatId = 9, ApplyNumberFormat = true },
                new CellFormat { FontId = 2, ApplyFont = true },
                new CellFormat { FontId = 1, FillId = 2, ApplyFont = true, ApplyFill = true }));

    private static void AddCharts(WorksheetPart sheetPart, Worksheet worksheet, List<ChartSpec> charts, int rowCount)
    {
        DrawingsPart drawingsPart = sheetPart.AddNewPart<DrawingsPart>();
        var drawing = new Xdr.WorksheetDrawing();

        for (int i = 0; i < charts.Count; i++)
        {
            ChartPart chartPart = drawingsPart.AddNewPart<ChartPart>();
            chartPart.ChartSpace = BuildChart(charts[i]);
            chartPart.ChartSpace.Save();

            int fromColumn = i * 5;
            int fromRow = rowCount + 1;
            drawing.Append(new Xdr.TwoCellAnchor(
                new Xdr.FromMarker(
                    new Xdr.ColumnId(fromColumn.ToString(CultureInfo.InvariantCulture)),
                    new Xdr.ColumnOffset("0"),
                    new Xdr.RowId(fromRow.ToString(CultureInfo.InvariantCulture)),
                    new Xdr.RowOffset("0")),
                new Xdr.ToMarker(
                    new Xdr.ColumnId((fromColumn + 5).ToString(CultureInfo.InvariantCulture)),
                    new Xdr.ColumnOffset("0"),
                    new Xdr.RowId((fromRow + 18).ToString(CultureInfo.InvariantCulture)),
                    new Xdr.RowOffset("0")),
                new Xdr.GraphicFrame(
                    new Xdr.NonVisualGraphicFrameProperties(
                        new Xdr.NonVisualDrawingProperties { Id = (uint)(i + 2), Name = $"Chart {i + 1}" },
                        new Xdr.NonVisualGraphicFrameDrawingProperties()),
                    new Xdr.Transform(
                        new A.Offset { X = 0, Y = 0 },
                        new A.Extents { Cx = 0, Cy = 0 }),
                    new A.Graphic(new A.GraphicData(
                            new C.ChartReference { Id = drawingsPart.GetIdOfPart(chartPart) })
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/chart" })),
                new Xdr.ClientData()));
        }

        drawingsPart.WorksheetDrawing = drawing;
        drawingsPart.WorksheetDrawing.Save();
        worksheet.Append(new Drawing { Id = sheetPart.GetIdOfPart(drawingsPart) });
    }

    private static C.ChartSpace BuildChart(ChartSpec spec)
    {
        var barChart = new C.BarChart(
            new C.BarDirection { Val = C.BarDirectionValues.Column },
            new C.BarGrouping { Val = C.BarGroupingValues.Clustered },
            new C.VaryColors { Val = false });

        uint index = 0;
        foreach ((InvoiceCostType type, int row) in spec.Bars)
        {
            barChart.Append(new C.BarChartSeries(
                new C.Index { Val = index },
                new C.Order { Val = index },
                new C.SeriesText(new C.StringReference(
                    new C.Formula($"{SheetName}!$A${row}"),
                    StringCache(type.Label))),
                new C.ShapeProperties(new A.SolidFill(new A.RgbColorModelHex { Val = type.Colour })),
                new C.InvertIfNegative { Val = false },
                new C.DataLabels(
                    new C.NumberingFormat { FormatCode = "#,##0.00", SourceLinked = false },
                    new C.ShowLegendKey { Val = false },
                    new C.ShowValue { Val = true },
                    new C.ShowCategoryName { Val = false },
                    new C.ShowSeriesName { Val = false },
                    new C.ShowPercent { Val = false },
                    new C.ShowBubbleSize { Val = false }),
                new C.CategoryAxisData(new C.StringReference(
                    new C.Formula($"{SheetName}!$C${spec.CategoryRow}"),
                    StringCache("Cost (NOK)"))),
                new C.Values(new C.NumberReference(
                    new C.Formula($"{SheetName}!$C${row}"),
                    new C.NumberingCache(
                        new C.FormatCode("#,##0.00"),
                        new C.PointCount { Val = 1 },
                        new C.NumericPoint(new C.NumericValue(
                            type.Cost!.Value.ToString(CultureInfo.InvariantCulture)))
                        { Index = 0 })))));
            index++;
        }

        barChart.Append(
            new C.GapWidth { Val = 80 },
            new C.AxisId { Val = 111111 },
            new C.AxisId { Val = 222222 });

        return new C.ChartSpace(
            new C.RoundedCorners { Val = false },
            new C.Chart(
                ChartTitle(spec.Title),
                new C.AutoTitleDeleted { Val = false },
                new C.PlotArea(
                    new C.Layout(),
                    barChart,
                    new C.CategoryAxis(
                        new C.AxisId { Val = 111111 },
                        new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
                        new C.Delete { Val = false },
                        new C.AxisPosition { Val = C.AxisPositionValues.Bottom },
                        new C.MajorTickMark { Val = C.TickMarkValues.None },
                        new C.MinorTickMark { Val = C.TickMarkValues.None },
                        new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo },
                        new C.CrossingAxis { Val = 222222 },
                        new C.Crosses { Val = C.CrossesValues.AutoZero },
                        new C.AutoLabeled { Val = true },
                        new C.LabelAlignment { Val = C.LabelAlignmentValues.Center },
                        new C.LabelOffset { Val = 100 }),
                    new C.ValueAxis(
                        new C.AxisId { Val = 222222 },
                        new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
                        new C.Delete { Val = false },
                        new C.AxisPosition { Val = C.AxisPositionValues.Left },
                        new C.MajorGridlines(),
                        ChartTitle("NOK"),
                        new C.NumberingFormat { FormatCode = "#,##0", SourceLinked = false },
                        new C.MajorTickMark { Val = C.TickMarkValues.Outside },
                        new C.MinorTickMark { Val = C.TickMarkValues.None },
                        new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo },
                        new C.CrossingAxis { Val = 111111 },
                        new C.Crosses { Val = C.CrossesValues.AutoZero },
                        new C.CrossBetween { Val = C.CrossBetweenValues.Between })),
                new C.Legend(
                    new C.LegendPosition { Val = C.LegendPositionValues.Right },
                    new C.Overlay { Val = false }),
                new C.PlotVisibleOnly { Val = true }));
    }

    private static C.Title ChartTitle(string text) =>
        new(
            new C.ChartText(new C.RichText(
                new A.BodyProperties(),
                new A.ListStyle(),
                new A.Paragraph(new A.Run(new A.Text(text))))),
            new C.Overlay { Val = false });

    private static C.StringCache StringCache(string value) =>
        new(new C.PointCount { Val = 1 }, new C.StringPoint(new C.NumericValue(value)) { Index = 0 });
}
