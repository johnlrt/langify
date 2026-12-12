using Langify.Core.Layout;
using Langify.Core.Models;

namespace Langify.Core.Switching;

/// <summary>
/// Phonotactic &amp; n-gram language plausibility scorer for EN vs RU.
/// Used both alongside rule tables and as fallback when no explicit rule hits.
/// </summary>
public sealed class LanguageScorer
{
    private static readonly HashSet<string> CommonEnBigrams = new(StringComparer.Ordinal)
    {
        "th","he","in","er","an","re","on","at","en","nd","ti","es","or","te","of","ed","is","it","al","ar",
        "st","to","nt","ng","se","ha","as","ou","io","le","ve","co","me","de","hi","ri","ro","ic","ne","ea",
        "ra","ce","li","ch","ll","be","ma","si","om","ur","ca","el","ta","la","ns","di","fo","ho","pe","ec",
        "pr","no","ct","us","ac","ot","il","tr","ly","nc","et","ut","ss","so","rs","un","lo","wa","ge","ie",
        "wh","ee","wi","em","ad","ol","rt","po","we","na","ul","ni","ts","mo","ow","pa","ai","sh","pl","ig",
        "id","ev","bl","ke","os","im","ov","ex","ep","ck","oo","qu","ph","gr","cr","br","fr","dr","sp","sw",
        "gh","ht","ey","ye","bu","uy","fu","ue","bb","dd","dy","ff","ft","ty","rk","nn","ny","eb","bc","tu",
        "kr","cy","pt","nk","ba","bo","ob","fi","if","kn","ei","od","ry","jo","oh","hn","am","my","sy","ay",
        "oy","ui","oi","au","aw","ew","gg","mm","pp","rr","tt","zz","mp","mb","lk","lt","ld","lf","lp","rn",
        "rm","rd","rp","rb","rg","rf","rv","sm","sn","sl","sc","sk","tw","wr","xt","xp","xc","by","fe","wo",
        "go","do","gu","ju","lu","mu","nu","pu","ru","su","du","cu","hu","ku","fa","ga","ja","ka","va","ya",
        "za","bi","ci","gi","ki","mi","pi","vi","fl","gl","cl","oa","eu","tc","ap","ia","xi","xy"
    };

    private static readonly HashSet<string> CommonRuBigrams = new(StringComparer.Ordinal)
    {
        "ст","но","то","на","ен","ов","ни","ра","ко","ро","во","по","ос","не","ре","пр","го","ор","ер","ал",
        "ет","ли","та","те","от","ес","ка","ин","он","ва","ел","ат","ом","де","ан","од","ла","ри","ие","ло",
        "ть","ле","ск","ак","ль","об","ол","ве","до","за","ны","тр","ит","их","ем","да","ам","вы","ии","ти",
        "ми","ед","ся","сл","ис","ок","со","ас","ви","че","ме","мо","им","ей","бо","ег","ые","ый","ой","ая",
        "ое","ия","ья","ье","щу","чи","жи","ши","ча","ша","ща","вс","кт","гд","чт","ту","ут",
        "ру","ус","сс","ки","ий","ещ","ще","су","уд","лу","уг","га","гр","дь","се","ек","ку","ун","нд","вк",
        "шу","ум","уз","зк","ук","сф","фе","чш","шн","зв","ву","кл","кн","иг","ци","фр","тю","рь","ьм","аг",
        "ге","ня","яз","зь","эф","фф","ящ","щи","ик","вн","ух","ди","чу","жн","чн","нт","рт","лт","мн","дн",
        "зн","тн","рн","лн","сн","гн","пн","бн","хн","цн","шп","сп","тр","кр","бр","др","вр","зр","ср","фр",
        "хр","бл","пл","гл","дл","мл","тл","фл","вл","зл","шл","чл","жл","нь","сь","зь","вь","бь","пь","мь",
        "фь","чь","шь","щь","жь","му","ну","пу","бу","ду","гу","зу","жу","фу","ху","цу","ющ","ев","еж","ез",
        "еп","ех","ец","еч","еш","шк","чк","шт","ыр","рг","уч","ше","ее","уш","нк","фт"
    };

    private static readonly HashSet<string> ImpossibleEnBigrams = new(StringComparer.Ordinal)
    {
        "jq","jx","jz","qj","qx","qz","xj","zx","zq","bx","cj","fq","fv","fx","fz","gx","hx","jb","jc","jd",
        "jf","jg","jh","jk","jl","jm","jn","jp","jr","js","jt","jv","jw","jx","jy","jz","kx","kz","mx","mz",
        "px","pz","qb","qc","qd","qf","qg","qh","qi","qj","qk","ql","qm","qn","qo","qp","qr","qs","qt","qv",
        "qw","qx","qy","qz","sx","vb","vf","vj","vk","vm","vn","vp","vq","vt","vw","vx","vz","wx","wz","xb",
        "xd","xf","xg","xj","xk","xl","xm","xn","xq","xr","xs","xv","xw","xz","yb","yg","yj","yk","yn","yp",
        "yq","yv","yw","yx","yz","zb","zd","zf","zg","zh","zj","zk","zm","zn","zp","zq","zr","zs","zt","zv"
    };

    // Note: some above like "zh" occur in Russian translit ("zhurnal") or "yn" ("sync"), so keep truly impossible EN keyboard sequences:
    private static readonly HashSet<string> HardImpossibleEnBigrams = new(StringComparer.Ordinal)
    {
        "jq","jx","jz","qj","qx","qz","zx","zq","bx","cj","fq","fv","fx","fz","gx","hx","jb","jc","jd",
        "jf","jg","jh","jk","jl","jm","jn","jp","jr","js","jt","jv","jw","jy","kx","kz","mx","pz",
        "qb","qc","qd","qf","qg","qh","qi","qk","ql","qm","qn","qo","qp","qr","qs","qt","qv","qw","qy",
        "vf","vj","vk","vq","vx","vz","wx","wz","xf","xj","xk","xq","xv","xz","yj","yq","zj","zk","zq","zv"
    };

    private static readonly HashSet<string> HardImpossibleRuBigrams = new(StringComparer.Ordinal)
    {
        "аъ","аь","аы","еъ","еь","еы","ёъ","ёь","ёы","иъ","иь","иы","оъ","оь","оы","уъ","уь","уы",
        "ыъ","ыь","ыы","эъ","эь","эы","юъ","юь","юы","яъ","яь","яы",
        "ъа","ъб","ъв","ъг","ъд","ъж","ъз","ъи","ъй","ък","ъл","ъм","ън","ъо","ъп","ър","ъс","ът","ъу",
        "ъф","ъх","ъц","ъч","ъш","ъщ","ъъ","ъы","ъь","ъэ",
        "ьь","ьъ","ьы","ьэ","йъ","йь","йы","йй","щъ","щы","жъ","жы","шъ","шы","чъ","чы","цъ","цй",
        "фй","гй","кй","хй","жй","шй","щй","чй","пй","тй","вй","дй","зй","бй","сй","лй","мй","нй","рй",
        "щв","щр","щт","щл","щм","щп","щг","щс","щф","щз","щх","щц","щч","щш","щщ","пщ","цщ","ьщ"
    };

    private static readonly HashSet<char> RuVowels = new() { 'а', 'е', 'ё', 'и', 'о', 'у', 'ы', 'э', 'ю', 'я' };
    private static readonly HashSet<char> EnVowels = new() { 'a', 'e', 'i', 'o', 'u', 'y' };

    public double ScoreEnglish(string word)
    {
        if (string.IsNullOrEmpty(word)) return -100;
        string low = word.ToLowerInvariant();
        double score = 0;
        int letters = 0;
        int vowels = 0;

        for (int i = 0; i < low.Length; i++)
        {
            char c = low[i];
            if (LayoutMapper.IsAsciiLetter(c))
            {
                letters++;
                if (EnVowels.Contains(c)) vowels++;
            }
            else if (c is '[' or ']' or ';' or '`' or '{' or '}' or ':' or '<' or '>' or '~')
            {
                // Keyboard symbols that never belong inside English words (х, ъ, ж, ё, Б, Ю)
                score -= 8.0;
            }
            else if ((c is ',' or '.') && i < low.Length - 1)
            {
                // Comma/period inside middle of a word (б, ю)
                score -= 8.0;
            }
            else if (c is '\'' or '"' or ',' or '.')
            {
                // Trailing comma/period or apostrophe (could be hello., world, or don't)
                score -= 4.5;
            }
            else if (LayoutMapper.IsCyrillicLetter(c))
            {
                score -= 6.0;
            }
        }

        if (letters == 0) return score;

        for (int i = 0; i < low.Length; i++)
        {
            if (low[i] == 'q' && (i == low.Length - 1 || low[i + 1] != 'u'))
                score -= 4.5;
        }

        for (int i = 0; i < low.Length - 1; i++)
        {
            string bg = low.Substring(i, 2);
            if (HardImpossibleEnBigrams.Contains(bg)) score -= 4.5;
            else if (CommonEnBigrams.Contains(bg)) score += 1.6;
        }

        if (letters >= 3 && vowels == 0) score -= 4.0;
        return score;
    }

    public double ScoreRussian(string word)
    {
        if (string.IsNullOrEmpty(word)) return -100;
        string low = word.ToLowerInvariant();
        double score = 0;
        int letters = 0;
        int vowels = 0;

        foreach (char c in low)
        {
            if (LayoutMapper.IsCyrillicLetter(c))
            {
                letters++;
                if (RuVowels.Contains(c)) vowels++;
            }
            else if (LayoutMapper.IsAsciiLetter(c))
            {
                score -= 6.0;
            }
        }

        if (letters == 0) return score;

        for (int i = 0; i < low.Length - 1; i++)
        {
            string bg = low.Substring(i, 2);
            if (HardImpossibleRuBigrams.Contains(bg)) score -= 5.0;
            else if (CommonRuBigrams.Contains(bg)) score += 1.6;
        }

        // Guard against 5+ consecutive consonants or 3+ identical letters (e.g. EN-on-RU gibberish like "bankruptcy")
        int consRun = 0;
        int sameRun = 1;
        for (int i = 0; i < low.Length; i++)
        {
            char c = low[i];
            if (LayoutMapper.IsCyrillicLetter(c) && !RuVowels.Contains(c) && c is not 'ь' and not 'ъ')
            {
                consRun++;
                if (consRun >= 5) score -= 4.5;
            }
            else
            {
                consRun = 0;
            }

            if (i > 0 && low[i] == low[i - 1])
            {
                sameRun++;
                if (sameRun >= 3) score -= 4.0;
            }
            else
            {
                sameRun = 1;
            }
        }

        // Words starting with ъ or ь or ы are impossible in Russian
        if (low[0] is 'ъ' or 'ь' or 'ы') score -= 6.0;
        if (letters >= 3 && vowels == 0) score -= 4.0;
        return score;
    }

    public bool ShouldSwitchByScore(string word, InputLanguage currentLang, out string converted, out InputLanguage targetLang, double minMargin = 3.2)
    {
        converted = word;
        targetLang = currentLang;
        if (word.Length < 3) return false;

        if (currentLang == InputLanguage.English || (currentLang == InputLanguage.Unknown && LayoutMapper.DetectScript(word) == ScriptType.English))
        {
            string candidate = LayoutMapper.ConvertEnToRu(word);
            double curScore = ScoreEnglish(word);
            double candScore = ScoreRussian(candidate);
            if (candScore - curScore >= minMargin && candScore > 0)
            {
                converted = candidate;
                targetLang = InputLanguage.Russian;
                return true;
            }
        }
        else if (currentLang == InputLanguage.Russian || (currentLang == InputLanguage.Unknown && LayoutMapper.DetectScript(word) == ScriptType.Russian))
        {
            string candidate = LayoutMapper.ConvertRuToEn(word);
            double curScore = ScoreRussian(word);
            double candScore = ScoreEnglish(candidate);
            if (candScore - curScore >= minMargin && candScore > 0)
            {
                converted = candidate;
                targetLang = InputLanguage.English;
                return true;
            }
        }
        return false;
    }
}
