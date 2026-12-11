using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Langify.Core.Layout;
using Langify.Core.Models;

namespace Langify.Core.Switching;

public sealed record SwitchDecision(
    bool ShouldSwitch,
    string ConvertedText,
    InputLanguage TargetLanguage,
    string Reason);

public sealed class SwitchEngine
{
    private readonly List<SwitchRule> _userRules = new();
    private readonly List<SwitchRule> _builtInExceptions = new();
    private readonly List<SwitchRule> _builtInSwitchRules = new();
    private readonly HashSet<string> _plainTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly LanguageScorer _scorer = new();

    private static readonly Regex DigitsOrPunctOnly = new(@"^[\d\p{P}\p{S}\s]+$", RegexOptions.Compiled);
    private static readonly Regex ValidUrlLike = new(@"^(https?://|ftp://|mailto:|www\.)[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ValidEmailLike = new(@"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$", RegexOptions.Compiled);

    static SwitchEngine()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public IReadOnlyList<SwitchRule> UserRules => _userRules;
    public int BuiltInRuleCount => _builtInExceptions.Count + _builtInSwitchRules.Count + _plainTriggers.Count;

    public void LoadBuiltInData(string dataDirectory)
    {
        _builtInExceptions.Clear();
        _builtInSwitchRules.Clear();
        _plainTriggers.Clear();

        string rulesPath = Path.Combine(dataDirectory, "rules.dat");
        if (File.Exists(rulesPath))
            LoadRuleLines(File.ReadAllLines(rulesPath, Encoding.UTF8));

        string triggersPath = Path.Combine(dataDirectory, "triggers.dat");
        if (File.Exists(triggersPath))
        {
            foreach (var line in File.ReadAllLines(triggersPath, Encoding.UTF8))
            {
                var trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("#"))
                    _plainTriggers.Add(trimmed);
            }
        }

        // Optional: if user placed an original Punto Switcher ps.dat in dataDirectory, load it cleanly too
        string psDatPath = Path.Combine(dataDirectory, "ps.dat");
        if (File.Exists(psDatPath))
            LoadPuntoPsDat(psDatPath);
    }

    /// <summary>
    /// Parses Punto Switcher ps.dat format (CP1251 XOR 0xAA, _B/_E/_P/_C/_A/_PD flags).
    /// </summary>
    public void LoadPuntoPsDat(string filePath)
    {
        byte[] raw = File.ReadAllBytes(filePath);
        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i] != 0x0D && raw[i] != 0x0A)
                raw[i] ^= 0xAA;
        }
        var cp1251 = Encoding.GetEncoding(1251);
        string text = cp1251.GetString(raw);
        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        LoadRuleLines(lines);
    }

    public void LoadRuleLines(IEnumerable<string> lines)
    {
        foreach (var rawLine in lines)
        {
            if (string.IsNullOrWhiteSpace(rawLine)) continue;
            string line = rawLine.TrimEnd('\r', '\n');
            if (line.StartsWith("PSVersion=", StringComparison.OrdinalIgnoreCase) || line.StartsWith("#"))
                continue;

            if (line.StartsWith("_"))
            {
                int sp = line.IndexOf(' ');
                if (sp <= 1 || sp == line.Length - 1) continue;
                string flags = line[1..sp];
                string pattern = line[(sp + 1)..];

                if (flags.Contains('D')) // _PD single letters -> exception exact
                {
                    _builtInExceptions.Add(new SwitchRule
                    {
                        Pattern = pattern,
                        MatchType = RuleMatchType.Exact,
                        CaseSensitive = flags.Contains('C'),
                        Action = RuleAction.DoNotSwitch
                    });
                    continue;
                }

                bool isException = flags.Contains('E');
                bool caseSens = flags.Contains('C');
                bool starts = flags.Contains('B');
                bool ends = flags.Contains('P');
                bool immediate = flags.Contains('A');

                RuleMatchType matchType = (starts, ends) switch
                {
                    (true, true) => RuleMatchType.Exact,
                    (true, false) => RuleMatchType.StartsWith,
                    (false, true) => isException ? RuleMatchType.Exact : RuleMatchType.StartsWith,
                    _ => RuleMatchType.Contains
                };

                var rule = new SwitchRule
                {
                    Pattern = pattern,
                    MatchType = matchType,
                    CaseSensitive = caseSens,
                    Action = isException ? RuleAction.DoNotSwitch : RuleAction.Switch,
                    Immediate = immediate
                };

                if (isException) _builtInExceptions.Add(rule);
                else _builtInSwitchRules.Add(rule);
            }
            else
            {
                _plainTriggers.Add(line);
            }
        }
    }

    public void LoadUserRules(string userDicPath)
    {
        _userRules.Clear();
        if (!File.Exists(userDicPath)) return;
        try
        {
            var json = File.ReadAllText(userDicPath, Encoding.UTF8);
            var list = JsonSerializer.Deserialize<List<SwitchRule>>(json);
            if (list != null)
            {
                foreach (var r in list) r.IsUserRule = true;
                _userRules.AddRange(list);
            }
        }
        catch { /* ignore malformed user file */ }
    }

    public void SaveUserRules(string userDicPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(userDicPath)!);
        var json = JsonSerializer.Serialize(_userRules, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(userDicPath, json, Encoding.UTF8);
    }

    public void AddOrUpdateUserRule(SwitchRule rule)
    {
        rule.IsUserRule = true;
        var existing = _userRules.FirstOrDefault(r =>
            string.Equals(r.Pattern, rule.Pattern, StringComparison.OrdinalIgnoreCase) &&
            r.MatchType == rule.MatchType);
        if (existing != null)
        {
            existing.CaseSensitive = rule.CaseSensitive;
            existing.Action = rule.Action;
        }
        else
        {
            _userRules.Add(rule);
        }
    }

    public void RemoveUserRule(SwitchRule rule) => _userRules.Remove(rule);

    public SwitchDecision EvaluateWord(
        string word,
        InputLanguage currentLang,
        bool isWordBoundary,
        bool dontConvertCapitals = true,
        bool detectPasswords = true,
        bool onlyRusEng = true)
    {
        if (string.IsNullOrEmpty(word))
            return NoSwitch();

        if (onlyRusEng && currentLang == InputLanguage.Other)
            return NoSwitch();

        if (DigitsOrPunctOnly.IsMatch(word))
            return NoSwitch();

        if (ValidUrlLike.IsMatch(word) || ValidEmailLike.IsMatch(word))
            return NoSwitch();

        // Don't switch all-caps acronyms when DontConvertCapitals is active (unless single word typed completely wrong like GHBDTN? Wait: Punto's DontConvertCapitals skips abbreviations like IBM, NASA, URL, HTTP, СССР)
        if (dontConvertCapitals && IsAllCapsAbbreviation(word))
            return NoSwitch();

        // Password heuristic: mixed digits + uppercase + lowercase + special chars with no clear word pattern
        if (detectPasswords && LooksLikePassword(word))
            return NoSwitch();

        // 1. User rules (highest priority)
        foreach (var rule in _userRules)
        {
            if (rule.Matches(word))
            {
                if (rule.Action == RuleAction.DoNotSwitch)
                    return NoSwitch("UserException");
                return BuildSwitch(word, currentLang, "UserRule");
            }
        }

        // 2. Built-in DoNotSwitch exceptions
        foreach (var ex in _builtInExceptions)
        {
            if (ex.Matches(word))
                return NoSwitch("BuiltInException");
        }

        // 3. Immediate triggers (work even before space, e.g. "ццц" -> "www", "реез" -> "http", ".exe" in RU)
        foreach (var rule in _builtInSwitchRules)
        {
            if (rule.Immediate && rule.Matches(word))
                return BuildSwitch(word, currentLang, "ImmediateRule");
        }

        if (!isWordBoundary)
            return NoSwitch();

        // 4. Built-in Switch rules (StartsWith / Exact / Contains)
        foreach (var rule in _builtInSwitchRules)
        {
            if (!rule.Immediate && rule.Matches(word))
                return BuildSwitch(word, currentLang, "BuiltInRule");
        }

        // 5. Plain substring n-gram triggers
        if (word.Length >= 2)
        {
            foreach (var trig in _plainTriggers)
            {
                if (word.Contains(trig, StringComparison.OrdinalIgnoreCase))
                    return BuildSwitch(word, currentLang, $"Trigger:{trig}");
            }
        }

        // 6. Phonotactic n-gram scorer fallback
        if (_scorer.ShouldSwitchByScore(word, currentLang, out string converted, out InputLanguage targetLang))
            return new SwitchDecision(true, converted, targetLang, "LanguageScorer");

        return NoSwitch();
    }

    private static SwitchDecision BuildSwitch(string word, InputLanguage currentLang, string reason)
    {
        if (currentLang == InputLanguage.English)
            return new SwitchDecision(true, LayoutMapper.ConvertEnToRu(word), InputLanguage.Russian, reason);
        if (currentLang == InputLanguage.Russian)
            return new SwitchDecision(true, LayoutMapper.ConvertRuToEn(word), InputLanguage.English, reason);

        string conv = LayoutMapper.ConvertAuto(word, out var target);
        return new SwitchDecision(true, conv, target, reason);
    }

    private static SwitchDecision NoSwitch(string reason = "") =>
        new(false, string.Empty, InputLanguage.Unknown, reason);

    private static bool IsAllCapsAbbreviation(string word)
    {
        if (word.Length < 2 || word.Length > 6) return false;
        int upperLetters = 0;
        foreach (char c in word)
        {
            if (LayoutMapper.IsAsciiLetter(c) || LayoutMapper.IsCyrillicLetter(c))
            {
                if (!char.IsUpper(c)) return false;
                upperLetters++;
            }
            else if (!char.IsDigit(c))
            {
                return false;
            }
        }
        return upperLetters >= 2;
    }

    private static bool LooksLikePassword(string word)
    {
        if (word.Length < 6) return false;
        bool hasDigit = false, hasUpper = false, hasLower = false, hasSym = false;
        foreach (char c in word)
        {
            if (char.IsDigit(c)) hasDigit = true;
            else if (char.IsUpper(c)) hasUpper = true;
            else if (char.IsLower(c)) hasLower = true;
            else if (c is '!' or '@' or '#' or '$' or '%' or '^' or '&' or '*' or '_' or '+' or '=') hasSym = true;
        }
        int classes = (hasDigit ? 1 : 0) + (hasUpper ? 1 : 0) + (hasLower ? 1 : 0) + (hasSym ? 1 : 0);
        return classes >= 3 && hasDigit;
    }
}
