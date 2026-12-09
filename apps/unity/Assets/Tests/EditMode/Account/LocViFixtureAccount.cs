using NUnit.Framework;
using TenTides.Localization;

/// <summary>
/// Ép ngôn ngữ vi suốt các test của assembly này (các test kiểm chữ tiếng Việt; Unity chạy nền theo ngôn ngữ hệ điều hành nên mặc định là en).
/// Cuối cùng trả ngôn ngữ về như cũ, không ghi PlayerPrefs.
/// </summary>
[SetUpFixture]
public sealed class LocViFixtureAccount
{
    private string _lang;

    [OneTimeSetUp]
    public void ForceVietnamese()
    {
        _lang = Loc.Language;
        Loc.SetLanguage(Loc.Vi, persist: false);
    }

    [OneTimeTearDown]
    public void RestoreLanguage()
    {
        Loc.SetLanguage(_lang, persist: false);
    }
}
