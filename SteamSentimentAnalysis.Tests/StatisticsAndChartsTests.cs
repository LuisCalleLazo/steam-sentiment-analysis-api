using System.Xml.Linq;
using SteamSentimentAnalysis.Services;
using SteamSentimentAnalysis.Services.Reports;

namespace SteamSentimentAnalysis.Tests;

public class StatisticsTests
{
  [Fact]
  public void Quantile_uses_linear_interpolation()
  {
    double[] sorted = [1, 2, 3, 4];
    Assert.Equal(2.5, Statistics.Quantile(sorted, 0.5), 6);
    Assert.Equal(1.75, Statistics.Quantile(sorted, 0.25), 6);
  }

  [Fact]
  public void Standard_deviation_is_the_sample_one()
  {
    double[] values = [2, 4, 4, 4, 5, 5, 7, 9];
    Assert.Equal(2.13809, Statistics.StandardDeviation(values), 4);
  }

  [Fact]
  public void Pearson_detects_perfect_correlation()
  {
    double[] x = [1, 2, 3, 4, 5];
    double[] y = [2, 4, 6, 8, 10];
    Assert.Equal(1, Statistics.Pearson(x, y), 6);
    Assert.Equal(-1, Statistics.Pearson(x, y.Reverse().ToArray()), 6);
  }

  [Fact]
  public void Wilson_penalises_small_samples()
  {
    // Valor de referencia: 8 de 10 → límite inferior ≈ 0,4902.
    Assert.Equal(0.4902, Statistics.WilsonLowerBound(8, 10), 3);
    Assert.True(Statistics.WilsonLowerBound(950, 1000) > Statistics.WilsonLowerBound(3, 3));
    Assert.Equal(0, Statistics.WilsonLowerBound(0, 0));
  }
}

public class SvgChartsTests
{
  private static void AssertValidSvg(string svg)
  {
    var doc = XDocument.Parse(svg);
    Assert.Equal("svg", doc.Root!.Name.LocalName);
  }

  [Fact]
  public void Charts_produce_well_formed_svg_with_special_characters()
  {
    AssertValidSvg(SvgCharts.SegmentedBar([new("A & <B>", 3, "#2a78d6"), new("C", 1, "#e34948")]));
    AssertValidSvg(SvgCharts.StackedColumns(["ene", "feb"], [new("Pos", "#2a78d6", [1, 2]), new("Neg", "#e34948", [0, 3])]));
    AssertValidSvg(SvgCharts.Line(["a", "b", "c"], [10, null, 30], "#2a78d6", 0, 100, v => v.ToString()));
    AssertValidSvg(SvgCharts.Stacked100Rows(["fila"], [new("x", "#2a78d6", [5])]));
    AssertValidSvg(SvgCharts.Columns(["a", "b"], [1, 4], ["#2a78d6"]));
    AssertValidSvg(SvgCharts.HorizontalBars(["juego \"1\""], [42], "#2a78d6", v => v.ToString()));
  }

  [Fact]
  public void Charts_handle_empty_data()
  {
    AssertValidSvg(SvgCharts.SegmentedBar([new("A", 0, "#2a78d6")]));
    AssertValidSvg(SvgCharts.StackedColumns([], []));
    AssertValidSvg(SvgCharts.Line([], [], "#2a78d6", 0, 1, v => ""));
    AssertValidSvg(SvgCharts.Columns([], [], ["#000000"]));
  }
}
