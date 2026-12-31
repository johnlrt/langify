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

    [Theory]
    [InlineData("<jkmijq", "Большой")]
    [InlineData("<snm", "Быть")]
    [InlineData(":bpym", "Жизнь")]
    [InlineData("{jhjij", "Хорошо")]
    [InlineData("\"nj", "Это")]
    [InlineData("\"njn", "Этот")]
    [InlineData(">u", "Юг")]
    [InlineData("~krf", "Ёлка")]
    public void TitleCaseShiftedPunctuationKeys_SwitchCleanlyToRussian(string typedEn, string expectedRu)
    {
        var engine = CreateEngine();
        string actual = "";
        bool switchedMid = false;

        for (int len = 1; len <= typedEn.Length; len++)
        {
            var decMid = engine.EvaluateWord(typedEn[..len], InputLanguage.English, isWordBoundary: false);
            if (decMid.ShouldSwitch)
            {
                switchedMid = true;
                actual = decMid.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertEnToRu(typedEn[len..]);
                break;
            }
        }

        if (!switchedMid)
        {
            var decEnd = engine.EvaluateWord(typedEn, InputLanguage.English, isWordBoundary: true);
            Assert.True(decEnd.ShouldSwitch, $"TitleCase word '{typedEn}' ('{expectedRu}') failed to switch!");
            actual = decEnd.ConvertedText;
        }

        Assert.Equal(expectedRu, actual);
    }

    [Fact]
    public void PreviouslyMissed31RussianWords_SwitchToRussian()
    {
        var engine = CreateEngine();
        string[] words =
        [
            "для", "ну", "путь", "вещь", "лучший", "суд", "ряд", "чуть", "шаг", "сша",
            "лучше", "услуга", "звук", "сфера", "пункт", "ссср", "суть", "царь", "лагерь",
            "секс", "князь", "эффект", "вряд", "ящик", "шум", "цифра", "вне", "слух",
            "саша", "дикий", "тюрьма"
        ];

        foreach (string ru in words)
        {
            string en = Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ru);
            bool switched = false;
            string actual = "";

            for (int len = 1; len <= en.Length; len++)
            {
                var decMid = engine.EvaluateWord(en[..len], InputLanguage.English, isWordBoundary: false);
                if (decMid.ShouldSwitch)
                {
                    switched = true;
                    actual = decMid.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertEnToRu(en[len..]);
                    break;
                }
            }

            if (!switched)
            {
                var decEnd = engine.EvaluateWord(en, InputLanguage.English, isWordBoundary: true);
                Assert.True(decEnd.ShouldSwitch, $"Word '{ru}' (typed '{en}') did not switch!");
                actual = decEnd.ConvertedText;
            }

            Assert.Equal(ru, actual);
        }
    }

    [Fact]
    public void PreviouslyFalsePositive78RussianWords_NeverFalselySwitch()
    {
        var engine = CreateEngine();
        string[] words =
        [
            "еще", "несколько", "русский", "книга", "группа", "совершенно", "вещь", "лучший",
            "слишком", "политический", "суд", "культура", "факт", "экономический", "человеческий",
            "назвать", "шаг", "сша", "название", "практически", "лучше", "будущее", "структура",
            "вызвать", "услуга", "высший", "звук", "отсутствие", "долгий", "сфера", "западный",
            "общее", "грудь", "старший", "звать", "физический", "секунда", "исторический", "рф",
            "федеральный", "федерация", "технический", "утверждать", "двигаться", "чего", "фактор",
            "дальнейший", "продукция", "бутылка", "сегодняшний", "звучать", "нечего", "достигнуть",
            "эффект", "совершить", "чудо", "культурный", "предыдущий", "творческий", "вкус",
            "эффективный", "повышение", "сигнал", "учреждение", "шум", "шанс", "религиозный",
            "узкий", "религия", "младший", "индивидуальный", "покупка", "шутка", "практический",
            "видный", "психологический", "фактически", "классический"
        ];

        foreach (string ru in words)
        {
            for (int len = 1; len <= ru.Length; len++)
            {
                var decMid = engine.EvaluateWord(ru[..len], InputLanguage.Russian, isWordBoundary: false);
                Assert.False(decMid.ShouldSwitch, $"False positive mid-word on '{ru[..len]}' ('{ru}'): {decMid.Reason}");
            }
            var decEnd = engine.EvaluateWord(ru, InputLanguage.Russian, isWordBoundary: true);
            Assert.False(decEnd.ShouldSwitch, $"False positive boundary on '{ru}': {decEnd.Reason}");
        }
    }

    [Fact]
    public void ExternalRussian2000WordsFile_ZeroFalsePositivesAndFullAccuracy()
    {
        string path = @"c:\Users\Revan\Downloads\russian_words_2000.txt";
        if (!File.Exists(path)) return;

        var engine = CreateEngine();
        var allowed2CharEnCollisions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "мы", "во", "рф", "де", "об", "уж"
        };

        var words = File.ReadAllLines(path, Encoding.UTF8)
            .Select(w => w.Trim().TrimStart('\uFEFF'))
            .Where(w => !string.IsNullOrEmpty(w))
            .Distinct()
            .ToList();

        int enToRuSwitched = 0;
        var missedUnexpected = new List<string>();
        var falsePositives = new List<string>();

        foreach (string baseRu in words)
        {
            string titleRu = char.ToUpper(baseRu[0]) + baseRu[1..];
            foreach (string ru in new[] { baseRu, titleRu })
            {
                // 1. Wrong layout (typed in EN) -> converts accurately
                string enTyped = Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ru);
                bool switchedMid = false;
                string actual = "";

                for (int len = 1; len <= enTyped.Length; len++)
                {
                    var decMid = engine.EvaluateWord(enTyped[..len], InputLanguage.English, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        switchedMid = true;
                        actual = decMid.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertEnToRu(enTyped[len..]);
                        break;
                    }
                }

                if (!switchedMid)
                {
                    var decEnd = engine.EvaluateWord(enTyped, InputLanguage.English, isWordBoundary: true);
                    if (decEnd.ShouldSwitch)
                    {
                        actual = decEnd.ConvertedText;
                        Assert.Equal(ru, actual);
                        if (ru == baseRu) enToRuSwitched++;
                    }
                    else if (!allowed2CharEnCollisions.Contains(baseRu))
                    {
                        missedUnexpected.Add($"{ru} ({enTyped})");
                    }
                }
                else
                {
                    Assert.Equal(ru, actual);
                    if (ru == baseRu) enToRuSwitched++;
                }

                // 2. Right layout (typed in RU) -> ZERO false positives
                bool fp = false;
                for (int len = 1; len <= ru.Length; len++)
                {
                    var decMid = engine.EvaluateWord(ru[..len], InputLanguage.Russian, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        falsePositives.Add($"{ru} [mid:{ru[..len]} -> {decMid.Reason}]");
                        fp = true;
                        break;
                    }
                }
                if (!fp)
                {
                    var decEnd = engine.EvaluateWord(ru, InputLanguage.Russian, isWordBoundary: true);
                    if (decEnd.ShouldSwitch)
                        falsePositives.Add($"{ru} [end -> {decEnd.Reason}]");
                }
            }
        }

        Assert.Empty(falsePositives);
        Assert.Empty(missedUnexpected);
        Assert.True(enToRuSwitched >= 1994, $"Expected >= 1994 switched words, got {enToRuSwitched}");
    }

    [Fact]
    public void PreviouslyFalsePositiveEnglishWords_NeverFalselySwitch()
    {
        var engine = CreateEngine();
        string[] words =
        [
            "buy", "weight", "eye", "fuel", "fight", "height", "turkey", "buddy", "buyers",
            "bankruptcy", "buffer", "everybody", "johnny", "webcam", "knight", "anybody",
            "bobby", "hobby", "fifty", "washington", "ringtone", "cnet", "joe", "abuse",
            "trackback", "marketplace", "switzerland", "ultra", "catholic", "jane", "toshiba",
            "blackjack", "milwaukee", "booty", "edinburgh", "afghanistan", "hybrid", "rugby",
            "adjustment", "compatibility", "recycling", "trek", "montgomery", "synthesis",
            "cyber", "soundtrack", "accredited", "analytical", "princeton", "ltd", "gmt",
            "pst", "bbc", "dsl", "nfl", "qty", "cst", "tvs", "ghz", "hdtv", "phpbb",
            "phys", "cfr", "cds", "cvs", "pdt", "ceo", "rfc", "jvc", "cet"
        ];

        foreach (string en in words)
        {
            for (int len = 1; len <= en.Length; len++)
            {
                var decMid = engine.EvaluateWord(en[..len], InputLanguage.English, isWordBoundary: false);
                Assert.False(decMid.ShouldSwitch, $"False positive EN mid-word on '{en[..len]}' ('{en}'): {decMid.Reason}");
            }
            var decEnd = engine.EvaluateWord(en, InputLanguage.English, isWordBoundary: true);
            Assert.False(decEnd.ShouldSwitch, $"False positive EN boundary on '{en}': {decEnd.Reason}");
        }
    }

    [Fact]
    public void PreviouslyMissedEnglishWords_SwitchFromRussianLayoutToEnglish()
    {
        var engine = CreateEngine();
        string[] words =
        [
            "jan", "john", "july", "faq", "feb", "jul", "bay", "eur", "usr", "ltd", "tue", "thu",
            "gmt", "xml", "usb", "msn", "pst", "tom", "lee", "www", "llc", "ibm", "jim", "creek",
            "joe", "cds", "cvs", "lcd", "usd", "henry", "bbc", "avg", "utah", "src", "dsl", "sql",
            "gps", "euro", "gnu", "utc", "fox", "pdt", "czech", "psp", "nfl", "jane", "egypt",
            "puerto", "tab", "qty", "ken", "lbs", "nba", "greg", "reg", "kent", "pci", "dodge",
            "pizza", "bmw", "yoga", "cst", "ceo", "nec", "gulf", "crm", "johnny", "usc", "blvd",
            "amd", "cuba", "hrs", "kenya"
        ];

        foreach (string en in words)
        {
            string ru = Langify.Core.Layout.LayoutMapper.ConvertEnToRu(en);
            bool switched = false;
            string actual = "";

            for (int len = 1; len <= ru.Length; len++)
            {
                var decMid = engine.EvaluateWord(ru[..len], InputLanguage.Russian, isWordBoundary: false);
                if (decMid.ShouldSwitch)
                {
                    switched = true;
                    actual = decMid.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ru[len..]);
                    break;
                }
            }

            if (!switched)
            {
                var decEnd = engine.EvaluateWord(ru, InputLanguage.Russian, isWordBoundary: true);
                Assert.True(decEnd.ShouldSwitch, $"English word '{en}' (typed '{ru}') did not switch!");
                actual = decEnd.ConvertedText;
            }

            Assert.Equal(en, actual);
        }
    }

    [Fact]
    public void ExternalEnglish5000WordsFile_ZeroFalsePositivesAndFullAccuracy()
    {
        string path = @"c:\Users\Revan\Downloads\english_words_5000.txt";
        if (!File.Exists(path)) return;

        var engine = CreateEngine();
        var words = File.ReadAllLines(path, Encoding.UTF8)
            .Select(w => w.Trim().TrimStart('\uFEFF'))
            .Where(w => !string.IsNullOrEmpty(w))
            .Distinct()
            .ToList();

        int ruToEnSwitchedLower = 0;
        int ruToEnSwitchedTitle = 0;
        var missedLower = new List<string>();
        var falsePositives = new List<string>();

        foreach (string baseEn in words)
        {
            string titleEn = char.ToUpper(baseEn[0]) + baseEn[1..];
            foreach (string en in new[] { baseEn, titleEn })
            {
                // 1. Wrong layout (typed in RU) -> converts accurately to EN
                string ruTyped = Langify.Core.Layout.LayoutMapper.ConvertEnToRu(en);
                bool switchedMid = false;
                string actual = "";

                for (int len = 1; len <= ruTyped.Length; len++)
                {
                    var decMid = engine.EvaluateWord(ruTyped[..len], InputLanguage.Russian, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        switchedMid = true;
                        actual = decMid.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ruTyped[len..]);
                        break;
                    }
                }

                if (switchedMid)
                {
                    Assert.Equal(en, actual);
                    if (en == baseEn) ruToEnSwitchedLower++;
                    else ruToEnSwitchedTitle++;
                }
                else
                {
                    var decEnd = engine.EvaluateWord(ruTyped, InputLanguage.Russian, isWordBoundary: true);
                    if (decEnd.ShouldSwitch)
                    {
                        Assert.Equal(en, decEnd.ConvertedText);
                        if (en == baseEn) ruToEnSwitchedLower++;
                        else ruToEnSwitchedTitle++;
                    }
                    else if (en == baseEn)
                    {
                        missedLower.Add($"{en} ({ruTyped})");
                    }
                }

                // 2. Right layout (typed in EN) -> ZERO false positives
                bool fp = false;
                for (int len = 1; len <= en.Length; len++)
                {
                    var decMid = engine.EvaluateWord(en[..len], InputLanguage.English, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        falsePositives.Add($"{en} [mid:{en[..len]} -> {decMid.Reason}]");
                        fp = true;
                        break;
                    }
                }
                if (!fp)
                {
                    var decEnd = engine.EvaluateWord(en, InputLanguage.English, isWordBoundary: true);
                    if (decEnd.ShouldSwitch)
                        falsePositives.Add($"{en} [end -> {decEnd.Reason}]");
                }
            }
        }

        Assert.Empty(falsePositives);
        Assert.True(ruToEnSwitchedLower >= 4980,
            $"Expected >= 4980 lowercase EN words switched from RU, got {ruToEnSwitchedLower}. Missed ({missedLower.Count}): {string.Join(", ", missedLower.Take(30))}");
        Assert.True(ruToEnSwitchedTitle >= 4980,
            $"Expected >= 4980 TitleCase EN words switched from RU, got {ruToEnSwitchedTitle}.");
    }

    [Fact]
    public void PreviouslyProblematicProfessionalWords_HandledCleanly()
    {
        var engine = CreateEngine();

        string[] ruShouldSwitchAndNotFalsePositive =
        [
            "прищепа", "преемник", "хищник", "выдумка", "сабвуфер", "экзекуция", "мускул",
            "пузырь", "квнщик", "штучка", "кыргызстан", "лучшее", "тадеуш", "чудовищный", "неудачный"
        ];
        foreach (string ru in ruShouldSwitchAndNotFalsePositive)
        {
            for (int len = 1; len <= ru.Length; len++)
            {
                var fpMid = engine.EvaluateWord(ru[..len], InputLanguage.Russian, isWordBoundary: false);
                Assert.False(fpMid.ShouldSwitch, $"False RU mid-word positive on '{ru[..len]}' ('{ru}'): {fpMid.Reason}");
            }
            Assert.False(engine.EvaluateWord(ru, InputLanguage.Russian, isWordBoundary: true).ShouldSwitch);

            string enTyped = Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ru);
            bool sw = false;
            for (int len = 1; len <= enTyped.Length; len++)
            {
                var d = engine.EvaluateWord(enTyped[..len], InputLanguage.English, isWordBoundary: false);
                if (d.ShouldSwitch)
                {
                    sw = true;
                    string actual = d.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertEnToRu(enTyped[len..]);
                    Assert.Equal(ru, actual);
                    break;
                }
            }
            if (!sw)
            {
                var d = engine.EvaluateWord(enTyped, InputLanguage.English, isWordBoundary: true);
                Assert.True(d.ShouldSwitch, $"Expected '{ru}' (typed '{enTyped}') to switch!");
                Assert.Equal(ru, d.ConvertedText);
            }
        }

        string[] enShouldSwitchAndNotFalsePositive =
        [
            "apnea", "enzyme", "bleve", "hexene", "rekey", "leuko", "leucyl", "leuke",
            "aminotransferase", "amoebocyte", "antiphthisic", "airbrake", "axenic", "apyrexia"
        ];
        foreach (string en in enShouldSwitchAndNotFalsePositive)
        {
            for (int len = 1; len <= en.Length; len++)
            {
                var fpMid = engine.EvaluateWord(en[..len], InputLanguage.English, isWordBoundary: false);
                Assert.False(fpMid.ShouldSwitch, $"False EN mid-word positive on '{en[..len]}' ('{en}'): {fpMid.Reason}");
            }
            Assert.False(engine.EvaluateWord(en, InputLanguage.English, isWordBoundary: true).ShouldSwitch);

            string ruTyped = Langify.Core.Layout.LayoutMapper.ConvertEnToRu(en);
            bool sw = false;
            for (int len = 1; len <= ruTyped.Length; len++)
            {
                var d = engine.EvaluateWord(ruTyped[..len], InputLanguage.Russian, isWordBoundary: false);
                if (d.ShouldSwitch)
                {
                    sw = true;
                    string actual = d.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ruTyped[len..]);
                    Assert.Equal(en, actual);
                    break;
                }
            }
            if (!sw)
            {
                var d = engine.EvaluateWord(ruTyped, InputLanguage.Russian, isWordBoundary: true);
                Assert.True(d.ShouldSwitch, $"Expected '{en}' (typed '{ruTyped}') to switch!");
                Assert.Equal(en, d.ConvertedText);
            }
        }
    }

    [Fact]
    public void ExternalProfessional20000WordsFile_ZeroFalsePositivesAndFullAccuracy()
    {
        string path = @"c:\Users\Revan\Downloads\professional_words_ru_en_20000.txt";
        if (!File.Exists(path)) return;

        var engine = CreateEngine();
        var ruWords = new List<string>(10000);
        var enWords = new List<string>(10000);

        foreach (string rawLine in File.ReadLines(path, Encoding.UTF8))
        {
            string w = rawLine.Trim().TrimStart('\uFEFF');
            if (string.IsNullOrEmpty(w)) continue;
            if (Langify.Core.Layout.LayoutMapper.IsCyrillicLetter(w[0])) ruWords.Add(w);
            else if (Langify.Core.Layout.LayoutMapper.IsAsciiLetter(w[0])) enWords.Add(w);
        }

        int ruSwitchedLower = 0, ruSwitchedTitle = 0;
        int enSwitchedLower = 0, enSwitchedTitle = 0;
        var falsePositives = new List<string>();
        var missedRu = new List<string>();
        var missedEn = new List<string>();

        foreach (string baseRu in ruWords.Distinct())
        {
            string titleRu = char.ToUpper(baseRu[0]) + baseRu[1..];
            foreach (string ru in new[] { baseRu, titleRu })
            {
                string enTyped = Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ru);
                bool switched = false;
                for (int len = 1; len <= enTyped.Length; len++)
                {
                    var decMid = engine.EvaluateWord(enTyped[..len], InputLanguage.English, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        switched = true;
                        Assert.Equal(ru, decMid.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertEnToRu(enTyped[len..]));
                        break;
                    }
                }
                if (!switched)
                {
                    var decEnd = engine.EvaluateWord(enTyped, InputLanguage.English, isWordBoundary: true);
                    if (decEnd.ShouldSwitch)
                    {
                        switched = true;
                        Assert.Equal(ru, decEnd.ConvertedText);
                    }
                }
                if (switched)
                {
                    if (ru == baseRu) ruSwitchedLower++;
                    else ruSwitchedTitle++;
                }
                else if (ru == baseRu)
                {
                    missedRu.Add($"{ru} ({enTyped})");
                }

                bool fp = false;
                for (int len = 1; len <= ru.Length; len++)
                {
                    var decMid = engine.EvaluateWord(ru[..len], InputLanguage.Russian, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        falsePositives.Add($"RU:{ru} [mid:{ru[..len]} -> {decMid.Reason}]");
                        fp = true;
                        break;
                    }
                }
                if (!fp && engine.EvaluateWord(ru, InputLanguage.Russian, isWordBoundary: true).ShouldSwitch)
                    falsePositives.Add($"RU:{ru} [end]");
            }
        }

        foreach (string baseEn in enWords.Distinct())
        {
            string titleEn = char.ToUpper(baseEn[0]) + baseEn[1..];
            foreach (string en in new[] { baseEn, titleEn })
            {
                string ruTyped = Langify.Core.Layout.LayoutMapper.ConvertEnToRu(en);
                bool switched = false;
                for (int len = 1; len <= ruTyped.Length; len++)
                {
                    var decMid = engine.EvaluateWord(ruTyped[..len], InputLanguage.Russian, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        switched = true;
                        Assert.Equal(en, decMid.ConvertedText + Langify.Core.Layout.LayoutMapper.ConvertRuToEn(ruTyped[len..]));
                        break;
                    }
                }
                if (!switched)
                {
                    var decEnd = engine.EvaluateWord(ruTyped, InputLanguage.Russian, isWordBoundary: true);
                    if (decEnd.ShouldSwitch)
                    {
                        switched = true;
                        Assert.Equal(en, decEnd.ConvertedText);
                    }
                }
                if (switched)
                {
                    if (en == baseEn) enSwitchedLower++;
                    else enSwitchedTitle++;
                }
                else if (en == baseEn)
                {
                    missedEn.Add($"{en} ({ruTyped})");
                }

                bool fp = false;
                for (int len = 1; len <= en.Length; len++)
                {
                    var decMid = engine.EvaluateWord(en[..len], InputLanguage.English, isWordBoundary: false);
                    if (decMid.ShouldSwitch)
                    {
                        falsePositives.Add($"EN:{en} [mid:{en[..len]} -> {decMid.Reason}]");
                        fp = true;
                        break;
                    }
                }
                if (!fp && engine.EvaluateWord(en, InputLanguage.English, isWordBoundary: true).ShouldSwitch)
                    falsePositives.Add($"EN:{en} [end]");
            }
        }

        Assert.Empty(falsePositives);
        Assert.True(ruSwitchedLower >= 9990, $"RU lower={ruSwitchedLower}/10000, missed={string.Join(", ", missedRu.Take(20))}");
        Assert.True(ruSwitchedTitle >= 9990, $"RU title={ruSwitchedTitle}/10000");
        Assert.True(enSwitchedLower >= 9990, $"EN lower={enSwitchedLower}/10000, missed={string.Join(", ", missedEn.Take(20))}");
        Assert.True(enSwitchedTitle >= 9990, $"EN title={enSwitchedTitle}/10000");
    }

    [Fact]
    public void AppSettings_DefaultAbbreviationProtection_IsEnabled()
    {
        var settings = new AppSettings();
        Assert.False(settings.FixAbbreviations);
        Assert.True(settings.DontConvertCapitals);
    }

    [Theory]
    [InlineData("АдГ", InputLanguage.Russian)]
    [InlineData("АмГПГУ", InputLanguage.Russian)]
    [InlineData("ЗРДн", InputLanguage.Russian)]
    [InlineData("КнАГТУ", InputLanguage.Russian)]
    [InlineData("КУоАП", InputLanguage.Russian)]
    [InlineData("РПГшка", InputLanguage.Russian)]
    [InlineData("УлГТУ", InputLanguage.Russian)]
    [InlineData("БГАКФФД", InputLanguage.Russian)]
    [InlineData("ВГИАХМЗ", InputLanguage.Russian)]
    [InlineData("ВКНИИВОЛТ", InputLanguage.Russian)]
    [InlineData("ЦУДОРТРАНС", InputLanguage.Russian)]
    [InlineData("BATNEEC", InputLanguage.English)]
    [InlineData("CANSOFCOM", InputLanguage.English)]
    [InlineData("CENTCOM", InputLanguage.English)]
    [InlineData("LGBTQIA2", InputLanguage.English)]
    [InlineData("SOHCAHTOA", InputLanguage.English)]
    [InlineData("USLANTFLT", InputLanguage.English)]
    [InlineData("WYSIWYG", InputLanguage.English)]
    [InlineData("YKINMKBYKIOK", InputLanguage.English)]
    [InlineData("USB-A", InputLanguage.English)]
    [InlineData("USB-C", InputLanguage.English)]
    public void Abbreviations_MixedCaseAndLongAllCaps_NeverFalselySwitch(string abbreviation, InputLanguage lang)
    {
        var engine = CreateEngine();
        for (int len = 1; len <= abbreviation.Length; len++)
        {
            string prefix = abbreviation[..len];
            var decMid = engine.EvaluateWord(prefix, lang, isWordBoundary: false, dontConvertCapitals: true);
            Assert.False(decMid.ShouldSwitch,
                $"False mid-word switch on '{prefix}' (from '{abbreviation}'): converted='{decMid.ConvertedText}', reason='{decMid.Reason}'");
        }

        var decEnd = engine.EvaluateWord(abbreviation, lang, isWordBoundary: true, dontConvertCapitals: true);
        Assert.False(decEnd.ShouldSwitch,
            $"False boundary switch on '{abbreviation}': converted='{decEnd.ConvertedText}', reason='{decEnd.Reason}'");
    }

    [Fact]
    public void AbbreviationProtection_NonRegression_TyposAndNormalWordsStillWork()
    {
        var engine = CreateEngine();
        var correction = new Langify.Core.Corrections.TypingCorrectionEngine();

        // 2-leading-upper typo ("ПРивет") and inverted CapsLock ("пРИВЕТ")
        Assert.Equal("Привет", correction.TryFixTwoUpperLetters("ПРивет"));
        Assert.Equal("Привет", correction.TryFixInvertedCase("пРИВЕТ"));
        Assert.False(engine.EvaluateWord("ПРивет", InputLanguage.Russian, isWordBoundary: true, dontConvertCapitals: true).ShouldSwitch);
        Assert.False(engine.EvaluateWord("пРИВЕТ", InputLanguage.Russian, isWordBoundary: true, dontConvertCapitals: true).ShouldSwitch);

        var decTwoUpperWrongLayout = engine.EvaluateWord("GHbdtn", InputLanguage.English, isWordBoundary: true, dontConvertCapitals: true);
        Assert.True(decTwoUpperWrongLayout.ShouldSwitch, $"Expected 'GHbdtn' to switch, got reason='{decTwoUpperWrongLayout.Reason}'");
        Assert.Equal("ПРивет", decTwoUpperWrongLayout.ConvertedText);

        var decInvertedWrongLayout = engine.EvaluateWord("gHBDTN", InputLanguage.English, isWordBoundary: true, dontConvertCapitals: true);
        Assert.True(decInvertedWrongLayout.ShouldSwitch, $"Expected 'gHBDTN' to switch, got reason='{decInvertedWrongLayout.Reason}'");
        Assert.Equal("пРИВЕТ", decInvertedWrongLayout.ConvertedText);

        // Normal Title Case ("Ghbdtn" -> "Привет")
        var decTitle = engine.EvaluateWord("Ghbdtn", InputLanguage.English, isWordBoundary: true, dontConvertCapitals: true);
        Assert.True(decTitle.ShouldSwitch, $"Expected 'Ghbdtn' to switch, got reason='{decTitle.Reason}'");
        Assert.Equal("Привет", decTitle.ConvertedText);

        // Existing words ("ghbdtn", "руддщ")
        var decRu = engine.EvaluateWord("ghbdtn", InputLanguage.English, isWordBoundary: true, dontConvertCapitals: true);
        Assert.True(decRu.ShouldSwitch, $"Expected 'ghbdtn' to switch, got reason='{decRu.Reason}'");
        Assert.Equal("привет", decRu.ConvertedText);

        var decEn = engine.EvaluateWord("руддщ", InputLanguage.Russian, isWordBoundary: true, dontConvertCapitals: true);
        Assert.True(decEn.ShouldSwitch, $"Expected 'руддщ' to switch, got reason='{decEn.Reason}'");
        Assert.Equal("hello", decEn.ConvertedText);
    }

    [Fact]
    public void ExternalAbbreviations20000File_ZeroFalsePositives()
    {
        string path = @"C:\Users\Revan\.gemini\antigravity\brain\c48153b6-c328-4cfe-acad-fffe3b746d9f\.user_uploaded\media_1798703149314_4b13a47f.txt";
        if (!File.Exists(path)) return;

        var engine = CreateEngine();
        bool dontConvertCapitals = !new AppSettings().FixAbbreviations;

        var ruAbbrevs = new List<string>(10000);
        var enAbbrevs = new List<string>(10000);
        int section = 0; // 1 = RU, 2 = EN

        foreach (string rawLine in File.ReadLines(path, Encoding.UTF8))
        {
            string line = rawLine.Trim().TrimStart('\uFEFF');
            if (string.IsNullOrEmpty(line)) continue;
            if (line.StartsWith("РУССКИЕ СОКРАЩЕНИЯ", StringComparison.OrdinalIgnoreCase))
            {
                section = 1;
                continue;
            }
            if (line.StartsWith("ENGLISH ABBREVIATIONS", StringComparison.OrdinalIgnoreCase))
            {
                section = 2;
                continue;
            }
            if (line.StartsWith("Источники", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("Sources", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (section == 1) ruAbbrevs.Add(line);
            else if (section == 2) enAbbrevs.Add(line);
        }

        Assert.Equal(10000, ruAbbrevs.Count);
        Assert.Equal(10000, enAbbrevs.Count);

        var ruFalsePositives = new List<string>();
        foreach (string abbr in ruAbbrevs)
        {
            bool fp = false;
            for (int len = 1; len <= abbr.Length; len++)
            {
                string prefix = abbr[..len];
                var decMid = engine.EvaluateWord(prefix, InputLanguage.Russian, isWordBoundary: false, dontConvertCapitals: dontConvertCapitals);
                if (decMid.ShouldSwitch)
                {
                    ruFalsePositives.Add($"{abbr} [mid:{prefix} -> {decMid.ConvertedText} ({decMid.Reason})]");
                    fp = true;
                    break;
                }
            }
            if (!fp)
            {
                var decEnd = engine.EvaluateWord(abbr, InputLanguage.Russian, isWordBoundary: true, dontConvertCapitals: dontConvertCapitals);
                if (decEnd.ShouldSwitch)
                    ruFalsePositives.Add($"{abbr} [end -> {decEnd.ConvertedText} ({decEnd.Reason})]");
            }
        }

        var enFalsePositives = new List<string>();
        foreach (string abbr in enAbbrevs)
        {
            bool fp = false;
            for (int len = 1; len <= abbr.Length; len++)
            {
                string prefix = abbr[..len];
                var decMid = engine.EvaluateWord(prefix, InputLanguage.English, isWordBoundary: false, dontConvertCapitals: dontConvertCapitals);
                if (decMid.ShouldSwitch)
                {
                    enFalsePositives.Add($"{abbr} [mid:{prefix} -> {decMid.ConvertedText} ({decMid.Reason})]");
                    fp = true;
                    break;
                }
            }
            if (!fp)
            {
                var decEnd = engine.EvaluateWord(abbr, InputLanguage.English, isWordBoundary: true, dontConvertCapitals: dontConvertCapitals);
                if (decEnd.ShouldSwitch)
                    enFalsePositives.Add($"{abbr} [end -> {decEnd.ConvertedText} ({decEnd.Reason})]");
            }
        }

        Assert.True(ruFalsePositives.Count == 0,
            $"RU false positives: {ruFalsePositives.Count}/10000. First 30: {string.Join(", ", ruFalsePositives.Take(30))}");
        Assert.True(enFalsePositives.Count == 0,
            $"EN false positives: {enFalsePositives.Count}/10000. First 30: {string.Join(", ", enFalsePositives.Take(30))}");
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
