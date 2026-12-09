using NUnit.Framework;
using TenTides.Localization;

/// <summary>
/// Cả assembly test này kiểm chữ tiếng Việt của view (mốc từ trước LOC-CORE); view giờ dịch qua Loc nên đặt ngôn ngữ = vi suốt lượt chạy
/// (máy chạy test mặc định en). Kiểm tiếng Anh nằm ở Localization/LocCore/LocCoreTests.cs.
/// </summary>
[SetUpFixture]
public sealed class LocViFixtureDestruction
{
    private string _prev;

    [OneTimeSetUp]
    public void UseVietnamese()
    {
        _prev = Loc.Language;
        Loc.SetLanguage(Loc.Vi, persist: false);
    }

    [OneTimeTearDown]
    public void RestoreLanguage()
    {
        Loc.SetLanguage(_prev, persist: false);
    }
}
