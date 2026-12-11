using System.Globalization;

namespace Tali.Mobile.Models;

public enum FinancialPeriod { Day, Week, Month, Year, History }
public sealed record FinancialBucket(DateTime Start, DateTime End, string Label, decimal Income, decimal Expenses)
{
    public decimal Balance => Income - Expenses;
}
public sealed record FinancialReport(DateTime Start, DateTime End, decimal Income, decimal Expenses, int Count, IReadOnlyList<FinancialBucket> Buckets)
{
    public decimal Balance => Income - Expenses;
    public static FinancialReport Create(IEnumerable<MovimientoFinanciero> source, FinancialPeriod period, DateTime anchor)
    {
        var culture = CultureInfo.GetCultureInfo("es-CO");
        var active = source.Where(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado" && x.Tipo is "Ingreso" or "Egreso").ToList();
        var start = period switch
        {
            FinancialPeriod.Day => anchor.Date,
            FinancialPeriod.Week => anchor.Date.AddDays(-((int)anchor.DayOfWeek + 6) % 7),
            FinancialPeriod.Month => new DateTime(anchor.Year, anchor.Month, 1),
            FinancialPeriod.Year => new DateTime(anchor.Year, 1, 1),
            _ => new DateTime(active.Count == 0 ? anchor.Year : active.Min(x => x.Fecha.Year), 1, 1)
        };
        var end = period switch
        {
            FinancialPeriod.Day => start.AddDays(1),
            FinancialPeriod.Week => start.AddDays(7),
            FinancialPeriod.Month => start.AddMonths(1),
            FinancialPeriod.Year => start.AddYears(1),
            _ => new DateTime(active.Count == 0 ? anchor.Year : active.Max(x => x.Fecha.Year), 1, 1).AddYears(1)
        };
        var rows = active.Where(x => x.Fecha.Date >= start && x.Fecha.Date < end).ToList();
        var buckets = new List<FinancialBucket>();
        for (var date = start; date < end;)
        {
            var next = period switch { FinancialPeriod.Year => date.AddMonths(1), FinancialPeriod.History => date.AddYears(1), _ => date.AddDays(1) };
            var group = rows.Where(x => x.Fecha.Date >= date && x.Fecha.Date < next).ToList();
            var label = period switch { FinancialPeriod.Year => date.ToString("MMM", culture), FinancialPeriod.History => date.Year.ToString(), _ => date.ToString("dd MMM", culture) };
            buckets.Add(new(date, next, label, group.Where(x => x.Tipo == "Ingreso").Sum(x => x.Monto), group.Where(x => x.Tipo == "Egreso").Sum(x => x.Monto)));
            date = next;
        }
        return new(start, end, buckets.Sum(x => x.Income), buckets.Sum(x => x.Expenses), rows.Count, buckets);
    }
}
