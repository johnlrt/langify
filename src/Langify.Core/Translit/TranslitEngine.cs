using System.Text;
using Langify.Core.Layout;
using Langify.Core.Models;

namespace Langify.Core.Translit;

public sealed class TranslitRule
{
    public string Source { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
}

public sealed class TranslitEngine
{
    public List<TranslitRule> EnToRuRules { get; } = new();
    public List<TranslitRule> RuToEnRules { get; } = new();

    public void Load(string dataDirectory, string userDataDirectory)
    {
        EnToRuRules.Clear();
        RuToEnRules.Clear();

        string userEn = Path.Combine(userDataDirectory, "translit-en.dat");
        string defaultEn = Path.Combine(dataDirectory, "translit-en.dat");
        LoadFile(File.Exists(userEn) ? userEn : defaultEn, EnToRuRules);

        string userRu = Path.Combine(userDataDirectory, "translit-ru.dat");
        string defaultRu = Path.Combine(dataDirectory, "translit-ru.dat");
        LoadFile(File.Exists(userRu) ? userRu : defaultRu, RuToEnRules);
    }

    public void Save(string userDataDirectory)
    {
        Directory.CreateDirectory(userDataDirectory);
        SaveFile(Path.Combine(userDataDirectory, "translit-en.dat"), EnToRuRules);
        SaveFile(Path.Combine(userDataDirectory, "translit-ru.dat"), RuToEnRules);
    }

    private static void LoadFile(string path, List<TranslitRule> target)
    {
        if (!File.Exists(path)) return;
        foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("#")) continue;
            int eq = raw.IndexOf('=');
            if (eq <= 0) continue;
            target.Add(new TranslitRule
            {
                Source = raw[..eq],
                Target = raw[(eq + 1)..]
            });
        }
    }

    private static void SaveFile(string path, List<TranslitRule> rules)
    {
        var lines = rules.Select(r => $"{r.Source}={r.Target}");
        File.WriteAllLines(path, lines, Encoding.UTF8);
    }

    public string TransliterateAuto(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var script = LayoutMapper.DetectScript(text);
        return script == ScriptType.Russian
            ? TransliterateRuToEn(text)
            : TransliterateEnToRu(text);
    }

    public string TransliterateEnToRu(string text) => ApplyRules(text, EnToRuRules);

    public string TransliterateRuToEn(string text) => ApplyRules(text, RuToEnRules);

    private static string ApplyRules(string text, List<TranslitRule> rules)
    {
        if (string.IsNullOrEmpty(text) || rules.Count == 0)
            return text;

        var sb = new StringBuilder(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            TranslitRule? best = null;
            bool exactMatchCase = false;

            // Ordered greedy match: exact-case match first, then case-insensitive longest
            foreach (var r in rules)
            {
                if (i + r.Source.Length > text.Length) continue;
                if (string.Compare(text, i, r.Source, 0, r.Source.Length, StringComparison.Ordinal) == 0)
                {
                    if (best == null || !exactMatchCase || r.Source.Length > best.Source.Length)
                    {
                        best = r;
                        exactMatchCase = true;
                    }
                }
                else if (!exactMatchCase &&
                         string.Compare(text, i, r.Source, 0, r.Source.Length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    if (best == null || r.Source.Length > best.Source.Length)
                        best = r;
                }
            }

            if (best != null)
            {
                string rep = best.Target;
                if (!exactMatchCase && best.Source.Length > 0 && rep.Length > 0)
                {
                    bool allSrcUpper = text.Substring(i, best.Source.Length).All(c => !char.IsLetter(c) || char.IsUpper(c));
                    bool firstSrcUpper = char.IsUpper(text[i]);
                    if (allSrcUpper && best.Source.Length > 1)
                        rep = rep.ToUpper();
                    else if (firstSrcUpper)
                        rep = char.ToUpper(rep[0]) + rep[1..];
                    else
                        rep = rep.ToLower();
                }
                sb.Append(rep);
                i += best.Source.Length;
            }
            else
            {
                sb.Append(text[i]);
                i++;
            }
        }
        return sb.ToString();
    }
}
