using System.Text.RegularExpressions;

namespace DisplayPilot.Core.Tests;

[TestClass]
public sealed class LocalizationTests
{
    [TestMethod]
    public void EveryLanguageHasEveryKey()
    {
        var tr = Strings.Tables["tr"];
        foreach (var language in Loc.Languages)
        {
            var table = Strings.Tables[language.Code];
            var missing = tr.Keys.Where(k => !table.ContainsKey(k) || string.IsNullOrWhiteSpace(table[k])).ToArray();
            Assert.AreEqual(0, missing.Length, $"{language.Code} eksik anahtarlar: {string.Join(", ", missing)}");
        }
    }

    [TestMethod]
    public void PlaceholdersMatchAcrossLanguages()
    {
        static string Ph(string s) => string.Join(",", Regex.Matches(s, @"\{\d\}").Select(m => m.Value).Distinct().OrderBy(x => x));
        var tr = Strings.Tables["tr"];
        foreach (var language in Loc.Languages.Where(x => x.Code != "tr"))
            foreach (var (key, value) in tr)
                Assert.AreEqual(Ph(value), Ph(Strings.Tables[language.Code][key]), $"{language.Code}:{key}");
    }

    [TestMethod]
    public void LookupFallsBackToKeyAndSwitchesLanguage()
    {
        Assert.IsTrue(Loc.IsSupported("DE"));
        Assert.IsFalse(Loc.IsSupported("zz"));
        Assert.AreEqual("en", Loc.Detect("zz") is "en" or "tr" or "de" or "fr" or "es" ? "en" : "bad");
        string before = Loc.Current;
        try
        {
            Loc.SetSilently("en");
            Assert.AreEqual("Overview", Loc.T("nav_home"));
            Assert.AreEqual("no_such_key", Loc.T("no_such_key"));
            Loc.SetSilently("tr");
            Assert.AreEqual("Genel Bakış", Loc.T("nav_home"));
        }
        finally { Loc.SetSilently(before); }
    }
}