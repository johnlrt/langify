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

    [Theory]
    [InlineData("ghbdtn rfr ltkf yt pyf. xnj ltkfnm ctqxfc", InputLanguage.English, "привет как дела не знаю что делать сейчас")]
    [InlineData("gjxtve 'nj yt hf,jnftn lf;t ctqxfc", InputLanguage.English, "почему это не работает даже сейчас")]
    [InlineData("lfdfq gjcvjnhbv xnj nen tcnm", InputLanguage.English, "давай посмотрим что тут есть")]
    [InlineData("cgfcb,j ,jkmit dct [jhjij", InputLanguage.English, "спасибо больше все хорошо")]
    [InlineData("руддщ цщкдв рщц фку нщг ещвфн", InputLanguage.Russian, "hello world how are you today")]
    [InlineData("ше шы шт еру ищч щт ьн вуыл", InputLanguage.Russian, "it is in the box on my desk")]
    [InlineData("здуфыу пщ ещ еру ыуеештпы зфпу", InputLanguage.Russian, "please go to the settings page")]
    public void FullSentence_SimulatesTypingWordByWord_ConvertsEveryWord(string typedSentence, InputLanguage startLang, string expectedSentence)
    {
        var engine = CreateEngine();
        string[] srcWords = typedSentence.Split(' ');
        string[] expWords = expectedSentence.Split(' ');
        Assert.Equal(srcWords.Length, expWords.Length);

        for (int w = 0; w < srcWords.Length; w++)
        {
            string word = srcWords[w];
            string actual = "";
            bool switched = false;

            for (int len = 1; len <= word.Length; len++)
            {
                string prefix = word[..len];
                var decMid = engine.EvaluateWord(prefix, startLang, isWordBoundary: false, dontConvertCapitals: false);
                if (decMid.ShouldSwitch)
                {
                    switched = true;
                    string remainder = word[len..];
                    string remConv = startLang == InputLanguage.English
                        ? Langify.Core.Layout.LayoutMapper.ConvertEnToRu(remainder)
                        : Langify.Core.Layout.LayoutMapper.ConvertRuToEn(remainder);
                    actual = decMid.ConvertedText + remConv;
                    break;
                }
            }

            if (!switched)
            {
                var decEnd = engine.EvaluateWord(word, startLang, isWordBoundary: true, dontConvertCapitals: false);
                Assert.True(decEnd.ShouldSwitch, $"Word #{w} ('{word}' -> expected '{expWords[w]}') did NOT switch either mid-word or at boundary!");
                actual = decEnd.ConvertedText;
            }

            Assert.Equal(expWords[w], actual);
        }
    }

    [Fact]
    public void BuiltInCorpus_ZeroFalsePositives_OnRealEnglishAndRussianWords()
    {
        var engine = CreateEngine();

        string[] realEnglish =
        [
            "hello", "hello.", "world", "world,", "don't", "it's", "vs", "dj",
            "to", "in", "is", "it", "on", "of", "or", "as", "at", "be", "by",
            "do", "go", "he", "if", "me", "my", "no", "so", "up", "us", "we",
            "am", "an", "ok", "oh", "hi", "id", "ui", "ux", "db", "pc", "tv",
            "system", "update", "window", "process", "keyboard", "release", "settings",
            "boyfriend", "girlfriend", "xbox", "kotlin", "workflow", "inbox", "sandbox",
            "program", "software", "application", "computer", "network", "database",
            "please", "thanks", "today", "tomorrow", "yesterday", "desk", "page", "good",
            "how", "are", "you", "the", "box", "build", "test", "commit", "push", "pull"
        ];

        foreach (string word in realEnglish)
        {
            for (int len = 1; len <= word.Length; len++)
            {
                var decMid = engine.EvaluateWord(word[..len], InputLanguage.English, isWordBoundary: false);
                Assert.False(decMid.ShouldSwitch, $"False EN mid-word switch on '{word[..len]}' (from '{word}'): {decMid.Reason}");
            }
            var decEnd = engine.EvaluateWord(word, InputLanguage.English, isWordBoundary: true);
            Assert.False(decEnd.ShouldSwitch, $"False EN boundary switch on '{word}': {decEnd.Reason}");
        }

        string[] realRussian =
        [
            "привет", "работа", "клавиатура", "программа", "настройка", "шкафы", "радиус",
            "не", "на", "да", "но", "по", "от", "до", "вы", "мы", "ты", "он", "им", "из",
            "за", "то", "та", "те", "ни", "ну", "со", "во", "ко", "же", "бы", "ли", "их",
            "дом", "год", "мир", "день", "ночь", "тут", "там", "вот", "как", "что", "кто",
            "где", "так", "все", "нет", "есть", "уже", "или", "для", "про", "дела", "знаю",
            "делать", "сейчас", "почему", "это", "работает", "первого", "раза", "давай",
            "посмотрим", "спасибо", "больше", "хорошо", "приложение", "раскладка", "триумф"
        ];

        foreach (string word in realRussian)
        {
            for (int len = 1; len <= word.Length; len++)
            {
                var decMid = engine.EvaluateWord(word[..len], InputLanguage.Russian, isWordBoundary: false);
                Assert.False(decMid.ShouldSwitch, $"False RU mid-word switch on '{word[..len]}' (from '{word}'): {decMid.Reason}");
            }
            var decEnd = engine.EvaluateWord(word, InputLanguage.Russian, isWordBoundary: true);
            Assert.False(decEnd.ShouldSwitch, $"False RU boundary switch on '{word}': {decEnd.Reason}");
        }
    }

    [Fact]
    public void ExactBoundaryRules_BP_SwitchOnlyAtWordBoundary()
    {
        var engine = new SwitchEngine();
        engine.LoadRuleLines(["_BP yt", "_BP ещ"]);

        Assert.False(engine.EvaluateWord("yt", InputLanguage.English, isWordBoundary: false).ShouldSwitch);
        var decEn = engine.EvaluateWord("yt", InputLanguage.English, isWordBoundary: true);
        Assert.True(decEn.ShouldSwitch);
        Assert.Equal("не", decEn.ConvertedText);

        Assert.False(engine.EvaluateWord("ещ", InputLanguage.Russian, isWordBoundary: false).ShouldSwitch);
        var decRu = engine.EvaluateWord("ещ", InputLanguage.Russian, isWordBoundary: true);
        Assert.True(decRu.ShouldSwitch);
        Assert.Equal("to", decRu.ConvertedText);

        // Must NOT match substrings longer than the exact word
        Assert.False(engine.EvaluateWord("yt12", InputLanguage.English, isWordBoundary: true).ShouldSwitch);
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
