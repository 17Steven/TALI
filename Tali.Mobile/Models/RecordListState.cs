using System.Globalization;
using System.Text;

namespace Tali.Mobile.Models;

// Display-only paging: complete datasets remain available to totals and synchronization.
public sealed class RecordListState
{
    public const int PageSize = 20;
    public string Search { get; private set; } = "";
    public string Status { get; private set; } = "";
    public string Category { get; private set; } = "";
    public DateTime? From { get; private set; }
    public DateTime? To { get; private set; }
    public int Page { get; private set; } = 1;
    public int ResultCount { get; private set; }
    public int PageCount => Math.Max(1, (ResultCount + PageSize - 1) / PageSize);
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < PageCount;
    public RecordFilterDraft Draft { get; } = new();
    public bool FiltersExpanded { get; set; }
    public int ActiveFilterCount => (Status.Length > 0 ? 1 : 0) + (Category.Length > 0 ? 1 : 0) + (From.HasValue || To.HasValue ? 1 : 0);
    public bool HasDraftChanges => Draft.Search.Trim() != Search || Draft.Status != Status || Draft.Category != Category ||
        (Draft.UseDates ? Draft.From?.Date : null) != From || (Draft.UseDates ? Draft.To?.Date : null) != To;

    public void Apply(string search = "", string status = "", string category = "", DateTime? from = null, DateTime? to = null)
    {
        Search = search.Trim(); Status = status; Category = category;
        From = from?.Date; To = to?.Date; Page = 1;
        Draft.Search = Search; Draft.Status = Status; Draft.Category = Category;
        Draft.UseDates = From.HasValue || To.HasValue;
        Draft.From = From ?? DateTime.Today.AddMonths(-1); Draft.To = To ?? DateTime.Today;
    }

    public void Clear() => Apply();
    public string? ApplyDraft()
    {
        if (Draft.UseDates && (!Draft.From.HasValue || !Draft.To.HasValue)) return "Selecciona la fecha inicial y la fecha final.";
        if (Draft.UseDates && Draft.From!.Value.Date > Draft.To!.Value.Date) return "La fecha inicial no puede ser posterior a la final.";
        Apply(Draft.Search, Draft.Status, Draft.Category, Draft.UseDates ? Draft.From : null, Draft.UseDates ? Draft.To : null);
        return null;
    }
    public string AppliedSummary(string statusLabel, string categoryLabel, string dateLabel)
    {
        var parts = new List<string>();
        if (Search.Length > 0) parts.Add($"Búsqueda: {Search}");
        if (Status.Length > 0) parts.Add($"{statusLabel}: {Status}");
        if (Category.Length > 0) parts.Add($"{categoryLabel}: {Category}");
        if (From.HasValue || To.HasValue) parts.Add($"{dateLabel}: {From:dd/MM/yyyy} – {To:dd/MM/yyyy}");
        return string.Join(" · ", parts);
    }
    public void Previous() { if (HasPrevious) Page--; }
    public void Next() { if (HasNext) Page++; }

    public IReadOnlyList<T> Select<T>(IEnumerable<T> orderedSource, Func<T, string> text,
        Func<T, string>? status = null, Func<T, string>? category = null, Func<T, DateTime>? date = null)
    {
        var terms = Normalize(Search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var filtered = orderedSource.Where(x =>
            (terms.Length == 0 || terms.All(term => Normalize(text(x)).Contains(term, StringComparison.Ordinal))) &&
            (Status.Length == 0 || status is not null && status(x) == Status) &&
            (Category.Length == 0 || category is not null && category(x) == Category) &&
            (!From.HasValue || date is not null && date(x).Date >= From.Value) &&
            (!To.HasValue || date is not null && date(x).Date <= To.Value)).ToList();
        ResultCount = filtered.Count;
        Page = Math.Clamp(Page, 1, PageCount);
        return filtered.Skip((Page - 1) * PageSize).Take(PageSize).ToList();
    }

    private static string Normalize(string value)
    {
        var normalized = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return string.Concat(normalized.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }
}

public sealed class RecordFilterDraft
{
    public string Search { get; set; } = "";
    public string Status { get; set; } = "";
    public string Category { get; set; } = "";
    public bool UseDates { get; set; }
    public DateTime? From { get; set; } = DateTime.Today.AddMonths(-1);
    public DateTime? To { get; set; } = DateTime.Today;
}
