using Langify.Core.Corrections;
using Langify.Core.Transforms;
using Langify.Core.Translit;
using Xunit;

namespace Langify.Core.Tests;

public class CorrectionsTranslitAndTransformsTests
{
    private static string DataDir => Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Langify.App", "Data");

    [Theory]
    [InlineData("ПРивет", "Привет")]
    [InlineData("HEllo", "Hello")]
    [InlineData("СССР", null)]
    [InlineData("Привет", null)]
    [InlineData("АБВГ", null)]
    public void TryFixTwoUpperLetters_Works(string input, string? expected)
    {
        var eng = new TypingCorrectionEngine();
        Assert.Equal(expected, eng.TryFixTwoUpperLetters(input));
    }

    [Theory]
    [InlineData("пРИВЕТ", "Привет")]
    [InlineData("hELLO", "Hello")]
    [InlineData("привет", null)]
    [InlineData("ПРИВЕТ", null)]
    public void TryFixInvertedCase_Works(string input, string? expected)
    {
        var eng = new TypingCorrectionEngine();
        Assert.Equal(expected, eng.TryFixInvertedCase(input));
    }

    [Fact]
    public void TranslitEngine_TranslatesBothDirections()
    {
        var eng = new TranslitEngine();
        string tmpUser = Path.Combine(Path.GetTempPath(), "langify_test_translit_" + Guid.NewGuid());
        try
        {
            eng.Load(Path.GetFullPath(DataDir), tmpUser);
            Assert.Equal("привет", eng.TransliterateEnToRu("privet"));
            Assert.Equal("Щука", eng.TransliterateEnToRu("Shchuka"));
            Assert.Equal("Александр", eng.TransliterateEnToRu("Alexander"));
            Assert.Equal("privet", eng.TransliterateRuToEn("привет"));
            Assert.Equal("Shchuka", eng.TransliterateRuToEn("Щука"));
        }
        finally
        {
            if (Directory.Exists(tmpUser)) Directory.Delete(tmpUser, true);
        }
    }

    [Fact]
    public void CaseConverter_InvertAndCycle()
    {
        Assert.Equal("пРИВЕТ", CaseConverter.InvertCase("Привет"));
        Assert.Equal("ПРИВЕТ МИР", CaseConverter.CycleCase("привет мир"));
        Assert.Equal("Привет Мир", CaseConverter.CycleCase("ПРИВЕТ МИР"));
        Assert.Equal("привет мир", CaseConverter.CycleCase("Привет Мир"));
    }

    [Theory]
    [InlineData("0", false, "ноль")]
    [InlineData("1", false, "один")]
    [InlineData("21", false, "двадцать один")]
    [InlineData("1000", false, "одна тысяча")]
    [InlineData("2345", false, "две тысячи триста сорок пять")]
    [InlineData("1000000", false, "один миллион")]
    [InlineData("125.50", true, "сто двадцать пять рублей пятьдесят копеек")]
    [InlineData("21.01", true, "двадцать один рубль одна копейка")]
    public void NumberToText_ConvertsProperly(string input, bool currency, string expected)
    {
        Assert.Equal(expected, NumberToTextConverter.TryConvert(input, currency));
    }
}
