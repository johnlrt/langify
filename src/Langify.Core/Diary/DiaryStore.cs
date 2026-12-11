using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Langify.Core.Models;

namespace Langify.Core.Diary;

public enum DiaryEntrySource
{
    Keyboard = 0,
    Clipboard = 1
}

public sealed class DiaryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string ProcessName { get; set; } = string.Empty;
    public string WindowTitle { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DiaryEntrySource Source { get; set; } = DiaryEntrySource.Keyboard;
}

/// <summary>
/// Encrypted/plaintext Diary storage replacing diary.dll.
/// Supports AES-256-GCM + PBKDF2-SHA256 when a password is configured,
/// date-range queries, search, retention pruning, and RTF/HTML export.
/// </summary>
public sealed class DiaryStore
{
    private const string EncryptedMagic = "LGDF1";
    private readonly string _filePath;
    private readonly List<DiaryEntry> _entries = new();
    private byte[]? _derivedKey;
    private readonly object _sync = new();

    public bool IsPasswordProtected { get; private set; }
    public bool IsUnlocked => !IsPasswordProtected || _derivedKey != null;

    public DiaryStore(string diaryFilePath)
    {
        _filePath = diaryFilePath;
    }

    public void ConfigureProtection(AppSettings settings)
    {
        IsPasswordProtected = !string.IsNullOrEmpty(settings.DiaryPasswordHash) &&
                              !string.IsNullOrEmpty(settings.DiaryPasswordSalt);
        if (!IsPasswordProtected)
        {
            _derivedKey = null;
        }
    }

    public void Load()
    {
        lock (_sync)
        {
            _entries.Clear();
            if (!File.Exists(_filePath)) return;

            byte[] raw = File.ReadAllBytes(_filePath);
            if (raw.Length == 0) return;

            if (raw.Length >= 5 && Encoding.ASCII.GetString(raw, 0, 5) == EncryptedMagic)
            {
                IsPasswordProtected = true;
                if (_derivedKey == null)
                    return; // Locked until Unlock() is called
                DecryptAndLoad(raw, _derivedKey);
            }
            else
            {
                string json = Encoding.UTF8.GetString(raw);
                var list = JsonSerializer.Deserialize<List<DiaryEntry>>(json);
                if (list != null) _entries.AddRange(list);
            }
        }
    }

    public bool Unlock(string password, AppSettings settings)
    {
        if (!VerifyPassword(password, settings.DiaryPasswordSalt, settings.DiaryPasswordHash))
            return false;

        _derivedKey = DeriveEncryptionKey(password, Convert.FromBase64String(settings.DiaryPasswordSalt));
        Load();
        return true;
    }

    public void Lock()
    {
        lock (_sync)
        {
            _derivedKey = null;
            if (IsPasswordProtected)
                _entries.Clear();
        }
    }

    public void SetPassword(string? newPassword, AppSettings settings)
    {
        lock (_sync)
        {
            if (IsPasswordProtected && _derivedKey == null)
                throw new InvalidOperationException("Diary must be unlocked before changing password.");

            if (File.Exists(_filePath) && _entries.Count == 0)
                Load();

            if (string.IsNullOrEmpty(newPassword))
            {
                settings.DiaryPasswordSalt = string.Empty;
                settings.DiaryPasswordHash = string.Empty;
                IsPasswordProtected = false;
                _derivedKey = null;
            }
            else
            {
                byte[] salt = RandomNumberGenerator.GetBytes(16);
                string saltB64 = Convert.ToBase64String(salt);
                string hashB64 = HashPassword(newPassword, salt);
                settings.DiaryPasswordSalt = saltB64;
                settings.DiaryPasswordHash = hashB64;
                IsPasswordProtected = true;
                _derivedKey = DeriveEncryptionKey(newPassword, salt);
            }
            SaveInternal();
        }
    }

    public static bool VerifyPassword(string password, string saltB64, string expectedHashB64)
    {
        if (string.IsNullOrEmpty(saltB64) || string.IsNullOrEmpty(expectedHashB64))
            return false;
        byte[] salt = Convert.FromBase64String(saltB64);
        string actual = HashPassword(password, salt);
        return CryptographicOperations.FixedTimeEquals(
            Convert.FromBase64String(actual),
            Convert.FromBase64String(expectedHashB64));
    }

    private static string HashPassword(string password, byte[] salt)
    {
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(hash);
    }

    private static byte[] DeriveEncryptionKey(string password, byte[] salt)
    {
        // Domain-separated key derivation (different iteration count/purpose)
        return Rfc2898DeriveBytes.Pbkdf2("ENC:" + password, salt, 120_000, HashAlgorithmName.SHA256, 32);
    }

    public bool TryAppendKeyboardText(string text, string processName, string windowTitle, int minWords)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        int words = CountWords(text);
        if (words < Math.Max(1, minWords)) return false;

        AppendEntry(new DiaryEntry
        {
            Timestamp = DateTime.Now,
            ProcessName = processName,
            WindowTitle = windowTitle,
            Text = text.Trim(),
            Source = DiaryEntrySource.Keyboard
        });
        return true;
    }

    public void AppendEntry(DiaryEntry entry)
    {
        lock (_sync)
        {
            _entries.Add(entry);
            SaveInternal();
        }
    }

    public IReadOnlyList<DiaryEntry> GetAll()
    {
        lock (_sync)
            return _entries.OrderBy(e => e.Timestamp).ToList();
    }

    public IReadOnlyList<DiaryEntry> QueryByDateRange(DateTime startInclusive, DateTime endInclusive)
    {
        DateTime start = startInclusive.Date;
        DateTime end = endInclusive.Date.AddDays(1).AddTicks(-1);
        lock (_sync)
            return _entries.Where(e => e.Timestamp >= start && e.Timestamp <= end)
                .OrderBy(e => e.Timestamp).ToList();
    }

    public IReadOnlyList<DiaryEntry> Search(string query)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(query)) return GetAll();
            return _entries.Where(e =>
                    e.Text.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    e.WindowTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    e.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.Timestamp).ToList();
        }
    }

    public void DeleteByDateRange(DateTime startInclusive, DateTime endInclusive)
    {
        DateTime start = startInclusive.Date;
        DateTime end = endInclusive.Date.AddDays(1).AddTicks(-1);
        lock (_sync)
        {
            _entries.RemoveAll(e => e.Timestamp >= start && e.Timestamp <= end);
            SaveInternal();
        }
    }

    public void PruneOlderThanDays(int days)
    {
        if (days <= 0) return;
        DateTime cutoff = DateTime.Now.Date.AddDays(-days);
        lock (_sync)
        {
            int removed = _entries.RemoveAll(e => e.Timestamp < cutoff);
            if (removed > 0) SaveInternal();
        }
    }

    public void ClearAll()
    {
        lock (_sync)
        {
            _entries.Clear();
            SaveInternal();
        }
    }

    public static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private void SaveInternal()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        byte[] jsonBytes = JsonSerializer.SerializeToUtf8Bytes(_entries);

        if (IsPasswordProtected && _derivedKey != null)
        {
            byte[] nonce = RandomNumberGenerator.GetBytes(12);
            byte[] cipher = new byte[jsonBytes.Length];
            byte[] tag = new byte[16];
            using var aes = new AesGcm(_derivedKey, 16);
            aes.Encrypt(nonce, jsonBytes, cipher, tag);

            using var ms = new MemoryStream();
            ms.Write(Encoding.ASCII.GetBytes(EncryptedMagic));
            ms.Write(nonce);
            ms.Write(tag);
            ms.Write(cipher);
            File.WriteAllBytes(_filePath, ms.ToArray());
        }
        else if (!IsPasswordProtected)
        {
            File.WriteAllBytes(_filePath, jsonBytes);
        }
    }

    private void DecryptAndLoad(byte[] raw, byte[] key)
    {
        // Format: "LGDF1" (5) + nonce (12) + tag (16) + cipher
        if (raw.Length < 5 + 12 + 16)
            throw new CryptographicException("Invalid diary file.");

        ReadOnlySpan<byte> span = raw;
        var nonce = span.Slice(5, 12);
        var tag = span.Slice(17, 16);
        var cipher = span.Slice(33);
        byte[] plain = new byte[cipher.Length];

        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);

        var list = JsonSerializer.Deserialize<List<DiaryEntry>>(plain);
        if (list != null) _entries.AddRange(list);
    }

    public static string ExportToRtf(IEnumerable<DiaryEntry> entries)
    {
        var sb = new StringBuilder();
        sb.Append(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\fs20 ");
        foreach (var g in entries.GroupBy(e => e.Timestamp.Date).OrderBy(g => g.Key))
        {
            sb.Append(@"\b ").Append(EscapeRtf($"=== {g.Key:dd.MM.yyyy} ===")).Append(@"\b0\par ");
            foreach (var e in g)
            {
                string tag = e.Source == DiaryEntrySource.Clipboard ? "[Буфер] " : "";
                sb.Append(@"\cf1 ").Append(EscapeRtf($"[{e.Timestamp:HH:mm:ss}] {tag}{e.ProcessName} — {e.WindowTitle}")).Append(@"\par ");
                sb.Append(EscapeRtf(e.Text)).Append(@"\par\par ");
            }
        }
        sb.Append('}');
        return sb.ToString();
    }

    private static string EscapeRtf(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c == '\\') sb.Append(@"\\");
            else if (c == '{') sb.Append(@"\{");
            else if (c == '}') sb.Append(@"\}");
            else if (c == '\n') sb.Append(@"\line ");
            else if (c == '\r') { }
            else if (c <= 127) sb.Append(c);
            else sb.Append($@"\u{(short)c}?");
        }
        return sb.ToString();
    }

    public static string ExportToHtml(IEnumerable<DiaryEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Langify Diary</title>");
        sb.AppendLine("<style>body{font-family:Segoe UI,sans-serif;max-width:900px;margin:24px auto;color:#222;}h2{border-bottom:1px solid #ccc;padding-bottom:4px;}.meta{color:#666;font-size:12px;}.entry{margin-bottom:14px;padding:8px 12px;background:#f8f9fa;border-radius:6px;white-space:pre-wrap;}</style></head><body>");
        foreach (var g in entries.GroupBy(e => e.Timestamp.Date).OrderBy(g => g.Key))
        {
            sb.AppendLine($"<h2>{g.Key:dd.MM.yyyy}</h2>");
            foreach (var e in g)
            {
                string hdr = System.Net.WebUtility.HtmlEncode($"[{e.Timestamp:HH:mm:ss}] {e.ProcessName} — {e.WindowTitle}");
                string body = System.Net.WebUtility.HtmlEncode(e.Text);
                sb.AppendLine($"<div class=\"entry\"><div class=\"meta\">{hdr}</div>{body}</div>");
            }
        }
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }
}
