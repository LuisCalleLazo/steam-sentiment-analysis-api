namespace SteamSentimentAnalysis.Services;

/// <summary>Funciones estadísticas puras usadas por el servicio de estadísticas y los reportes.</summary>
public static class Statistics
{
  public static double Mean(IReadOnlyList<double> values) =>
    values.Count == 0 ? 0 : values.Average();

  /// <summary>Cuantil con interpolación lineal (método R-7, el de Excel y NumPy).</summary>
  public static double Quantile(IReadOnlyList<double> sorted, double q)
  {
    if (sorted.Count == 0) return 0;
    if (sorted.Count == 1) return sorted[0];
    var pos = (sorted.Count - 1) * q;
    var lower = (int)Math.Floor(pos);
    var upper = (int)Math.Ceiling(pos);
    return sorted[lower] + (sorted[upper] - sorted[lower]) * (pos - lower);
  }

  /// <summary>Desviación estándar muestral (n − 1).</summary>
  public static double StandardDeviation(IReadOnlyList<double> values)
  {
    if (values.Count < 2) return 0;
    var mean = values.Average();
    return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
  }

  /// <summary>Coeficiente de correlación de Pearson.</summary>
  public static double Pearson(IReadOnlyList<double> x, IReadOnlyList<double> y)
  {
    var n = x.Count;
    if (n < 3 || n != y.Count) return 0;
    var mx = x.Average();
    var my = y.Average();
    double num = 0, dx2 = 0, dy2 = 0;
    for (var i = 0; i < n; i++)
    {
      var dx = x[i] - mx;
      var dy = y[i] - my;
      num += dx * dy;
      dx2 += dx * dx;
      dy2 += dy * dy;
    }
    var denom = Math.Sqrt(dx2 * dy2);
    return denom == 0 ? 0 : num / denom;
  }

  /// <summary>
  /// Límite inferior del intervalo de Wilson (95 %) para una proporción. Ordena mejor que la
  /// proporción simple porque penaliza las muestras pequeñas (1 de 1 no supera a 950 de 1000).
  /// </summary>
  public static double WilsonLowerBound(int positive, int total, double z = 1.96)
  {
    if (total == 0) return 0;
    var p = positive / (double)total;
    var z2 = z * z;
    var centre = p + z2 / (2 * total);
    var margin = z * Math.Sqrt(p * (1 - p) / total + z2 / (4.0 * total * total));
    return (centre - margin) / (1 + z2 / total);
  }

  public static double Pct(int part, int total) =>
    total == 0 ? 0 : Math.Round(part * 100.0 / total, 2);
}
