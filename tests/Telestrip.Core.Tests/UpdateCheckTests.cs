using Telestrip.Core;
using Xunit;

public class UpdateCheckTests
{
    [Theory]
    [InlineData("0.5.0", "0.4.1", 1)]
    [InlineData("0.4.1", "0.4.1", 0)]
    [InlineData("0.4.1", "0.5.0", -1)]
    [InlineData("0.10.0", "0.9.1", 1)]
    [InlineData("v1.0", "0.9.9", 1)]
    [InlineData("0.5", "0.5.0", 0)]
    [InlineData("0.5.0+abc123", "0.5.0", 0)]
    public void Compares_versions_by_number(string a, string b, int expected) =>
        Assert.Equal(expected, UpdateCheck.Compare(a, b));

    [Fact]
    public void Reads_the_setup_asset_and_its_digest()
    {
        const string json = """
        { "tag_name": "v0.5.0", "html_url": "https://github.com/AILiteracyLab/telestrip/releases/tag/0.5.0",
          "assets": [
            { "name": "notes.txt", "browser_download_url": "https://example.invalid/notes.txt", "size": 10 },
            { "name": "Telestrip-Setup.exe", "size": 120097280,
              "browser_download_url": "https://github.com/AILiteracyLab/telestrip/releases/download/0.5.0/Telestrip-Setup.exe",
              "digest": "sha256:38A323B7FDEB0A4B3C3CD400E560DB37BE97A16953517A925C6BCD833B6780DD" } ] }
        """;
        var r = UpdateCheck.ParseLatest(json)!;
        Assert.Equal("0.5.0", r.Version);
        Assert.EndsWith("/0.5.0/Telestrip-Setup.exe", r.SetupUrl);
        Assert.Equal("38a323b7fdeb0a4b3c3cd400e560db37be97a16953517a925c6bcd833b6780dd", r.Sha256);
        Assert.Equal(120097280, r.SetupSize);
    }

    [Fact]
    public void A_release_without_an_installer_still_has_a_version()
    {
        var r = UpdateCheck.ParseLatest("""{ "tag_name": "0.6.0", "html_url": "https://x", "assets": [] }""")!;
        Assert.Equal("0.6.0", r.Version);
        Assert.Null(r.SetupUrl);
        Assert.Null(r.Sha256);
    }

    [Fact]
    public void A_tag_that_is_not_a_version_is_ignored() =>
        Assert.Null(UpdateCheck.ParseLatest("""{ "tag_name": "nightly", "assets": [] }"""));
}
