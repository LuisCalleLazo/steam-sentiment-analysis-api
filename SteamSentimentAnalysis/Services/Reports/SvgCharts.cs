using System.Globalization;
using System.Security;
using System.Text;

namespace SteamSentimentAnalysis.Services.Reports;

/// <summary>
/// Generador de gráficos vectoriales (SVG) para los reportes PDF. QuestPDF los dibuja como
/// vectores, por lo que se mantienen nítidos a cualquier zoom o resolución de impresión.
/// Convenciones: marcas finas, separación de 1,5 pt entre segmentos, rejilla y ejes en
/// trazo fino y recesivo, texto en tonos de tinta (nunca en el color de la serie).
/// </summary>
public static class SvgCharts
{
  public sealed record Series(string Name, string Color, IReadOnlyList<double> Values);
  public sealed record Segment(string Label, double Value, string Color);

  private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
  private const string Font = "Lato";

  // ── Barra segmentada 100 % (parte del todo, ≤ 6 categorías) ──────────────
  public static string SegmentedBar(IReadOnlyList<Segment> segments, double width = 500)
  {
    const double barY = 8, barH = 26, legendY = 56;
    var height = 84.0;
    var sb = Begin(width, height);
    var total = segments.Sum(s => s.Value);

    if (total <= 0)
      return Empty(sb, width, height);

    var x = 0.0;
    var visible = segments.Where(s => s.Value > 0).ToList();
    for (var i = 0; i < visible.Count; i++)
    {
      var s = visible[i];
      var w = s.Value / total * width;
      var gap = i < visible.Count - 1 ? 1.5 : 0;
      Rect(sb, x, barY, Math.Max(0, w - gap), barH, s.Color, i == 0 ? 3 : 0);

      var pct = s.Value / total;
      if (w > 38)
        Text(sb, x + (w - gap) / 2, barY + barH / 2 + 3.5, Pct(pct), 9,
          IsLight(s.Color) ? "#0b0b0b" : "#ffffff", "middle", bold: true);
      x += w;
    }

    // Leyenda con valores (la identidad nunca depende solo del color).
    var colW = width / Math.Max(1, segments.Count);
    for (var i = 0; i < segments.Count; i++)
    {
      var s = segments[i];
      var lx = i * colW;
      Rect(sb, lx, legendY - 8, 9, 9, s.Color, 2);
      Text(sb, lx + 13, legendY, s.Label, 9, "#0b0b0b");
      Text(sb, lx + 13, legendY + 13,
        $"{s.Value.ToString("N0", Es)} ({Pct(s.Value / total)})", 8.5, "#52514e");
    }

    return End(sb);
  }

  // ── Columnas apiladas (evolución temporal) ──────────────────────────────
  public static string StackedColumns(
    IReadOnlyList<string> categories, IReadOnlyList<Series> series,
    double width = 500, double height = 220, string yTitle = "")
  {
    var sb = Begin(width, height);
    if (categories.Count == 0) return Empty(sb, width, height);

    var totals = categories.Select((_, i) => series.Sum(s => s.Values[i])).ToList();
    var plot = new Plot(38, 26, width - 6, height - 30);
    var max = NiceMax(totals.Max());

    Legend(sb, series.Select(s => (s.Name, s.Color)).ToList(), plot.Left, 10);
    YAxis(sb, plot, 0, max, v => v.ToString("N0", Es), yTitle);

    var step = plot.Width / categories.Count;
    var barW = Math.Max(1.5, Math.Min(28, step * 0.72));
    for (var i = 0; i < categories.Count; i++)
    {
      var cx = plot.Left + step * i + step / 2;
      var y = plot.Bottom;
      var drawn = series.Where(s => s.Values[i] > 0).ToList();
      for (var k = 0; k < drawn.Count; k++)
      {
        var h = drawn[k].Values[i] / max * plot.Height;
        var gap = k < drawn.Count - 1 && h > 2 ? 1 : 0;
        Rect(sb, cx - barW / 2, y - h, barW, Math.Max(0, h - gap), drawn[k].Color,
          k == drawn.Count - 1 ? Math.Min(2, barW / 3) : 0);
        y -= h;
      }
    }

    XLabels(sb, plot, categories, step);
    return End(sb);
  }

  // ── Línea (porcentaje en el tiempo) ──────────────────────────────────────
  public static string Line(
    IReadOnlyList<string> categories, IReadOnlyList<double?> values, string color,
    double yMin, double yMax, Func<double, string> format,
    double width = 500, double height = 180, string yTitle = "")
  {
    var sb = Begin(width, height);
    if (categories.Count == 0 || values.All(v => v is null)) return Empty(sb, width, height);

    var plot = new Plot(38, 12, width - 10, height - 30);
    YAxis(sb, plot, yMin, yMax, format, yTitle);
    var step = plot.Width / categories.Count;

    double X(int i) => plot.Left + step * i + step / 2;
    double Y(double v) => plot.Bottom - (v - yMin) / (yMax - yMin) * plot.Height;

    // Se interrumpe la línea en los periodos sin datos en lugar de inventar valores.
    var path = new StringBuilder();
    var penDown = false;
    for (var i = 0; i < values.Count; i++)
    {
      if (values[i] is not { } v) { penDown = false; continue; }
      path.Append(penDown ? " L" : " M").Append(F(X(i))).Append(' ').Append(F(Y(v)));
      penDown = true;
    }
    sb.Append($"<path d=\"{path}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"2\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/>");

    if (categories.Count <= 40)
      for (var i = 0; i < values.Count; i++)
        if (values[i] is { } v)
          sb.Append($"<circle cx=\"{F(X(i))}\" cy=\"{F(Y(v))}\" r=\"2.6\" fill=\"{color}\" stroke=\"#ffffff\" stroke-width=\"1.2\"/>");

    // Etiqueta directa solo en el último punto.
    var last = values.Select((v, i) => (v, i)).LastOrDefault(p => p.v.HasValue);
    if (last.v.HasValue)
      Text(sb, Math.Min(X(last.i), plot.Right - 2), Y(last.v.Value) - 7, format(last.v.Value), 8.5,
        "#0b0b0b", "end", bold: true);

    XLabels(sb, plot, categories, step);
    return End(sb);
  }

  // ── Barras horizontales apiladas al 100 % (comparativas) ─────────────────
  public static string Stacked100Rows(
    IReadOnlyList<string> rows, IReadOnlyList<Series> series, IReadOnlyList<string>? rowNotes = null,
    double width = 500)
  {
    const double rowH = 18, rowGap = 10, top = 26, labelW = 120, noteW = 52;
    var height = top + rows.Count * (rowH + rowGap) + 4;
    var sb = Begin(width, height);
    Legend(sb, series.Select(s => (s.Name, s.Color)).ToList(), labelW, 10);

    var barW = width - labelW - noteW;
    for (var r = 0; r < rows.Count; r++)
    {
      var y = top + r * (rowH + rowGap);
      Text(sb, labelW - 8, y + rowH / 2 + 3.5, rows[r], 9, "#0b0b0b", "end");
      var total = series.Sum(s => s.Values[r]);

      if (total <= 0)
      {
        Rect(sb, labelW, y, barW, rowH, "#f0efec", 2);
        Text(sb, labelW + 6, y + rowH / 2 + 3.5, "Sin datos", 8, "#898781");
      }
      else
      {
        var x = labelW;
        var drawn = series.Where(s => s.Values[r] > 0).ToList();
        for (var k = 0; k < drawn.Count; k++)
        {
          var w = drawn[k].Values[r] / total * barW;
          var gap = k < drawn.Count - 1 ? 1.5 : 0;
          Rect(sb, x, y, Math.Max(0, w - gap), rowH, drawn[k].Color, 0);
          if (w > 34)
            Text(sb, x + (w - gap) / 2, y + rowH / 2 + 3.2, Pct(drawn[k].Values[r] / total), 8,
              IsLight(drawn[k].Color) ? "#0b0b0b" : "#ffffff", "middle");
          x += w;
        }
      }

      if (rowNotes is not null && r < rowNotes.Count)
        Text(sb, width - 2, y + rowH / 2 + 3.5, rowNotes[r], 8.5, "#52514e", "end");
    }

    return End(sb);
  }

  // ── Columnas simples con color por barra (histogramas) ──────────────────
  public static string Columns(
    IReadOnlyList<string> categories, IReadOnlyList<double> values, IReadOnlyList<string> colors,
    double width = 500, double height = 200, string yTitle = "", Func<double, string>? format = null)
  {
    var sb = Begin(width, height);
    if (categories.Count == 0 || values.All(v => v <= 0)) return Empty(sb, width, height);

    format ??= v => v.ToString("N0", Es);
    var plot = new Plot(38, 14, width - 6, height - 30);
    var max = NiceMax(values.Max());
    YAxis(sb, plot, 0, max, format, yTitle);

    var step = plot.Width / categories.Count;
    var barW = Math.Min(40, step - 3);
    var peak = values.Max();
    for (var i = 0; i < categories.Count; i++)
    {
      var h = values[i] / max * plot.Height;
      var x = plot.Left + step * i + (step - barW) / 2;
      Rect(sb, x, plot.Bottom - h, barW, h, colors[i % colors.Count], Math.Min(2, h / 2));
      if (values[i] == peak && peak > 0)
        Text(sb, x + barW / 2, plot.Bottom - h - 4, format(values[i]), 8.5, "#0b0b0b", "middle", bold: true);
    }

    XLabels(sb, plot, categories, step, rotate: categories.Count > 8);
    return End(sb);
  }

  // ── Barras horizontales (rankings, motivos) ─────────────────────────────
  public static string HorizontalBars(
    IReadOnlyList<string> labels, IReadOnlyList<double> values, string color,
    Func<double, string> format, double width = 500, double? max = null)
  {
    const double rowH = 14, gap = 7, labelW = 150, valueW = 56;
    var height = labels.Count * (rowH + gap) + 4;
    var sb = Begin(width, height);
    if (labels.Count == 0) return Empty(sb, width, 40);

    var scaleMax = max ?? Math.Max(values.DefaultIfEmpty(0).Max(), 1e-9);
    var barMax = width - labelW - valueW;
    for (var i = 0; i < labels.Count; i++)
    {
      var y = i * (rowH + gap) + 2;
      Text(sb, labelW - 8, y + rowH / 2 + 3.5, Truncate(labels[i], 30), 9, "#0b0b0b", "end");
      sb.Append($"<line x1=\"{F(labelW)}\" y1=\"{F(y - 2)}\" x2=\"{F(labelW)}\" y2=\"{F(y + rowH + 2)}\" stroke=\"#c3c2b7\" stroke-width=\"0.8\"/>");
      var w = values[i] / scaleMax * barMax;
      Rect(sb, labelW, y, Math.Max(0.5, w), rowH, color, Math.Min(2, w / 2));
      Text(sb, labelW + w + 5, y + rowH / 2 + 3.5, format(values[i]), 8.5, "#52514e");
    }

    return End(sb);
  }

  // ── Infraestructura ─────────────────────────────────────────────────────
  private sealed record Plot(double Left, double Top, double Right, double Bottom)
  {
    public double Width => Right - Left;
    public double Height => Bottom - Top;
  }

  private static StringBuilder Begin(double width, double height)
  {
    var sb = new StringBuilder();
    sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {F(width)} {F(height)}\" width=\"{F(width)}\" height=\"{F(height)}\">");
    return sb;
  }

  private static string End(StringBuilder sb) => sb.Append("</svg>").ToString();

  private static string Empty(StringBuilder sb, double width, double height)
  {
    Text(sb, width / 2, height / 2, "Sin datos suficientes para este gráfico", 9, "#898781", "middle");
    return End(sb);
  }

  private static void YAxis(StringBuilder sb, Plot plot, double min, double max,
    Func<double, string> format, string title)
  {
    const int ticks = 4;
    for (var t = 0; t <= ticks; t++)
    {
      var v = min + (max - min) * t / ticks;
      var y = plot.Bottom - plot.Height * t / ticks;
      var stroke = t == 0 ? "#c3c2b7" : "#ebeae5";
      sb.Append($"<line x1=\"{F(plot.Left)}\" y1=\"{F(y)}\" x2=\"{F(plot.Right)}\" y2=\"{F(y)}\" stroke=\"{stroke}\" stroke-width=\"{(t == 0 ? "0.9" : "0.6")}\"/>");
      Text(sb, plot.Left - 5, y + 3, format(v), 8, "#898781", "end");
    }

    if (!string.IsNullOrEmpty(title))
      Text(sb, 0, plot.Top - 8, title, 8, "#898781");
  }

  private static void XLabels(StringBuilder sb, Plot plot, IReadOnlyList<string> categories, double step,
    bool rotate = false)
  {
    // Se muestran solo las etiquetas que caben sin solaparse (≈ 4,4 pt por carácter a 8 pt).
    var longest = categories.Max(c => c.Length);
    var every = Math.Max(1, (int)Math.Ceiling((longest * 4.4 + 10) / step));
    for (var i = 0; i < categories.Count; i += every)
    {
      var x = plot.Left + step * i + step / 2;
      if (rotate)
        sb.Append($"<text x=\"{F(x)}\" y=\"{F(plot.Bottom + 12)}\" font-family=\"{Font}\" font-size=\"7.5\" fill=\"#52514e\" text-anchor=\"middle\">{Esc(categories[i])}</text>");
      else
        Text(sb, x, plot.Bottom + 13, categories[i], 8, "#52514e", "middle");
    }
  }

  private static void Legend(StringBuilder sb, IReadOnlyList<(string Name, string Color)> items, double x, double y)
  {
    foreach (var (name, color) in items)
    {
      Rect(sb, x, y - 7.5, 8, 8, color, 2);
      Text(sb, x + 11, y, name, 8.5, "#52514e");
      x += 22 + name.Length * 4.6;
    }
  }

  private static void Rect(StringBuilder sb, double x, double y, double w, double h, string fill, double rx)
  {
    if (w <= 0 || h <= 0) return;
    sb.Append($"<rect x=\"{F(x)}\" y=\"{F(y)}\" width=\"{F(w)}\" height=\"{F(h)}\" rx=\"{F(rx)}\" fill=\"{fill}\"/>");
  }

  private static void Text(StringBuilder sb, double x, double y, string text, double size, string fill,
    string anchor = "start", bool bold = false)
  {
    sb.Append($"<text x=\"{F(x)}\" y=\"{F(y)}\" font-family=\"{Font}\" font-size=\"{F(size)}\" fill=\"{fill}\" text-anchor=\"{anchor}\"{(bold ? " font-weight=\"bold\"" : "")}>{Esc(text)}</text>");
  }

  private static double NiceMax(double value)
  {
    // El eje tiene 4 divisiones: el máximo es 4 × un paso "redondo" (1, 2 o 5 × 10^k),
    // así todas las marcas son números enteros legibles.
    if (value <= 0) return 4;
    var raw = value / 4;
    var exp = Math.Pow(10, Math.Floor(Math.Log10(raw)));
    var f = raw / exp;
    var step = (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * exp;
    return Math.Max(1, Math.Ceiling(step)) * 4;
  }

  private static bool IsLight(string hex)
  {
    var c = hex.TrimStart('#');
    var r = Convert.ToInt32(c[..2], 16);
    var g = Convert.ToInt32(c[2..4], 16);
    var b = Convert.ToInt32(c[4..6], 16);
    return 0.299 * r + 0.587 * g + 0.114 * b > 170;
  }

  private static string Pct(double fraction) => fraction.ToString("P0", Es);
  private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
  private static string Esc(string s) => SecurityElement.Escape(s) ?? string.Empty;
  private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
