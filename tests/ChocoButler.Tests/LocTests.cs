using System.Text.RegularExpressions;
using ChocoButler;
using Xunit;

namespace ChocoButler.Tests
{
    public class LocTests
    {
        private static readonly Regex Placeholder = new(@"\{\d+\}", RegexOptions.Compiled);

        public static IEnumerable<object[]> Languages => Loc.Languages.Where(l => l.Code != "en").Select(l => new object[] { l.Code });

        [Fact]
        public void English_has_no_empty_values()
        {
            var english = Loc.Read("en");
            Assert.NotEmpty(english);
            Assert.All(english, e => Assert.False(string.IsNullOrWhiteSpace(e.Value), e.Key));
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void Language_has_exactly_the_keys_of_English(string code)
        {
            var english = Loc.Read("en");
            var other = Loc.Read(code);
            Assert.Empty(english.Keys.Except(other.Keys));
            Assert.Empty(other.Keys.Except(english.Keys));
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void Language_keeps_the_placeholders_of_English(string code)
        {
            var english = Loc.Read("en");
            foreach (var (key, text) in Loc.Read(code))
            {
                var expected = Placeholder.Matches(english[key]).Select(m => m.Value).OrderBy(x => x).ToList();
                var actual = Placeholder.Matches(text).Select(m => m.Value).Distinct().OrderBy(x => x).ToList();
                Assert.True(expected.Distinct().SequenceEqual(actual), $"{code}/{key}: expected {string.Join(",", expected)}, got {string.Join(",", actual)}");
                Assert.False(string.IsNullOrWhiteSpace(text), $"{code}/{key} is empty");
            }
        }

        [Fact]
        public void Plural_keys_come_in_pairs()
        {
            var keys = Loc.Read("en").Keys.ToList();
            foreach (var key in keys.Where(k => k.EndsWith(".One")))
                Assert.Contains(key[..^4] + ".Other", keys);
            foreach (var key in keys.Where(k => k.EndsWith(".Other")))
                Assert.Contains(key[..^6] + ".One", keys);
        }

        [Fact]
        public void Keys_used_in_code_exist()
        {
            var english = Loc.Read("en");
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "ChocoButler.csproj"))) dir = Path.GetDirectoryName(dir)!;
            Assert.NotNull(dir);

            var usage = new Regex(@"Loc\.(?<fn>T|Plural)\(\s*""(?<key>[^""]+)""", RegexOptions.Compiled);
            int found = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(dir!, "src"), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match m in usage.Matches(File.ReadAllText(file)))
                {
                    found++;
                    string key = m.Groups["key"].Value;
                    if (m.Groups["fn"].Value == "Plural")
                    {
                        Assert.True(english.ContainsKey(key + ".One"), $"{Path.GetFileName(file)}: {key}.One");
                        Assert.True(english.ContainsKey(key + ".Other"), $"{Path.GetFileName(file)}: {key}.Other");
                    }
                    else
                    {
                        Assert.True(english.ContainsKey(key), $"{Path.GetFileName(file)}: {key}");
                    }
                }
            }
            Assert.True(found > 50);
        }

        [Fact]
        public void Resolve_picks_known_languages_and_falls_back_to_English()
        {
            Assert.Equal("de", Loc.Resolve("de"));
            Assert.Equal("zh", Loc.Resolve("ZH"));
            Assert.Equal("en", Loc.Resolve("xx"));
            Assert.Contains(Loc.Resolve(Loc.SystemLanguage), Loc.Languages.Select(l => l.Code));
        }
    }
}
