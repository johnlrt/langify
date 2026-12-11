using System.Text;
using Langify.Core.Models;

namespace Langify.Core.Layout;

/// <summary>
/// Complete bidirectional QWERTY (US English) <-> ЙЦУКЕН (Russian) physical key mapping.
/// </summary>
public static class LayoutMapper
{
    private const string EnChars =
        "`qwertyuiop[]asdfghjkl;'zxcvbnm,.~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>?@#$^&/";

    private const string RuChars =
        "ёйцукенгшщзхъфывапролджэячсмитьбюЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,\"№;:?.";

    private static readonly Dictionary<char, char> EnToRuMap = new();
    private static readonly Dictionary<char, char> RuToEnMap = new();

    static LayoutMapper()
    {
        for (int i = 0; i < EnChars.Length; i++)
        {
            char en = EnChars[i];
            char ru = RuChars[i];
            EnToRuMap.TryAdd(en, ru);
            RuToEnMap.TryAdd(ru, en);
        }
        // Handle '/' -> '.' and '?' -> ',' ambiguity cleanly when converting RU -> EN:
        // '.' on Russian keyboard is physical '/', ',' is physical '?'
        RuToEnMap['.'] = '/';
        RuToEnMap[','] = '?';
    }

    public static string ConvertEnToRu(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            sb.Append(EnToRuMap.TryGetValue(c, out char mapped) ? mapped : c);
        }
        return sb.ToString();
    }

    public static string ConvertRuToEn(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            sb.Append(RuToEnMap.TryGetValue(c, out char mapped) ? mapped : c);
        }
        return sb.ToString();
    }

    public static string ConvertAuto(string input, out InputLanguage targetLanguage)
    {
        if (string.IsNullOrEmpty(input))
        {
            targetLanguage = InputLanguage.Unknown;
            return input;
        }

        int enLetters = 0;
        int ruLetters = 0;
        foreach (char c in input)
        {
            if (IsAsciiLetter(c)) enLetters++;
            else if (IsCyrillicLetter(c)) ruLetters++;
        }

        if (ruLetters > enLetters)
        {
            targetLanguage = InputLanguage.English;
            return ConvertRuToEn(input);
        }

        if (enLetters > 0)
        {
            targetLanguage = InputLanguage.Russian;
            return ConvertEnToRu(input);
        }

        // Punctuation-only fallback: check if it contains Russian-specific symbols like № or ё
        if (input.Any(c => c == '№' || c == 'ё' || c == 'Ё'))
        {
            targetLanguage = InputLanguage.English;
            return ConvertRuToEn(input);
        }

        targetLanguage = InputLanguage.Russian;
        return ConvertEnToRu(input);
    }

    public static ScriptType DetectScript(string text)
    {
        bool hasEn = false;
        bool hasRu = false;
        foreach (char c in text)
        {
            if (IsAsciiLetter(c)) hasEn = true;
            else if (IsCyrillicLetter(c)) hasRu = true;
            if (hasEn && hasRu) return ScriptType.Mixed;
        }
        if (hasEn) return ScriptType.English;
        if (hasRu) return ScriptType.Russian;
        return ScriptType.Neutral;
    }

    public static bool IsAsciiLetter(char c) =>
        (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

    public static bool IsCyrillicLetter(char c) =>
        (c >= 'а' && c <= 'я') || (c >= 'А' && c <= 'Я') || c == 'ё' || c == 'Ё';

    public static bool IsWordChar(char c) =>
        IsAsciiLetter(c) || IsCyrillicLetter(c) || char.IsDigit(c) ||
        c is '[' or ']' or '{' or '}' or ';' or ':' or '\'' or '"' or ',' or '.' or '<' or '>' or '`' or '~' or '/';
}
