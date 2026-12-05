using Application.CQRS;
using Domain.Common;

namespace Features.ElectricityCost.Queries;

/// <summary>Whether the averages are per Oslo calendar day or per Oslo calendar month (spec 024).</summary>
public enum PriceGranularity
{
    Day,
    Month,
}

/// <summary>
/// Average prices for a location, one item per Oslo day or calendar month from <paramref name="From"/> to
/// <paramref name="To"/> (both Oslo dates, included, already checked by the validator).
/// </summary>
public record GetPriceAveragesQuery(
    Guid UserId, Guid LocationId, DateTime From, DateTime To, PriceGranularity Granularity)
    : IQuery<Result<PriceAveragesResponse>>;

/// <summary>An hour of a slot and its spot-terms rate in NOK per kWh.</summary>
/// <param name="HourStart">The start of the hour, in UTC.</param>
public record PriceHourResponse(DateTime HourStart, decimal RatePerKwh);

/// <summary>The averages of one Oslo day or calendar month. Amounts are not rounded.</summary>
/// <param name="Start">The first Oslo date of the day or month (always the 1st for a month).</param>
/// <param name="AverageSpotRatePerKwh">
/// The plain average, not weighted by consumption, of the spot-terms rate of every hour in the slot that has one: the
/// same per-hour figure as <see cref="HourPriceResponse.SpotRatePerKwh"/> (spot energy, markup, grid charge, taxes and
/// VAT). Null when no hour has one.
/// </param>
/// <param name="Lowest">The cheapest rated hour; the earliest on a tie. Null when no hour has a rate.</param>
/// <param name="Highest">The dearest rated hour; the earliest on a tie. Null when no hour has a rate.</param>
/// <param name="RatedHours">The hours of the slot that have a spot-terms rate.</param>
/// <param name="Hours">The real number of Oslo hours in the slot (23, 24 or 25 for a day).</param>
/// <param name="AverageNorgesprisRatePerKwh">
/// The plain average of the Norgespris-terms rate over the same rated hours (those that have a spot-terms rate and a
/// Norgespris-terms rate): the rate of a kWh within the Norgespris cap, on the same terms as the spot-terms rate. The
/// same for every location, whatever its consumption, cap or pricing model. Null when no rated hour has one.
/// </param>
public record PriceAverageItemResponse(
    DateOnly Start,
    decimal? AverageSpotRatePerKwh,
    PriceHourResponse? Lowest,
    PriceHourResponse? Highest,
    int RatedHours,
    int Hours,
    decimal? AverageNorgesprisRatePerKwh);

/// <param name="From">The first Oslo date asked for.</param>
/// <param name="To">The last Oslo date asked for.</param>
/// <param name="Granularity">"day" or "month".</param>
/// <param name="PricingModel">The location's enrolled model: "NorgesPris" or "Spot".</param>
/// <param name="Items">One per Oslo day or calendar month in the range, in order, with no gaps.</param>
public record PriceAveragesResponse(
    DateOnly From,
    DateOnly To,
    string Granularity,
    string Zone,
    string PricingModel,
    IReadOnlyList<PriceAverageItemResponse> Items);
