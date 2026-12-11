using Langify.Core.Layout;
using Langify.Core.Models;
using Xunit;

namespace Langify.Core.Tests;

public class LayoutMapperTests
{
    [Theory]
    [InlineData("ghbdtn", "привет")]
    [InlineData("Ghbdtn", "Привет")]
    [InlineData("gjrf", "пока")]
    [InlineData("rfr ltkf&", "как дела?")]
    [InlineData("rfr ltkf?", "как дела,")]
    [InlineData("`nj", "ёто")]
    [InlineData("\"nj", "Это")]
    [InlineData(";bpym", "жизнь")]
    [InlineData(",jkmit", "больше")]
    [InlineData(".hfc", "юрас")]
    [InlineData("[jhjij", "хорошо")]
    public void ConvertEnToRu_MapsLettersAndPunctuation(string en, string expectedRu)
    {
        Assert.Equal(expectedRu, LayoutMapper.ConvertEnToRu(en));
    }

    [Theory]
    [InlineData("руддщ", "hello")]
    [InlineData("цщкдв", "world")]
    [InlineData("пщщв ьщктштп", "good morning")]
    [InlineData("Руддщ Цщкдв!", "Hello World!")]
    [InlineData("ххх", "[[[")]
    public void ConvertRuToEn_MapsLettersAndPunctuation(string ru, string expectedEn)
    {
        Assert.Equal(expectedEn, LayoutMapper.ConvertRuToEn(ru));
    }

    [Fact]
    public void ConvertAuto_DetectsDirection()
    {
        Assert.Equal("привет", LayoutMapper.ConvertAuto("ghbdtn", out var t1));
        Assert.Equal(InputLanguage.Russian, t1);

        Assert.Equal("hello", LayoutMapper.ConvertAuto("руддщ", out var t2));
        Assert.Equal(InputLanguage.English, t2);
    }
}
