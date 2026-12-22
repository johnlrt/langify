using Langify.Core.Audio;
using Langify.Core.AutoReplace;
using Langify.Core.Clipboard;
using Langify.Core.Diary;
using Langify.Core.Exclusions;
using Langify.Core.Models;
using Langify.Core.Storage;
using Xunit;

namespace Langify.Core.Tests;

public class StorageDiaryAutoReplaceAndAudioTests
{
    [Fact]
    public void AutoReplaceEngine_ExpandsAndFindsCursorMarker()
    {
        var eng = new AutoReplaceEngine();
        eng.AddOrUpdate(new AutoReplaceItem
        {
            Trigger = "бр",
            Replacement = "С уважением,\n[курсор]\nКоманда",
            RememberCursorPosition = true
        });

        var res1 = eng.TryMatch("бр", AutoReplaceTriggerKey.Space, true, true, true);
        Assert.NotNull(res1);
        Assert.Equal("С уважением,\n\nКоманда", res1!.ExpandedText);
        Assert.Equal(8, res1.CursorLeftSteps); // "\nКоманда".Length == 8

        // Wrong layout auto-replace (,h == бр)
        var res2 = eng.TryMatch(",h", AutoReplaceTriggerKey.EnterOrTab, true, true, true);
        Assert.NotNull(res2);
        Assert.Equal("С уважением,\n\nКоманда", res2!.ExpandedText);
    }

    [Fact]
    public void ExclusionManager_MatchesAppsFoldersTitlesAndDefaultConf()
    {
        string dir = Path.Combine(Path.GetTempPath(), "langify_excl_" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            var mgr = new ExclusionManager();
            mgr.ExcludedApps.Add("keepass.exe");
            mgr.ExcludedFolders.Add(@"C:\Games\MyGame");
            mgr.ExcludedTitles.Add("InPrivate");
            mgr.SaveUserExclusions(dir);

            var mgr2 = new ExclusionManager();
            mgr2.LoadUserExclusions(dir);
            string defConf = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Langify.App", "Data", "defaultconf.json"));
            mgr2.LoadCompatibilityConfig(defConf);

            Assert.True(mgr2.IsExcluded(@"C:\Program Files\KeePass\keepass.exe", "Vault"));
            Assert.True(mgr2.IsExcluded(@"C:\Games\MyGame\launcher.exe", "Play"));
            Assert.True(mgr2.IsExcluded(@"C:\Windows\notepad.exe", "Browser [InPrivate]"));
            Assert.False(mgr2.IsExcluded(@"C:\Windows\notepad.exe", "Untitled"));

            Assert.True(mgr2.GetStrategy(@"C:\Users\u\AppData\Roaming\Telegram Desktop\Telegram.exe").UsePaste);
            Assert.True(mgr2.GetStrategy(@"C:\Games\gta5.exe").Unhook);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void DiaryStore_SupportsEncryptionSearchExportAndRetention()
    {
        string dir = Path.Combine(Path.GetTempPath(), "langify_diary_" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        string diaryPath = Path.Combine(dir, "diary.dat");
        try
        {
            var settings = new AppSettings { EnableDiary = true };
            var store = new DiaryStore(diaryPath);
            store.AppendEntry(new DiaryEntry
            {
                Timestamp = DateTime.Now.AddDays(-10),
                ProcessName = "notepad.exe",
                WindowTitle = "Old Note",
                Text = "Старая заметка для удаления по сроку"
            });
            Assert.True(store.TryAppendKeyboardText("Привет мир это тест дневника", "word.exe", "Doc1", minWords: 4));
            Assert.False(store.TryAppendKeyboardText("мало слов", "word.exe", "Doc1", minWords: 4));

            store.SetPassword("Secret123!", settings);
            Assert.True(store.IsPasswordProtected);

            // Reopen locked
            var store2 = new DiaryStore(diaryPath);
            store2.ConfigureProtection(settings);
            store2.Load();
            Assert.False(store2.IsUnlocked);
            Assert.Empty(store2.GetAll());

            Assert.False(store2.Unlock("WrongPassword", settings));
            Assert.True(store2.Unlock("Secret123!", settings));
            Assert.Equal(2, store2.GetAll().Count);

            Assert.Single(store2.Search("тест дневника"));

            string rtf = DiaryStore.ExportToRtf(store2.GetAll());
            Assert.StartsWith(@"{\rtf1", rtf);
            string html = DiaryStore.ExportToHtml(store2.GetAll());
            Assert.Contains("Old Note", html);

            store2.PruneOlderThanDays(5);
            Assert.Single(store2.GetAll());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SettingsManager_RoundTripsPreferencesXml()
    {
        string appDir = Path.Combine(Path.GetTempPath(), "langify_app_" + Guid.NewGuid());
        string roamDir = Path.Combine(Path.GetTempPath(), "langify_roam_" + Guid.NewGuid());
        Directory.CreateDirectory(appDir);
        try
        {
            var mgr = new SettingsManager(appDir, roamDir);
            var s = new AppSettings
            {
                AutoSwitchEnabled = false,
                DoubleSpaceComma = true,
                LayoutSwitchKey = LayoutSwitchKeyMode.RightCtrl,
                MinDiaryRecordWords = 7,
                SuggestRuleUndoCount = 4
            };
            s.Hotkeys[HotkeyAction.ConvertSelection] = new HotkeyBinding(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x4B);
            mgr.Save(s);

            var loaded = mgr.Load();
            Assert.False(loaded.AutoSwitchEnabled);
            Assert.True(loaded.DoubleSpaceComma);
            Assert.Equal(LayoutSwitchKeyMode.RightCtrl, loaded.LayoutSwitchKey);
            Assert.Equal(7, loaded.MinDiaryRecordWords);
            Assert.Equal(4, loaded.SuggestRuleUndoCount);
            Assert.Equal(0x4B, loaded.Hotkeys[HotkeyAction.ConvertSelection].VirtualKey);
        }
        finally
        {
            Directory.Delete(appDir, true);
            if (Directory.Exists(roamDir)) Directory.Delete(roamDir, true);
        }
    }

    [Fact]
    public void SoundGenerator_CreatesValidWavHeaders()
    {
        string dir = Path.Combine(Path.GetTempPath(), "langify_snd_" + Guid.NewGuid());
        try
        {
            SoundGenerator.EnsureDefaultSounds(dir);
            foreach (var name in new[] { "typeeng.wav", "typerus.wav", "switch.wav", "misprint.wav", "ru.wav", "en.wav", "reverse.wav", "replace.wav" })
            {
                string p = Path.Combine(dir, name);
                Assert.True(File.Exists(p), $"Missing {name}");
                byte[] hdr = File.ReadAllBytes(p);
                Assert.True(hdr.Length > 44);
                Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(hdr, 0, 4));
                Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(hdr, 8, 4));
            }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SoundGenerator_GenerateMeow_ProducesValidDynamicSamplesAndRefreshesMarker()
    {
        var samples = SoundGenerator.GenerateMeow(540, 880, 470, 210, 0.42);
        Assert.Equal(22050 * 210 / 1000, samples.Length);
        short peak = samples.Max(s => (short)Math.Abs(s == short.MinValue ? short.MaxValue : s));
        Assert.InRange(peak, (short)10000, (short)15000);

        string dir = Path.Combine(Path.GetTempPath(), "langify_meow_" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(dir);
            string switchPath = Path.Combine(dir, "switch.wav");
            File.WriteAllBytes(switchPath, [1, 2, 3, 4]); // simulate old pre-meow wav

            SoundGenerator.EnsureDefaultSounds(dir);

            Assert.True(new FileInfo(switchPath).Length > 4000);
            Assert.Equal("meow-v1", File.ReadAllText(Path.Combine(dir, ".langify-soundpack")).Trim());
            Assert.True(AppSettings.CreateDefaultSounds()[SoundEventType.SwitchToRussian].Enabled);
            Assert.True(AppSettings.CreateDefaultSounds()[SoundEventType.SwitchToEnglish].Enabled);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ClipboardHistoryStore_DeduplicatesAndCaps()
    {
        var store = new ClipboardHistoryStore();
        store.Add("first", 3);
        store.Add("second", 3);
        store.Add("third", 3);
        store.Add("first", 3);
        Assert.Equal(3, store.Items.Count);
        Assert.Equal("first", store.Items[0].Text);
    }
}
