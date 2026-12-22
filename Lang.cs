using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace EFTNewCamera;

// The language of the F12 window and of this mod's own on-screen words: Chinese when the game is set to Chinese, English
// otherwise (read once at start from the game's own settings file, so a change in game applies on the next start).
// Settings keep their Chinese names in the config file: only what is shown changes, so saved values stay.
internal static partial class Lang
{
    internal static readonly bool Zh = ReadZh();

    private static bool ReadZh()
    {
        try
        {
            // SPT keeps the game's settings in its own folder (SPT_Runtime/user/sptSettings), not in the player's AppData:
            // the AppData file is the live game's, read only when SPT's is not there.
            string path = new[]
            {
                Path.Combine(BepInEx.Paths.GameRootPath, "SPT_Runtime", "user", "sptSettings", "Game.ini"),
                Path.Combine(BepInEx.Paths.GameRootPath, "user", "sptSettings", "Game.ini"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Battlestate Games", "Escape from Tarkov", "Settings", "Game.ini"),
            }.FirstOrDefault(File.Exists);
            if (path == null)
                return false;
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(path), "\"Language\"\\s*:\\s*\"([^\"]*)\"");
            bool zh = m.Success && (m.Groups[1].Value.StartsWith("ch", StringComparison.OrdinalIgnoreCase) || m.Groups[1].Value.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            NewCameraPlugin.Log?.LogInfo("F12 language: " + (zh ? "Chinese" : "English") + " (the game's \"" + (m.Success ? m.Groups[1].Value : "?") + "\", " + path + ")");
            return zh;
        }
        catch { return false; }
    }

    private const string NotInstalledZh = " [未安装]";

    // The text to show for a Chinese text: itself in Chinese, else its English (text with no entry, e.g. already English,
    // as it is). A "[未安装]" after a name is said too.
    internal static string T(string? zh)
    {
        if (zh == null || Zh) return zh ?? "";
        if (En.TryGetValue(zh, out string en)) return en;
        if (zh.EndsWith(NotInstalledZh, StringComparison.Ordinal))
            return T(zh.Substring(0, zh.Length - NotInstalledZh.Length)) + En[NotInstalledZh];
        if (zh.Any(c => c >= '\u4e00' && c <= '\u9fff'))
            NewCameraPlugin.Log?.LogWarning("No English for: " + zh);
        return zh;
    }

    // A list of words to choose from, drawn as buttons showing each one's text (the F12 window shows a list's values as
    // they are stored, which stay Chinese).
    internal static Action<ConfigEntryBase> ChoiceDrawer(object[] values) => entry =>
    {
        GUILayout.BeginHorizontal();
        foreach (object value in values)
        {
            bool on = Equals(entry.BoxedValue, value);
            if (GUILayout.Toggle(on, T(value as string ?? value.ToString()), GUI.skin.button, GUILayout.ExpandWidth(true)) && !on)
                entry.BoxedValue = value;
        }
        GUILayout.EndHorizontal();
    };
}
