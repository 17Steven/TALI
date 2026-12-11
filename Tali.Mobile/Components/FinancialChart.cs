using Microsoft.Maui.Graphics;
using Tali.Mobile.Models;

namespace Tali.Mobile.Components;

// Native MAUI drawing: no web view, network requests or chart dependency.
public sealed class FinancialChart(IReadOnlyList<FinancialBucket> buckets) : IDrawable
{
    public static readonly Color IncomeColor = Color.FromArgb("#003C72");
    public static readonly Color ExpenseColor = Color.FromArgb("#A33E24");
    public void Draw(ICanvas canvas, RectF bounds)
    {
        if (buckets.Count == 0) return;
        var left = 48f; var right = bounds.Width - 22; var top = 12f; var bottom = bounds.Height - 35;
        var max = Math.Max(1m, buckets.Max(x => Math.Max(x.Income, x.Expenses)));
        canvas.FontSize = 11; canvas.FontColor = Color.FromArgb("#526B82");
        for (var i = 0; i <= 3; i++)
        {
            var y = bottom - (bottom - top) * i / 3;
            canvas.StrokeColor = Color.FromArgb("#D7E7F3"); canvas.StrokeSize = 1;
            canvas.DrawLine(left, y, right, y);
            canvas.DrawString(Compact(max * i / 3), 0, y - 9, left - 8, 18, HorizontalAlignment.Right, VerticalAlignment.Center);
        }
        if (buckets.Count == 1)
        {
            var width = Math.Min(48, (right - left) / 5);
            var center = (left + right) / 2;
            Bar(center - width - 7, buckets[0].Income, IncomeColor);
            Bar(center + 7, buckets[0].Expenses, ExpenseColor);
            void Bar(float x, decimal value, Color color)
            {
                var height = (float)(value / max) * (bottom - top);
                canvas.FillColor = color; canvas.FillRectangle(x, bottom - height, width, height);
            }
        }
        else
        {
            Series(x => x.Income, IncomeColor, false);
            Series(x => x.Expenses, ExpenseColor, true);
            void Series(Func<FinancialBucket, decimal> value, Color color, bool dashed)
            {
                if (!dashed)
                {
                    var area = new PathF();
                    area.MoveTo(X(0), bottom);
                    for (var i = 0; i < buckets.Count; i++) area.LineTo(X(i), Y(value(buckets[i])));
                    area.LineTo(X(buckets.Count - 1), bottom);
                    area.Close();
                    canvas.FillColor = color.WithAlpha(0.08f);
                    canvas.FillPath(area);
                }
                canvas.StrokeColor = color; canvas.StrokeSize = 2.5f;
                canvas.StrokeDashPattern = dashed ? [5, 3] : null;
                for (var i = 1; i < buckets.Count; i++)
                    canvas.DrawLine(X(i - 1), Y(value(buckets[i - 1])), X(i), Y(value(buckets[i])));
                canvas.StrokeDashPattern = null;
                canvas.FillColor = color;
                for (var i = 0; i < buckets.Count; i++)
                    if (value(buckets[i]) != 0) canvas.FillCircle(X(i), Y(value(buckets[i])), 3f);
            }
        }
        foreach (var i in new[] { 0, (buckets.Count - 1) / 2, buckets.Count - 1 }.Distinct())
        {
            canvas.FontColor = Color.FromArgb("#526B82");
            canvas.DrawString(buckets[i].Label, X(i) - 30, bottom + 8, 60, 22, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        float X(int i) => buckets.Count == 1 ? (left + right) / 2 : left + (right - left) * i / (buckets.Count - 1);
        float Y(decimal value) => bottom - (float)(value / max) * (bottom - top);
    }
    private static string Compact(decimal value) => value >= 1000000 ? $"{value / 1000000:0.#} M" : value >= 1000 ? $"{value / 1000:0.#} mil" : $"{value:0.#}";
}
