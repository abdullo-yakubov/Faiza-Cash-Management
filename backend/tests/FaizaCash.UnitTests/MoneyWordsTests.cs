using System.Globalization;
using FaizaDistribution.Application;
using Xunit;

namespace FaizaDistribution.UnitTests;

public sealed class MoneyWordsTests
{
    [Theory]
    [InlineData("0.01", "Ноль сомони 01 дирам")]
    [InlineData("21.02", "Двадцать один сомони 02 дирама")]
    [InlineData("1001.11", "Одна тысяча один сомони 11 дирамов")]
    [InlineData("2112.50", "Две тысячи сто двенадцать сомони 50 дирамов")]
    [InlineData("11000000", "Одиннадцать миллионов сомони 00 дирамов")]
    [InlineData("102005.21", "Сто две тысячи пять сомони 21 дирам")]
    public void SpellsAmount(string amount, string expected) => Assert.Equal(expected, MoneyWords.Somoni(decimal.Parse(amount, CultureInfo.InvariantCulture)));
}
