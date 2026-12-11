using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Langify.Core.Transforms;

/// <summary>
/// Converts numeric strings to Russian spell-out words (matching Punto Switcher's "Преобразовать число в текст":
/// supports integers up to vigintillion and optional currency rubles/kopecks).
/// </summary>
public static class NumberToTextConverter
{
    private static readonly string[] UnitsMasc =
        ["", "один", "два", "три", "четыре", "пять", "шесть", "семь", "восемь", "девять"];
    private static readonly string[] UnitsFem =
        ["", "одна", "две", "три", "четыре", "пять", "шесть", "семь", "восемь", "девять"];
    private static readonly string[] Teens =
        ["десять", "одиннадцать", "двенадцать", "тринадцать", "четырнадцать", "пятнадцать", "шестнадцать", "семнадцать", "восемнадцать", "девятнадцать"];
    private static readonly string[] Tens =
        ["", "", "двадцать", "тридцать", "сорок", "пятьдесят", "шестьдесят", "семьдесят", "восемьдесят", "девяносто"];
    private static readonly string[] Hundreds =
        ["", "сто", "двести", "триста", "четыреста", "пятьсот", "шестьсот", "семьсот", "восемьсот", "девятьсот"];

    private static readonly (string One, string Few, string Many, bool Feminine)[] Scales =
    [
        ("", "", "", false),
        ("тысяча", "тысячи", "тысяч", true),
        ("миллион", "миллиона", "миллионов", false),
        ("миллиард", "миллиарда", "миллиардов", false),
        ("триллион", "триллиона", "триллионов", false),
        ("квадриллион", "квадриллиона", "квадриллионов", false),
        ("квинтиллион", "квинтиллиона", "квинтиллионов", false),
        ("секстиллион", "секстиллиона", "секстиллионов", false),
        ("септиллион", "септиллиона", "септиллионов", false),
        ("октиллион", "октиллиона", "октиллионов", false),
        ("нониллион", "нониллиона", "нониллионов", false),
        ("дециллион", "дециллиона", "дециллионов", false),
        ("ундециллион", "ундециллиона", "ундециллионов", false),
        ("додециллион", "додециллиона", "додециллионов", false),
        ("тредециллион", "тредециллиона", "тредециллионов", false),
        ("кваттуордециллион", "кваттуордециллиона", "кваттуордециллионов", false),
        ("квиндециллион", "квиндециллиона", "квиндециллионов", false),
        ("седециллион", "седециллиона", "седециллионов", false),
        ("септдециллион", "септдециллиона", "септдециллионов", false),
        ("октодециллион", "октодециллиона", "октодециллионов", false),
        ("новемдециллион", "новемдециллиона", "новемдециллионов", false),
        ("вигинтиллион", "вигинтиллиона", "вигинтиллионов", false)
    ];

    public static string? TryConvert(string input, bool asCurrency = false)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        string cleaned = Regex.Replace(input.Trim(), @"[\s\u00A0_]", "");

        bool hasCurrencyHint = asCurrency || cleaned.EndsWith("р", StringComparison.OrdinalIgnoreCase) ||
                               cleaned.EndsWith("руб", StringComparison.OrdinalIgnoreCase) ||
                               cleaned.Contains("₽");
        cleaned = cleaned.Replace("₽", "").Replace("руб.", "", StringComparison.OrdinalIgnoreCase)
            .Replace("руб", "", StringComparison.OrdinalIgnoreCase).TrimEnd('р', 'Р', '.');

        bool negative = cleaned.StartsWith('-');
        if (negative || cleaned.StartsWith('+'))
            cleaned = cleaned[1..];

        var parts = cleaned.Split(['.', ',']);
        if (parts.Length > 2 || string.IsNullOrEmpty(parts[0]) || !parts[0].All(char.IsDigit))
            return null;
        if (parts.Length == 2 && !parts[1].All(char.IsDigit))
            return null;

        if (!BigInteger.TryParse(parts[0], out var intPart))
            return null;

        var sb = new StringBuilder();
        if (negative && intPart > 0)
            sb.Append("минус ");

        sb.Append(SpellInteger(intPart, feminineUnits: false));

        if (parts.Length == 2)
        {
            string fracStr = parts[1].PadRight(2, '0')[..2];
            int kopecks = int.Parse(fracStr);
            if (hasCurrencyHint || parts[1].Length <= 2)
            {
                sb.Append(' ').Append(Morph((int)(intPart % 100), "рубль", "рубля", "рублей"));
                sb.Append(' ').Append(SpellInteger(kopecks, feminineUnits: true));
                sb.Append(' ').Append(Morph(kopecks, "копейка", "копейки", "копеек"));
            }
        }
        else if (hasCurrencyHint)
        {
            sb.Append(' ').Append(Morph((int)(intPart % 100), "рубль", "рубля", "рублей"));
        }

        return sb.ToString();
    }

    public static string SpellInteger(BigInteger value, bool feminineUnits = false)
    {
        if (value == 0) return "ноль";

        var groups = new List<int>();
        var tmp = value;
        while (tmp > 0)
        {
            groups.Add((int)(tmp % 1000));
            tmp /= 1000;
        }

        if (groups.Count > Scales.Length)
            return value.ToString();

        var words = new List<string>();
        for (int idx = groups.Count - 1; idx >= 0; idx--)
        {
            int g = groups[idx];
            if (g == 0) continue;

            var scale = Scales[idx];
            bool fem = idx == 0 ? feminineUnits : scale.Feminine;
            words.Add(SpellGroup(g, fem));

            if (idx > 0)
                words.Add(Morph(g, scale.One, scale.Few, scale.Many));
        }

        return string.Join(" ", words);
    }

    private static string SpellGroup(int n, bool feminine)
    {
        var parts = new List<string>();
        int h = n / 100;
        int t = (n / 10) % 10;
        int u = n % 10;

        if (h > 0) parts.Add(Hundreds[h]);
        if (t == 1)
        {
            parts.Add(Teens[u]);
        }
        else
        {
            if (t >= 2) parts.Add(Tens[t]);
            if (u > 0) parts.Add((feminine ? UnitsFem : UnitsMasc)[u]);
        }
        return string.Join(" ", parts);
    }

    public static string Morph(int n, string one, string few, string many)
    {
        int mod100 = Math.Abs(n) % 100;
        int mod10 = mod100 % 10;
        if (mod100 is >= 11 and <= 19) return many;
        if (mod10 == 1) return one;
        if (mod10 is >= 2 and <= 4) return few;
        return many;
    }
}
