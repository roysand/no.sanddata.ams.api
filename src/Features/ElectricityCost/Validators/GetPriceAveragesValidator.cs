using FastEndpoints;
using Features.ElectricityCost.Endpoints;
using Features.ElectricityCost.Services;
using FluentValidation;

namespace Features.ElectricityCost.Validators;

/// <summary>The price averages request (spec 024, research R5): both dates, their order, the granularity, the limits.</summary>
public class GetPriceAveragesValidator : Validator<GetPriceAveragesRequest>
{
    public const int MaxDays = 400;
    public const int MaxMonths = 36;

    public GetPriceAveragesValidator()
    {
        RuleFor(x => x.From)
            .NotNull()
            .WithMessage("'from' is required")
            .WithErrorCode("Validation.Required");

        RuleFor(x => x.To)
            .NotNull()
            .WithMessage("'to' is required")
            .WithErrorCode("Validation.Required");

        RuleFor(x => x.Granularity)
            .Must(g => IsDay(g) || IsMonth(g))
            .WithMessage("'granularity' must be 'day' or 'month'")
            .WithErrorCode("Validation.InvalidGranularity");

        When(x => x.From is not null && x.To is not null, () =>
        {
            RuleFor(x => x)
                .Must(x => LocalDate(x.To) >= LocalDate(x.From))
                .WithMessage("'to' must not be earlier than 'from'")
                .WithErrorCode("Validation.InvalidRange");

            RuleFor(x => x)
                .Must(x => Days(x) <= MaxDays)
                .When(x => IsDay(x.Granularity) && LocalDate(x.To) >= LocalDate(x.From))
                .WithMessage($"A range by day can cover at most {MaxDays} days")
                .WithErrorCode("Validation.RangeTooLong");

            RuleFor(x => x)
                .Must(x => Months(x) <= MaxMonths)
                .When(x => IsMonth(x.Granularity) && LocalDate(x.To) >= LocalDate(x.From))
                .WithMessage($"A range by month can cover at most {MaxMonths} months")
                .WithErrorCode("Validation.RangeTooLong");
        });
    }

    private static bool IsDay(string? granularity) =>
        string.Equals(granularity, "day", StringComparison.OrdinalIgnoreCase);

    private static bool IsMonth(string? granularity) =>
        string.Equals(granularity, "month", StringComparison.OrdinalIgnoreCase);

    private static DateTime LocalDate(DateTime? value) => CostTime.LocalDate(value!.Value);

    // Both ends included.
    private static int Days(GetPriceAveragesRequest x) => (LocalDate(x.To) - LocalDate(x.From)).Days + 1;

    private static int Months(GetPriceAveragesRequest x)
    {
        DateTime from = LocalDate(x.From);
        DateTime to = LocalDate(x.To);
        return to.Year * 12 + to.Month - (from.Year * 12 + from.Month) + 1;
    }
}
