using System.Text;
using System.Text.Json;

namespace Langify.Core.Clipboard;

public sealed class ClipboardHistoryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CopiedAt { get; set; } = DateTime.Now;
    public string Text { get; set; } = string.Empty;

    public string Preview => Text.Length <= 90
        ? Text.Replace("\r\n", " ").Replace("\n", " ")
        : Text[..90].Replace("\r\n", " ").Replace("\n", " ") + "...";
}

public sealed class ClipboardHistoryStore
{
    private readonly List<ClipboardHistoryItem> _items = new();
    private readonly object _sync = new();

    public IReadOnlyList<ClipboardHistoryItem> Items
    {
        get { lock (_sync) return _items.ToList(); }
    }

    public void Add(string text, int maxItems = 50)
    {
        if (string.IsNullOrEmpty(text)) return;
        lock (_sync)
        {
            _items.RemoveAll(i => i.Text == text);
            _items.Insert(0, new ClipboardHistoryItem { CopiedAt = DateTime.Now, Text = text });
            if (_items.Count > Math.Max(1, maxItems))
                _items.RemoveRange(maxItems, _items.Count - maxItems);
        }
    }

    public void Remove(Guid id)
    {
        lock (_sync) _items.RemoveAll(i => i.Id == id);
    }

    public void Clear()
    {
        lock (_sync) _items.Clear();
    }

    public void Load(string filePath)
    {
        lock (_sync)
        {
            _items.Clear();
            if (!File.Exists(filePath)) return;
            try
            {
                var list = JsonSerializer.Deserialize<List<ClipboardHistoryItem>>(File.ReadAllText(filePath, Encoding.UTF8));
                if (list != null) _items.AddRange(list);
            }
            catch { /* ignore */ }
        }
    }

    public void Save(string filePath)
    {
        lock (_sync)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath, JsonSerializer.Serialize(_items), Encoding.UTF8);
        }
    }
}
