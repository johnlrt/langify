using System.Text;
using Langify.Core.Models;
using Langify.Core.Switching;
using Xunit;

namespace Langify.Core.Tests;

public class SwitchEngineTests
{
    private static string DataDir => Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Langify.App", "Data");

    private SwitchEngine CreateEngine()
    {
        var eng = new SwitchEngine();
        eng.LoadBuiltInData(Path.GetFullPath(DataDir));
        return eng;
    }

    [Theory]
    [InlineData("ghbdtn", InputLanguage.English, "привет")]
    [InlineData("Ghbdtn", InputLanguage.English, "Привет")]
    [InlineData("gjrf", InputLanguage.English, "пока")]
    [InlineData("cgfcb,j", InputLanguage.English, "спасибо")]
    [InlineData("rfr", InputLanguage.English, "как")]
    [InlineData("xnj", InputLanguage.English, "что")]
    [InlineData("[jhjij", InputLanguage.English, "хорошо")]
    [InlineData(";bpym", InputLanguage.English, "жизнь")]
    [InlineData("\"nj", InputLanguage.English, "Это")]
    [InlineData(",eltn", InputLanguage.English, "будет")]
    public void Evaluates_RussianTypedInEnglish_SwitchesToRussian(string typed, InputLanguage lang, string expected)
    {
        var engine = CreateEngine();
        var dec = engine.EvaluateWord(typed, lang, isWordBoundary: true);
        Assert.True(dec.ShouldSwitch, $"Expected '{typed}' to switch, got reason='{dec.Reason}'");
        Assert.Equal(expected, dec.ConvertedText);
        Assert.Equal(InputLanguage.Russian, dec.TargetLanguage);
    }

    [Theory]
    [InlineData("руддщ", InputLanguage.Russian, "hello")]
    [InlineData("цщкдв", InputLanguage.Russian, "world")]
    [InlineData("пщщв", InputLanguage.Russian, "good")]
    [InlineData("ьщктштп", InputLanguage.Russian, "morning")]
    [InlineData("еуче", InputLanguage.Russian, "text")]
    [InlineData("сщву", InputLanguage.Russian, "code")]
    [InlineData("цштвщцы", InputLanguage.Russian, "windows")]
    public void Evaluates_EnglishTypedInRussian_SwitchesToEnglish(string typed, InputLanguage lang, string expected)
    {
        var engine = CreateEngine();
        var dec = engine.EvaluateWord(typed, lang, isWordBoundary: true);
        Assert.True(dec.ShouldSwitch, $"Expected '{typed}' to switch, got reason='{dec.Reason}'");
        Assert.Equal(expected, dec.ConvertedText);
        Assert.Equal(InputLanguage.English, dec.TargetLanguage);
    }

    [Theory]
    [InlineData("hello", InputLanguage.English)]
    [InlineData("morning", InputLanguage.English)]
    [InlineData("computer", InputLanguage.English)]
    [InlineData("window", InputLanguage.English)]
    [InlineData("system", InputLanguage.English)]
    [InlineData("привет", InputLanguage.Russian)]
    [InlineData("спасибо", InputLanguage.Russian)]
    [InlineData("программа", InputLanguage.Russian)]
    [InlineData("клавиатура", InputLanguage.Russian)]
    [InlineData("работа", InputLanguage.Russian)]
    [InlineData("HTTP", InputLanguage.English)]
    [InlineData("СССР", InputLanguage.Russian)]
    [InlineData("a", InputLanguage.English)]
    [InlineData("12345", InputLanguage.English)]
    [InlineData("https://yandex.ru", InputLanguage.English)]
    [InlineData("user@example.com", InputLanguage.English)]
    [InlineData("P@ssw0rd!", InputLanguage.English)]
    [InlineData("bdsm", InputLanguage.English)]
    [InlineData("dlya", InputLanguage.English)]
    [InlineData("#ifdef", InputLanguage.English)]
    public void Evaluates_ValidWordsAndExceptions_DoesNotSwitch(string typed, InputLanguage lang)
    {
        var engine = CreateEngine();
        var dec = engine.EvaluateWord(typed, lang, isWordBoundary: true);
        Assert.False(dec.ShouldSwitch, $"Did not expect '{typed}' to switch, converted to '{dec.ConvertedText}' ({dec.Reason})");
    }

    [Theory]
    [InlineData("ццц", InputLanguage.Russian, "www")]
    [InlineData("реез", InputLanguage.Russian, "http")]
    [InlineData("юучу", InputLanguage.Russian, ".exe")]
    public void Evaluates_ImmediateRules_SwitchWithoutWordBoundary(string typed, InputLanguage lang, string expected)
    {
        var engine = CreateEngine();
        var dec = engine.EvaluateWord(typed, lang, isWordBoundary: false);
        Assert.True(dec.ShouldSwitch);
        Assert.Equal(expected, dec.ConvertedText);
    }

    [Fact]
    public void UserRules_OverrideBuiltInDecisions()
    {
        var engine = CreateEngine();
        engine.AddOrUpdateUserRule(new SwitchRule
        {
            Pattern = "ghbdtn",
            MatchType = RuleMatchType.Exact,
            Action = RuleAction.DoNotSwitch
        });
        Assert.False(engine.EvaluateWord("ghbdtn", InputLanguage.English, true).ShouldSwitch);

        engine.AddOrUpdateUserRule(new SwitchRule
        {
            Pattern = "mycustom",
            MatchType = RuleMatchType.StartsWith,
            Action = RuleAction.Switch
        });
        Assert.True(engine.EvaluateWord("mycustomword", InputLanguage.English, true).ShouldSwitch);
    }

    [Fact]
    public void LoadPuntoPsDat_ParsesXor0xAAPayload()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string tmp = Path.GetTempFileName();
        try
        {
            string content = "PSVersion=20170627\r\n_B zxcv\r\n_EPC TEST\r\n_A ццц\r\nqxz\r\n";
            byte[] bytes = Encoding.GetEncoding(1251).GetBytes(content);
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] != 0x0D && bytes[i] != 0x0A)
                    bytes[i] ^= 0xAA;
            }
            File.WriteAllBytes(tmp, bytes);

            var engine = new SwitchEngine();
            engine.LoadPuntoPsDat(tmp);
            Assert.True(engine.BuiltInRuleCount >= 4);
            Assert.True(engine.EvaluateWord("zxcvbn", InputLanguage.English, true).ShouldSwitch);
            Assert.False(engine.EvaluateWord("TEST", InputLanguage.English, true).ShouldSwitch);
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Theory]
    [InlineData("ghbdtn", InputLanguage.English, "привет")]
    [InlineData("gjrf", InputLanguage.English, "пока")]
    [InlineData("cgfcb,j", InputLanguage.English, "спасибо")]
    [InlineData("ghjuhfvvf", InputLanguage.English, "программа")]
    [InlineData("rfr", InputLanguage.English, "как")]
    [InlineData("xnj", InputLanguage.English, "что")]
    [InlineData("ctujlyz", InputLanguage.English, "сегодня")]
    [InlineData("pfdnhf", InputLanguage.English, "завтра")]
    [InlineData("dxthf", InputLanguage.English, "вчера")]
    [InlineData("[jhjij", InputLanguage.English, "хорошо")]
    [InlineData(";bpym", InputLanguage.English, "жизнь")]
    [InlineData(",eltn", InputLanguage.English, "будет")]
    [InlineData("руддщ", InputLanguage.Russian, "hello")]
    [InlineData("цщкдв", InputLanguage.Russian, "world")]
    [InlineData("пщщв", InputLanguage.Russian, "good")]
    [InlineData("ьщктштп", InputLanguage.Russian, "morning")]
    [InlineData("сщву", InputLanguage.Russian, "code")]
    [InlineData("знерщт", InputLanguage.Russian, "python")]
    [InlineData("цштвщцы", InputLanguage.Russian, "windows")]
    [InlineData("ыуеештпы", InputLanguage.Russian, "settings")]
    [InlineData("кудуфыу", InputLanguage.Russian, "release")]
    [InlineData("ашду", InputLanguage.Russian, "file")]
    [InlineData("еуче", InputLanguage.Russian, "text")]
    public void InstantMidWord_SwitchesBeforeWordBoundary(string fullWrongWord, InputLanguage lang, string expectedFullWord)
    {
        var engine = CreateEngine();
        bool switchedMidWord = false;
        int switchIndex = -1;
        string convertedResult = "";

        for (int len = 1; len <= fullWrongWord.Length; len++)
        {
            string prefix = fullWrongWord[..len];
            var dec = engine.EvaluateWord(prefix, lang, isWordBoundary: false, dontConvertCapitals: false);
            if (dec.ShouldSwitch)
            {
                switchedMidWord = true;
                switchIndex = len;
                string remainder = fullWrongWord[len..];
                string remainderConv = lang == InputLanguage.English
                    ? Langify.Core.Layout.LayoutMapper.ConvertEnToRu(remainder)
                    : Langify.Core.Layout.LayoutMapper.ConvertRuToEn(remainder);
                convertedResult = dec.ConvertedText + remainderConv;
                break;
            }
        }

        Assert.True(switchedMidWord, $"Expected '{fullWrongWord}' to switch INSTANTLY mid-word before Space!");
        Assert.True(switchIndex <= fullWrongWord.Length, "Switch index invalid");
        Assert.Equal(expectedFullWord, convertedResult);
    }

    [Theory]
    [InlineData("hello", InputLanguage.English)]
    [InlineData("world", InputLanguage.English)]
    [InlineData("morning", InputLanguage.English)]
    [InlineData("windows", InputLanguage.English)]
    [InlineData("settings", InputLanguage.English)]
    [InlineData("computer", InputLanguage.English)]
    [InlineData("keyboard", InputLanguage.English)]
    [InlineData("language", InputLanguage.English)]
    [InlineData("program", InputLanguage.English)]
    [InlineData("application", InputLanguage.English)]
    [InlineData("function", InputLanguage.English)]
    [InlineData("variable", InputLanguage.English)]
    [InlineData("return", InputLanguage.English)]
    [InlineData("string", InputLanguage.English)]
    [InlineData("python", InputLanguage.English)]
    [InlineData("github", InputLanguage.English)]
    [InlineData("release", InputLanguage.English)]
    [InlineData("привет", InputLanguage.Russian)]
    [InlineData("пока", InputLanguage.Russian)]
    [InlineData("спасибо", InputLanguage.Russian)]
    [InlineData("программа", InputLanguage.Russian)]
    [InlineData("сегодня", InputLanguage.Russian)]
    [InlineData("завтра", InputLanguage.Russian)]
    [InlineData("вчера", InputLanguage.Russian)]
    [InlineData("хорошо", InputLanguage.Russian)]
    [InlineData("жизнь", InputLanguage.Russian)]
    [InlineData("будет", InputLanguage.Russian)]
    [InlineData("человек", InputLanguage.Russian)]
    [InlineData("работа", InputLanguage.Russian)]
    [InlineData("компьютер", InputLanguage.Russian)]
    [InlineData("клавиатура", InputLanguage.Russian)]
    [InlineData("раскладка", InputLanguage.Russian)]
    [InlineData("настройки", InputLanguage.Russian)]
    [InlineData("дневник", InputLanguage.Russian)]
    public void InstantMidWord_NeverFalselySwitchesValidWords(string validWord, InputLanguage lang)
    {
        var engine = CreateEngine();
        for (int len = 1; len <= validWord.Length; len++)
        {
            string prefix = validWord[..len];
            var decMid = engine.EvaluateWord(prefix, lang, isWordBoundary: false);
            Assert.False(decMid.ShouldSwitch, $"False positive mid-word switch on '{prefix}' (from '{validWord}'): {decMid.Reason}");
        }
        var decEnd = engine.EvaluateWord(validWord, lang, isWordBoundary: true);
        Assert.False(decEnd.ShouldSwitch, $"False positive boundary switch on '{validWord}': {decEnd.Reason}");
    }

    [Fact]
    public void Performance_Evaluates100WordsUnder50Ms()
    {
        var engine = CreateEngine();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 100; i++)
        {
            engine.EvaluateWord("ghbdtn", InputLanguage.English, false);
            engine.EvaluateWord("hello", InputLanguage.English, true);
        }
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 50, $"Too slow: {sw.ElapsedMilliseconds} ms");
    }
}
