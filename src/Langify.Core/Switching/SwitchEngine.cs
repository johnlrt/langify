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

    // O(1) indexes for built-in rules & triggers
    private readonly HashSet<string> _exactExceptions = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _exactExceptionsCS = new(StringComparer.Ordinal);
    private readonly HashSet<string> _exceptionPrefixes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SwitchRule> _patternExceptions = new();

    private readonly List<SwitchRule> _immediateRules = new();
    private readonly HashSet<string> _exactSwitch = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _exactSwitchCS = new(StringComparer.Ordinal);
    private readonly HashSet<string> _beginSwitch = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _beginSwitchCS = new(StringComparer.Ordinal);
    private readonly HashSet<string> _plainTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _plainSwitchCS = new(StringComparer.Ordinal);
    private readonly List<SwitchRule> _complexSwitchRules = new();

    private int _minTriggerLen = 2;
    private int _maxTriggerLen = 6;
    private int _minBeginLen = 2;
    private int _maxBeginLen = 8;

    private readonly LanguageScorer _scorer = new();

    private static readonly Regex DigitsOrPunctOnly = new(@"^[\d\p{P}\p{S}\s]+$", RegexOptions.Compiled);
    private static readonly Regex ValidUrlLike = new(@"^(https?://|ftp://|mailto:|www\.)[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ValidEmailLike = new(@"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$", RegexOptions.Compiled);

    static SwitchEngine()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public IReadOnlyList<SwitchRule> UserRules => _userRules;

    public int BuiltInRuleCount =>
        _exactExceptions.Count + _exactExceptionsCS.Count + _patternExceptions.Count +
        _immediateRules.Count + _exactSwitch.Count + _exactSwitchCS.Count +
        _beginSwitch.Count + _beginSwitchCS.Count +
        _plainTriggers.Count + _plainSwitchCS.Count + _complexSwitchRules.Count;

    public void LoadBuiltInData(string dataDirectory)
    {
        _exactExceptions.Clear();
        _exactExceptionsCS.Clear();
        _exceptionPrefixes.Clear();
        _patternExceptions.Clear();
        _immediateRules.Clear();
        _exactSwitch.Clear();
        _exactSwitchCS.Clear();
        _beginSwitch.Clear();
        _beginSwitchCS.Clear();
        _plainTriggers.Clear();
        _plainSwitchCS.Clear();
        _complexSwitchRules.Clear();
        _minTriggerLen = 2;
        _maxTriggerLen = 6;
        _minBeginLen = 2;
        _maxBeginLen = 8;

        string rulesPath = Path.Combine(dataDirectory, "rules.dat");
        if (File.Exists(rulesPath))
            LoadRuleLines(File.ReadAllLines(rulesPath, Encoding.UTF8));

        string triggersPath = Path.Combine(dataDirectory, "triggers.dat");
        if (File.Exists(triggersPath))
        {
            foreach (var line in File.ReadAllLines(triggersPath, Encoding.UTF8))
            {
                var trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith('#'))
                    AddPlainTrigger(trimmed);
            }
        }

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
            if (line.StartsWith("PSVersion=", StringComparison.OrdinalIgnoreCase) || line.StartsWith('#'))
                continue;

            if (line.StartsWith('_'))
            {
                int sp = line.IndexOf(' ');
                if (sp <= 1 || sp == line.Length - 1) continue;
                string flags = line[1..sp];
                string pattern = line[(sp + 1)..];

                if (flags.Contains('D'))
                {
                    _exactExceptions.Add(pattern);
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

                if (isException)
                {
                    if (matchType == RuleMatchType.Exact)
                    {
                        if (caseSens) _exactExceptionsCS.Add(pattern);
                        else _exactExceptions.Add(pattern);
                        IndexExceptionPrefixes(pattern);
                    }
                    else
                    {
                        _patternExceptions.Add(rule);
                        if (matchType == RuleMatchType.StartsWith)
                            IndexExceptionPrefixes(pattern);
                    }
                }
                else if (immediate)
                {
                    _immediateRules.Add(rule);
                }
                else if (matchType == RuleMatchType.StartsWith)
                {
                    if (caseSens) _beginSwitchCS.Add(pattern);
                    else _beginSwitch.Add(pattern);
                    _minBeginLen = Math.Min(_minBeginLen, pattern.Length);
                    _maxBeginLen = Math.Max(_maxBeginLen, pattern.Length);
                }
                else if (matchType == RuleMatchType.Contains)
                {
                    if (caseSens) _plainSwitchCS.Add(pattern);
                    else AddPlainTrigger(pattern);
                }
                else if (matchType == RuleMatchType.Exact)
                {
                    if (caseSens) _exactSwitchCS.Add(pattern);
                    else _exactSwitch.Add(pattern);
                }
                else
                {
                    _complexSwitchRules.Add(rule);
                }
            }
            else
            {
                AddPlainTrigger(line);
            }
        }
    }

    private void AddPlainTrigger(string trigger)
    {
        if (string.IsNullOrEmpty(trigger)) return;
        _plainTriggers.Add(trigger);
        if (trigger.Length < _minTriggerLen) _minTriggerLen = trigger.Length;
        if (trigger.Length > _maxTriggerLen) _maxTriggerLen = trigger.Length;
    }

    private void IndexExceptionPrefixes(string pattern)
    {
        for (int len = 2; len <= pattern.Length; len++)
            _exceptionPrefixes.Add(pattern[..len]);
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

        if (dontConvertCapitals && IsAbbreviation(word, isWordBoundary))
            return NoSwitch();

        if (detectPasswords && LooksLikePassword(word))
            return NoSwitch();

        // 1. User rules (highest priority)
        foreach (var rule in _userRules)
        {
            if (rule.Matches(word))
            {
                if (rule.Action == RuleAction.DoNotSwitch)
                    return NoSwitch("UserException");
                if (isWordBoundary || rule.MatchType != RuleMatchType.Exact)
                    return BuildSwitch(word, currentLang, "UserRule");
            }
        }

        // 2. Built-in exceptions (fast O(1) checks first)
        if (_exactExceptions.Contains(word) || _exactExceptionsCS.Contains(word))
            return NoSwitch("BuiltInException");

        foreach (var ex in _patternExceptions)
        {
            if (ex.Matches(word))
                return NoSwitch("BuiltInException");
        }

        // Wait if user is mid-word typing a known exception (e.g. "#ifdef", "bdsm", "dlya")
        if (!isWordBoundary && _exceptionPrefixes.Contains(word))
            return NoSwitch("ExceptionPrefix");

        // 3. Immediate rules (_A)
        foreach (var rule in _immediateRules)
        {
            if (rule.Matches(word))
                return BuildSwitch(word, currentLang, "ImmediateRule");
        }

        // Normalize shifted English punctuation keys that map to lowercase Russian letters (БЮЖЭХЪЁ -> ,.;'[]`)
        string lookup = currentLang == InputLanguage.English ? NormalizeEnKeyboardLower(word) : word;

        // 4. Begin-of-word rules (_B) — active both mid-word (len >= 2) and at word boundary
        if (lookup.Length >= _minBeginLen)
        {
            int maxP = Math.Min(lookup.Length, _maxBeginLen);
            for (int len = _minBeginLen; len <= maxP; len++)
            {
                string prefix = lookup[..len];
                string prefixCs = word[..len];
                if (_beginSwitch.Contains(prefix) || _beginSwitchCS.Contains(prefixCs))
                    return BuildSwitch(word, currentLang, $"Begin:{prefix}");
            }
        }

        // 5. Instant n-gram triggers (O(1) substring scan for 2..maxTriggerLen)
        if (lookup.Length >= _minTriggerLen)
        {
            int maxLen = Math.Min(lookup.Length, _maxTriggerLen);
            if (!isWordBoundary)
            {
                // Mid-word: check suffixes ending at the newly typed character first for O(maxLen) speed
                for (int len = _minTriggerLen; len <= maxLen; len++)
                {
                    string sub = lookup[^len..];
                    string subCs = word[^len..];
                    if (_plainTriggers.Contains(sub) || _plainSwitchCS.Contains(subCs))
                        return BuildSwitch(word, currentLang, $"Trigger:{sub}");
                }
            }
            else
            {
                for (int i = 0; i <= lookup.Length - _minTriggerLen; i++)
                {
                    int limit = Math.Min(maxLen, lookup.Length - i);
                    for (int len = _minTriggerLen; len <= limit; len++)
                    {
                        string sub = lookup.Substring(i, len);
                        string subCs = word.Substring(i, len);
                        if (_plainTriggers.Contains(sub) || _plainSwitchCS.Contains(subCs))
                            return BuildSwitch(word, currentLang, $"Trigger:{sub}");
                    }
                }
            }
        }

        if (isWordBoundary)
        {
            if (_exactSwitch.Contains(lookup) || _exactSwitchCS.Contains(word))
                return BuildSwitch(word, currentLang, $"Exact:{lookup}");

            foreach (var rule in _complexSwitchRules)
            {
                if (rule.Matches(word))
                    return BuildSwitch(word, currentLang, "BuiltInRule");
            }
        }

        // 6. Phonotactic scorer (strict mid-word threshold at len >= 4, standard at word boundary)
        if (!isWordBoundary)
        {
            if (word.Length >= 4 && _scorer.ShouldSwitchByScore(word, currentLang, out string convMid, out InputLanguage tgtMid, minMargin: 5.5))
                return new SwitchDecision(true, convMid, tgtMid, "LanguageScorerMid");
            return NoSwitch();
        }

        if (_scorer.ShouldSwitchByScore(word, currentLang, out string converted, out InputLanguage targetLang, minMargin: 3.2))
            return new SwitchDecision(true, converted, targetLang, "LanguageScorer");

        return NoSwitch();
    }

    private static string NormalizeEnKeyboardLower(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            sb.Append(c switch
            {
                '<' => ',',
                '>' => '.',
                ':' => ';',
                '"' => '\'',
                '{' => '[',
                '}' => ']',
                '~' => '`',
                _ => char.ToLowerInvariant(c)
            });
        }
        return sb.ToString();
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

    private static bool IsAbbreviation(string word, bool isWordBoundary)
    {
        if (word.Length < 2 || word.Length > 16) return false;

        int upperLetters = 0;
        int lowerLetters = 0;
        int leadingUpper = 0;
        bool seenLower = false;
        bool upperAfterLower = false;
        bool inLeadingUpper = true;

        foreach (char c in word)
        {
            if (LayoutMapper.IsAsciiLetter(c) || LayoutMapper.IsCyrillicLetter(c))
            {
                if (char.IsUpper(c))
                {
                    upperLetters++;
                    if (seenLower)
                        upperAfterLower = true;
                    if (inLeadingUpper)
                        leadingUpper++;
                }
                else
                {
                    lowerLetters++;
                    seenLower = true;
                    inLeadingUpper = false;
                }
            }
            else if (char.IsDigit(c) || c == '-')
            {
                inLeadingUpper = false;
            }
            else
            {
                return false;
            }
        }

        if (upperLetters < 2)
            return false;

        // All-caps abbreviation (e.g. HTTP, СССР, WYSIWYG, ЦУДОРТРАНС, USB-C, LGBTQIA2)
        if (lowerLetters == 0)
            return true;

        // Exclude accidental CapsLock inversion (1 leading lowercase followed by >= 4 uppercase letters,
        // e.g. "пРИВЕТ", "hELLO") while still protecting short acronyms like "иРНК", "мРНК", "iOS", "mRNA".
        if (lowerLetters == 1 && char.IsLower(word[0]) && upperLetters >= 4)
            return false;

        // Mid-word deferral for 2-leading-upper + 1-lower prefixes (e.g. "КУо" before "КУоАП"):
        // wait for the next char or word boundary so mixed-case acronyms don't falsely switch mid-word,
        // while 2-leading-upper typos like "ПРивет" / "GHbdtn" still resolve on the 4th char or boundary.
        if (!isWordBoundary && leadingUpper == 2 && upperLetters == 2 && lowerLetters == 1)
            return true;

        // Mixed-case abbreviations:
        // (a) uppercase letter after a lowercase letter (e.g. АдГ, АмГПГУ, КнАГТУ, КУоАП, УлГТУ, IaaS, PaaS, WiFi)
        // (b) >= 3 uppercase letters and more uppercase than lowercase (e.g. ЗРДн, PCIe, NVMe)
        // (c) starts with 3+ uppercase letters followed by lowercase suffix (e.g. РПГшка)
        // Note: 2-leading-upper typos like "ПРивет" / "HEllo" return false so FixTwoUpperLetters still applies.
        return upperAfterLower
            || (upperLetters >= 3 && upperLetters > lowerLetters)
            || leadingUpper >= 3;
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
