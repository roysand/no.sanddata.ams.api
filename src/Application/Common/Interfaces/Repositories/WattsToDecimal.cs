using System.Globalization;

namespace Application.Common.Interfaces.Repositories;

/// <summary>
/// Turns the TimescaleDB aggregates' <c>double</c> average watts into a <c>decimal</c> rounded to 15 significant
/// digits. Since .NET 11 a plain <c>(decimal)</c> cast keeps the exact binary value (0.4 becomes
/// 0.4000000000000000222...), which would leak noise digits into kWh sums and API responses.
/// </summary>
internal static class WattsToDecimal
{
    public static decimal Convert(double watts)
    {
        Span<char> buffer = stackalloc char[32];
        watts.TryFormat(buffer, out int written, "G15", CultureInfo.InvariantCulture);
        return decimal.Parse(buffer[..written], NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
