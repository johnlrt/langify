using System.Text;

namespace Langify.Core.Transforms;

public static class CaseConverter
{
    public static string InvertCase(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsUpper(c)) sb.Append(char.ToLower(c));
            else if (char.IsLower(c)) sb.Append(char.ToUpper(c));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    public static string CycleCase(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        var letters = text.Where(char.IsLetter).ToList();
        if (letters.Count == 0) return text;

        bool allLower = letters.All(char.IsLower);
        bool allUpper = letters.All(char.IsUpper);

        if (allLower)
            return text.ToUpper();

        if (allUpper)
            return ToTitleCase(text);

        return text.ToLower();
    }

    public static string ToTitleCase(string text)
    {
        var sb = new StringBuilder(text.Length);
        bool newWord = true;
        foreach (char c in text)
        {
            if (char.IsLetter(c))
            {
                sb.Append(newWord ? char.ToUpper(c) : char.ToLower(c));
                newWord = false;
            }
            else
            {
                sb.Append(c);
                if (char.IsWhiteSpace(c) || c is '-' or '/' or '.')
                    newWord = true;
            }
        }
        return sb.ToString();
    }
}
