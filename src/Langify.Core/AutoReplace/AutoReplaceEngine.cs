using System.Text;
using System.Text.Json;
using Langify.Core.Layout;
using Langify.Core.Models;

namespace Langify.Core.AutoReplace;

public enum AutoReplaceTriggerKey
{
    Space = 0,
    EnterOrTab = 1
}

public sealed class AutoReplaceItem
{
    public string Trigger { get; set; } = string.Empty;
    public string Replacement { get; set; } = string.Empty;
    public bool RememberCursorPosition { get; set; }
}

public sealed record AutoReplaceResult(
    string ExpandedText,
    int CursorLeftSteps,
    AutoReplaceItem Item);

public sealed class AutoReplaceEngine
{
    public const string CursorMarker = "[курсор]";
    private readonly List<AutoReplaceItem> _items = new();

    public IReadOnlyList<AutoReplaceItem> Items => _items;

    public void Load(string replaceDatPath)
    {
        _items.Clear();
        if (!File.Exists(replaceDatPath)) return;
        try
        {
            var json = File.ReadAllText(replaceDatPath, Encoding.UTF8);
            var list = JsonSerializer.Deserialize<List<AutoReplaceItem>>(json);
            if (list != null) _items.AddRange(list);
        }
        catch { /* ignore */ }
    }

    public void Save(string replaceDatPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(replaceDatPath)!);
        var json = JsonSerializer.Serialize(_items, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(replaceDatPath, json, Encoding.UTF8);
    }

    public void AddOrUpdate(AutoReplaceItem item)
    {
        var existing = _items.FirstOrDefault(i =>
            string.Equals(i.Trigger, item.Trigger, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Replacement = item.Replacement;
            existing.RememberCursorPosition = item.RememberCursorPosition;
        }
        else
        {
            _items.Add(item);
        }
    }

    public void Remove(AutoReplaceItem item) => _items.Remove(item);

    public AutoReplaceResult? TryMatch(
        string typedWord,
        AutoReplaceTriggerKey triggerKey,
        bool replaceOnSpace,
        bool replaceOnEnterAndTab,
        bool autoReplaceAlways)
    {
        if (string.IsNullOrEmpty(typedWord))
            return null;

        if (triggerKey == AutoReplaceTriggerKey.Space && !replaceOnSpace)
            return null;
        if (triggerKey == AutoReplaceTriggerKey.EnterOrTab && !replaceOnEnterAndTab)
            return null;

        AutoReplaceItem? matched = _items.FirstOrDefault(i =>
            string.Equals(i.Trigger, typedWord, StringComparison.OrdinalIgnoreCase));

        if (matched == null && autoReplaceAlways)
        {
            string converted = LayoutMapper.ConvertAuto(typedWord, out _);
            matched = _items.FirstOrDefault(i =>
                string.Equals(i.Trigger, converted, StringComparison.OrdinalIgnoreCase));
        }

        if (matched == null)
            return null;

        return BuildResult(matched);
    }

    public static AutoReplaceResult BuildResult(AutoReplaceItem item)
    {
        string text = item.Replacement ?? string.Empty;
        int cursorLeft = 0;

        if (item.RememberCursorPosition)
        {
            int idx = text.IndexOf(CursorMarker, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                string before = text[..idx];
                string after = text[(idx + CursorMarker.Length)..];
                text = before + after;
                // Normalize CRLF -> LF count for arrow-left movement
                cursorLeft = after.Replace("\r\n", "\n").Length;
            }
        }

        return new AutoReplaceResult(text, cursorLeft, item);
    }
}
