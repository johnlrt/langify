using Langify.Core.Layout;

namespace Langify.Core.Corrections;

public sealed class TypingCorrectionEngine
{
    /// <summary>
    /// Fixes two leading capital letters followed by lowercase letters:
    /// "ПРивет" -> "Привет", "HEllo" -> "Hello".
    /// Skips short abbreviations (length &lt;= 2) or all-caps words like "HTTP", "СССР".
    /// </summary>
    public string? TryFixTwoUpperLetters(string word)
    {
        if (string.IsNullOrEmpty(word) || word.Length < 3)
            return null;

        if (!IsLetter(word[0]) || !IsLetter(word[1]) || !IsLetter(word[2]))
            return null;

        if (!char.IsUpper(word[0]) || !char.IsUpper(word[1]) || !char.IsLower(word[2]))
            return null;

        // Make sure remaining letters are predominantly lowercase (avoid fixing "MCdonalds" -> only if rest lowercase)
        for (int i = 2; i < word.Length; i++)
        {
            if (IsLetter(word[i]) && char.IsUpper(word[i]))
                return null;
        }

        return string.Concat(word[0], char.ToLower(word[1]), word[2..]);
    }

    /// <summary>
    /// Fixes accidental CapsLock inversion: "пРИВЕТ" -> "Привет", "hELLO" -> "Hello".
    /// Triggers when first character is lowercase and all remaining letters (at least 2) are uppercase.
    /// </summary>
    public string? TryFixInvertedCase(string word)
    {
        if (string.IsNullOrEmpty(word) || word.Length < 3)
            return null;

        if (!IsLetter(word[0]) || !char.IsLower(word[0]))
            return null;

        int upperCount = 0;
        foreach (char c in word[1..])
        {
            if (IsLetter(c))
            {
                if (!char.IsUpper(c)) return null;
                upperCount++;
            }
        }

        if (upperCount < 2)
            return null;

        return char.ToUpper(word[0]) + word[1..].ToLower();
    }

    private static bool IsLetter(char c) =>
        LayoutMapper.IsAsciiLetter(c) || LayoutMapper.IsCyrillicLetter(c);
}
