namespace Langify.Core.Switching;

public enum RuleMatchType
{
    Contains = 0,
    StartsWith = 1,
    Exact = 2,
    EndsWith = 3
}

public enum RuleAction
{
    Switch = 0,
    DoNotSwitch = 1
}

public sealed class SwitchRule
{
    public string Pattern { get; set; } = string.Empty;
    public RuleMatchType MatchType { get; set; } = RuleMatchType.Contains;
    public bool CaseSensitive { get; set; }
    public RuleAction Action { get; set; } = RuleAction.Switch;
    public bool Immediate { get; set; }
    public bool IsUserRule { get; set; }

    public bool Matches(string word)
    {
        if (string.IsNullOrEmpty(Pattern) || string.IsNullOrEmpty(word))
            return false;

        var cmp = CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return MatchType switch
        {
            RuleMatchType.Exact => string.Equals(word, Pattern, cmp),
            RuleMatchType.StartsWith => word.StartsWith(Pattern, cmp),
            RuleMatchType.EndsWith => word.EndsWith(Pattern, cmp),
            _ => word.Contains(Pattern, cmp)
        };
    }
}
