using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TheLostRobotStory.Core
{
    // Translations. The English text is the key: Loc.T("Continue") looks the string up in
    // Content/Lang/<code>.json and falls back to the English if there's no entry, so a missing
    // line never breaks anything, it just shows up in English.
    // Story, quest and level text from the JSON files goes through here when it's loaded.
    public static class Loc
    {
        public static readonly (string Code, string Name)[] Languages =
        {
            ("en", "English"), ("pl", "Polski"), ("de", "Deutsch"), ("fr", "Français"), ("es", "Español")
        };

        public static string Current { get; private set; } = "en";

        private static Dictionary<string, string> _table = new();

        // lines asked for that have no translation yet (handy when adding new text)
        public static readonly HashSet<string> Missing = new();

        public static event Action Changed;

        public static void SetLanguage(string code)
        {
            code = string.IsNullOrEmpty(code) ? "en" : code;
            _table = new Dictionary<string, string>();
            Missing.Clear();

            if (code != "en")
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Content", "Lang", code + ".json");

                try
                {
                    if (File.Exists(path))
                        _table = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
                }
                catch (Exception e)
                {
                    Console.WriteLine($"Loc: couldn't read {path}: {e.Message}");
                }
            }

            Current = code;
            Changed?.Invoke();
        }

        public static string T(string english)
        {
            if (string.IsNullOrEmpty(english) || Current == "en")
                return english;

            if (_table.TryGetValue(english, out string text) && !string.IsNullOrEmpty(text))
                return text;

            Missing.Add(english);
            return english;
        }

        // translated format string: Loc.F("Recover {0} {1}/{2}", name, found, total)
        public static string F(string englishFormat, params object[] args) => string.Format(T(englishFormat), args);

        public static string NameOf(string code)
        {
            foreach (var (c, name) in Languages)
                if (c == code) return name;
            return code;
        }

        public static string Next(string code)
        {
            for (int i = 0; i < Languages.Length; i++)
                if (Languages[i].Code == code)
                    return Languages[(i + 1) % Languages.Length].Code;
            return "en";
        }
    }
}
