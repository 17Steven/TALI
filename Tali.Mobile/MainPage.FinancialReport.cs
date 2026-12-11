using Tali.Mobile.Models;
using Tali.Mobile.Components;

namespace Tali.Mobile;

public sealed partial class MainPage
{
    private FinancialPeriod _financialPeriod = FinancialPeriod.Month;
    private DateTime _financialAnchor = DateTime.Today;
    private bool _financialDetail;

    private View MonthlyFinancialCards()
    {
        // The dashboard always shows this month, independently of the detail filters.
        var month = FinancialReport.Create(Data.Movimientos, FinancialPeriod.Month, DateTime.Today);
        var cards = new Grid { ColumnDefinitions = Columns(GridLength.Star, GridLength.Star), ColumnSpacing = 10 };
        cards.Add(Entry("Ingresos", month.Income).Column(0));
        cards.Add(Entry("Egresos", month.Expenses).Column(1));
        return new VerticalStackLayout { Spacing = 10, Children = { H2("Este mes"), cards } };

        View Entry(string title, decimal value)
        {
            var card = Kpi(title, Money(value), DateTime.Today.ToString("MMMM yyyy", _co));
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await CustomerActionAsync(async () =>
            {
                _financialPeriod = FinancialPeriod.Month;
                _financialAnchor = DateTime.Today;
                _financialDetail = false;
                await RefreshContentAsync("Termómetro", resetScroll: true);
            });
            card.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(card, $"{title} de este mes: {Money(value)}. Ver termómetro del negocio");
            SemanticProperties.SetHint(card, "Toca para consultar el gráfico y otros períodos");
            var border = (Border)card;
            var content = border.Content!;
            border.Content = new Grid { ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto), ColumnSpacing = 4,
                Children = { content, Icon(FontAwesomeGlyphs.ChevronRight, _secondary, 12).Column(1) } };
            return card;
        }
    }

    private View FinancialReportView()
    {
        var report = FinancialReport.Create(Data.Movimientos, _financialPeriod, _financialAnchor);
        var root = new VerticalStackLayout { Spacing = 16 };
        var tabs = new HorizontalStackLayout { Spacing = 6 };
        var labels = new[] { "Día", "Semana", "Mes", "Año", "Historial" };
        for (var i = 0; i < labels.Length; i++)
        {
            var selected = (FinancialPeriod)i;
            var tab = ReportButton(labels[i], async () =>
            {
                _financialPeriod = selected;
                await RefreshContentAsync(resetScroll: true);
            }, _financialPeriod == selected);
            SemanticProperties.SetDescription(tab, labels[i] + (_financialPeriod == selected ? ", seleccionado" : ""));
            tabs.Add(tab);
        }
        root.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = tabs });

        var period = new VerticalStackLayout { Spacing = 4 };
        var title = _financialPeriod switch
        {
            FinancialPeriod.Day => report.Start.ToString("d 'de' MMMM", _co),
            FinancialPeriod.Month => _co.TextInfo.ToTitleCase(report.Start.ToString("MMMM yyyy", _co)),
            FinancialPeriod.Year => report.Start.Year.ToString(),
            FinancialPeriod.History => "Todo el historial",
            _ => $"{report.Start.ToString("dd MMM", _co)} — {report.End.AddDays(-1).ToString("dd MMM", _co)}"
        };
        var heading = H2(title);
        heading.HorizontalTextAlignment = TextAlignment.Center;
        period.Add(heading);
        var range = P($"{report.Start:dd/MM/yyyy} — {report.End.AddDays(-1):dd/MM/yyyy}");
        range.HorizontalTextAlignment = TextAlignment.Center;
        period.Add(range);
        if (_financialPeriod != FinancialPeriod.History)
        {
            var navigation = new Grid { ColumnDefinitions = Columns(48, GridLength.Star, 48), ColumnSpacing = 8 };
            var previous = IconButton(FontAwesomeGlyphs.ChevronLeft, _primary, _soft, 48, () => ShiftFinancialPeriod(-1));
            var next = IconButton(FontAwesomeGlyphs.ChevronRight, _primary, _soft, 48, () => ShiftFinancialPeriod(1));
            SemanticProperties.SetDescription(previous, "Período anterior");
            SemanticProperties.SetDescription(next, "Período siguiente");
            navigation.Add(previous.Column(0)); navigation.Add(period.Column(1)); navigation.Add(next.Column(2));
            root.Add(navigation);
            var date = new DatePicker { Date = _financialAnchor, Format = "dd/MM/yyyy", MinimumDate = new(1900, 1, 1), MaximumDate = new(2100, 12, 31), TextColor = _primary, FontSize = 13, MinimumHeightRequest = 48 };
            SemanticProperties.SetDescription(date, "Elegir fecha del período");
            date.DateSelected += async (_, e) => { _financialAnchor = e.NewDate ?? DateTime.Today; await CustomerActionAsync(() => RefreshContentAsync()); };
            var dates = new Grid { ColumnDefinitions = Columns(GridLength.Auto, GridLength.Star, GridLength.Auto), ColumnSpacing = 8 };
            dates.Add(Icon(FontAwesomeGlyphs.Calendar, _secondary, 16));
            dates.Add(date.Column(1));
            dates.Add(ReportButton("Ir al actual", async () => { _financialAnchor = DateTime.Today; await RefreshContentAsync(); }).Column(2));
            root.Add(dates);
        }
        else root.Add(period);

        var summary = new VerticalStackLayout { Spacing = 12 };
        summary.Add(new Label { Text = "Balance del período", TextColor = Colors.White, FontSize = 14 });
        summary.Add(new Label { Text = Money(report.Balance), TextColor = Colors.White, FontSize = 32, FontAttributes = FontAttributes.Bold });
        summary.Add(new BoxView { Color = _secondary, HeightRequest = 1 });
        var amounts = new Grid { ColumnDefinitions = Columns(GridLength.Star, GridLength.Star), ColumnSpacing = 16 };
        amounts.Add(Amount("Ingresos", report.Income).Column(0));
        amounts.Add(Amount("Egresos", report.Expenses).Column(1));
        summary.Add(amounts);
        summary.Add(new Label { Text = report.Count == 1 ? "1 movimiento registrado" : $"{report.Count} movimientos registrados", TextColor = Color.FromArgb("#D6E8F6"), FontSize = 12 });
        root.Add(Card(summary, _primary));

        var graph = new VerticalStackLayout { Spacing = 12 };
        graph.Add(H2("Ingresos y egresos"));
        var legend = new HorizontalStackLayout { Spacing = 18 };
        legend.Add(Legend("Ingresos", FinancialChart.IncomeColor));
        legend.Add(Legend("Egresos", FinancialChart.ExpenseColor));
        graph.Add(legend);
        if (report.Count == 0)
        {
            graph.Add(new Label { Text = "Sin movimientos en este período", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = _text, Margin = new Thickness(0, 20, 0, 0) });
            graph.Add(P("Elige otra fecha para consultar la actividad de tu negocio."));
        }
        else
        {
            var chart = new GraphicsView { Drawable = new FinancialChart(report.Buckets), HeightRequest = 210, InputTransparent = true };
            SemanticProperties.SetDescription(chart, $"Ingresos {Money(report.Income)}, egresos {Money(report.Expenses)}. Consulta los valores en el detalle por fecha.");
            graph.Add(chart);
        }
        graph.Add(P($"Valores en {Data.Config.Moneda} · " + (_financialPeriod switch { FinancialPeriod.Year => "Por mes", FinancialPeriod.History => "Por año", _ => "Por día" })));
        root.Add(Card(graph));

        var health = report.Income <= 0 ? 0 : Math.Clamp((double)(report.Balance / report.Income), 0, 1);
        var reading = new VerticalStackLayout { Spacing = 8 };
        reading.Add(H2("¿Cómo va tu negocio?"));
        reading.Add(P(report.Count == 0 ? "Aún no hay actividad para evaluar este período."
            : report.Income <= 0 ? "No hay ingresos para calcular cuánto queda después de los egresos."
            : report.Balance < 0 ? "Los egresos superan los ingresos de este período."
            : $"Conservas el {health:P0} de tus ingresos después de los egresos."));
        if (report.Income > 0) reading.Add(new ProgressBar { Progress = health, ProgressColor = _primary, BackgroundColor = _border, HeightRequest = 8 });
        reading.Add(P("El balance es ingresos menos egresos; no representa el saldo bancario."));
        root.Add(Card(reading, _soft));

        if (report.Count > 0)
        {
            root.Add(OutlineButton(_financialDetail ? "Ver menos detalle" : "Ver detalle por fecha", async () => { _financialDetail = !_financialDetail; await RefreshContentAsync(); }));
            if (_financialDetail)
            {
                var detail = new VerticalStackLayout { Spacing = 12 };
                detail.Add(H2("Detalle por fecha"));
                foreach (var bucket in report.Buckets)
                {
                    detail.Add(new BoxView { HeightRequest = 1, Color = _border });
                    detail.Add(new Label { Text = bucket.Label, TextColor = _text, FontAttributes = FontAttributes.Bold, FontSize = 14 });
                    var row = new Grid { ColumnDefinitions = Columns(GridLength.Star, GridLength.Star), ColumnSpacing = 8 };
                    row.Add(SummaryValue("Ingresos", Money(bucket.Income), FinancialChart.IncomeColor));
                    row.Add(SummaryValue("Egresos", Money(bucket.Expenses), FinancialChart.ExpenseColor).Column(1));
                    detail.Add(row);
                    detail.Add(P($"Balance {Money(bucket.Balance)}"));
                }
                root.Add(Card(detail));
            }
        }
        root.Add(P("Según la fecha de cada movimiento. No incluye anulados ni eliminados."));
        root.Add(OutlineButton("Volver a reportes", () => RefreshContentAsync("Reportes", resetScroll: true)));
        return root;

        View Amount(string label, decimal value) => new VerticalStackLayout { Spacing = 4, Children = {
            new Label { Text = label, FontSize = 13, TextColor = Color.FromArgb("#D6E8F6") },
            new Label { Text = Money(value), FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White } } };
        View Legend(string label, Color color) => new HorizontalStackLayout { Spacing = 6, Children = {
            new BoxView { Color = color, WidthRequest = 16, HeightRequest = 4, VerticalOptions = LayoutOptions.Center },
            new Label { Text = label, TextColor = _muted, FontSize = 12 } } };
    }

    private Button ReportButton(string text, Func<Task> action, bool selected = false)
    {
        // Reading filters are available to every role, including viewers.
        var button = new Button { Text = text, FontSize = 13, FontAttributes = FontAttributes.Bold, Padding = new Thickness(13, 8),
            CornerRadius = 16, BackgroundColor = selected ? _primary : _soft, TextColor = selected ? Colors.White : _primary, MinimumHeightRequest = 48 };
        button.Clicked += async (_, _) => await CustomerActionAsync(action);
        return button;
    }

    private Task ShiftFinancialPeriod(int direction)
    {
        var next = _financialPeriod switch { FinancialPeriod.Day => _financialAnchor.AddDays(direction), FinancialPeriod.Week => _financialAnchor.AddDays(7 * direction), FinancialPeriod.Month => _financialAnchor.AddMonths(direction), _ => _financialAnchor.AddYears(direction) };
        if (next.Year is >= 1900 and <= 2100) _financialAnchor = next;
        return RefreshContentAsync();
    }
}
