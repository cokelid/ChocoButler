using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Xml.Linq;

namespace ChocoButler
{
    // Translations: one .resx per language in src/assets/translations (Strings.resx = English, Strings.<code>.resx).
    // The files are embedded as plain XML and read at runtime, so no satellite assemblies are needed.
    // A missing key falls back to English, then to the key itself.
    public static class Loc
    {
        // Setting value for "follow the Windows display language"
        public const string SystemLanguage = "";

        public static readonly (string Code, string NativeName)[] Languages =
        {
            ("en", "English"),
            ("de", "Deutsch"),
            ("es", "Español"),
            ("fr", "Français"),
            ("zh", "中文（简体）"),
            ("ja", "日本語"),
            ("ko", "한국어"),
            ("pt", "Português"),
            ("ru", "Русский"),
            ("uk", "Українська"),
            ("it", "Italiano")
        };

        private static readonly Dictionary<string, string> English = Read("en");
        private static Dictionary<string, string> current = English;

        // Code of the language in use ("en", "de", ...)
        public static string Code { get; private set; } = "en";

        // Selects the language from the setting ("" = system language). Unknown values fall back to English.
        public static void Use(string? setting)
        {
            Code = Resolve(setting);
            current = Code == "en" ? English : Read(Code);
        }

        // "" (or unknown) -> language of Windows if translated, else English
        public static string Resolve(string? setting)
        {
            string code = string.IsNullOrEmpty(setting) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : setting;
            foreach (var (known, _) in Languages)
            {
                if (string.Equals(known, code, StringComparison.OrdinalIgnoreCase)) return known;
            }
            return "en";
        }

        public static string T(string key) => current.TryGetValue(key, out var text) ? text : English.TryGetValue(key, out text) ? text : key;

        public static string T(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);

        // Picks "<key>.One" or "<key>.Other" for the count
        public static string Plural(string key, int count, params object[] args)
            => T(key + (count == 1 ? ".One" : ".Other"), args);

        // All entries of a language file. Also used by the tests.
        public static Dictionary<string, string> Read(string code)
        {
            var entries = new Dictionary<string, string>();
            string resource = code == "en" ? "Strings.resx" : $"Strings.{code}.resx";
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"ChocoButler.translations.{resource}");
            if (stream == null) return entries;

            foreach (var data in XDocument.Load(stream).Root!.Elements("data"))
            {
                string? name = (string?)data.Attribute("name");
                if (name != null) entries[name] = (string?)data.Element("value") ?? "";
            }
            return entries;
        }
    }
}
