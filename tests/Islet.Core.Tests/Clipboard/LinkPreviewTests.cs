using System.Net;
using Islet.Core.Clipboard;

namespace Islet.Core.Tests.Clipboard;

public sealed class LinkPreviewTests
{
    private static readonly Uri Page = new("https://www.example.com/articles/islands?ref=1");

    [Fact]
    public void Open_graph_tags_win_and_relative_images_are_made_absolute()
    {
        const string html = """
            <html><head>
            <title>Fallback title</title>
            <meta property="og:title" content="Islands &amp; reefs">
            <meta property='og:site_name' content='Example News'>
            <meta name="description" content="  A long
               look at islands.  ">
            <meta content="/img/cover.jpg" property="og:image" />
            </head></html>
            """;
        var preview = LinkPreviews.Parse(html, Page);
        preview.Title.ShouldBe("Islands & reefs");
        preview.Site.ShouldBe("Example News");
        preview.Description.ShouldBe("A long look at islands.");
        preview.Image.ShouldBe(new Uri("https://www.example.com/img/cover.jpg"));
    }

    [Fact]
    public void Without_open_graph_the_title_and_host_are_used()
    {
        var preview = LinkPreviews.Parse("<html><head><TITLE>\n  Plain page \n</TITLE></head></html>", Page);
        preview.Title.ShouldBe("Plain page");
        preview.Site.ShouldBe("example.com");
        preview.Image.ShouldBeNull();
        LinkPreviews.Parse(string.Empty, Page).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Long_text_is_cut_and_an_image_on_a_local_address_is_dropped()
    {
        var html = $"""<meta property="og:title" content="{new string('x', 500)}"><meta property="og:image" content="http://192.168.1.1/cam.jpg">""";
        var preview = LinkPreviews.Parse(html, Page);
        preview.Title!.Length.ShouldBe(200);
        preview.Title.ShouldEndWith("…");
        preview.Image.ShouldBeNull();
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=x", true)]
    [InlineData("http://example.org/", true)]
    [InlineData("https://8.8.8.8/", true)]
    [InlineData("ftp://example.org/file", false)]
    [InlineData("file:///C:/Windows/win.ini", false)]
    [InlineData("http://localhost:8080/", false)]
    [InlineData("http://app.localhost/", false)]
    [InlineData("http://printer.local/", false)]
    [InlineData("http://intranet/", false)]
    [InlineData("http://127.0.0.1/", false)]
    [InlineData("http://10.0.0.5/", false)]
    [InlineData("http://172.20.1.1/", false)]
    [InlineData("http://192.168.1.1/", false)]
    [InlineData("http://169.254.169.254/latest/meta-data/", false)]
    [InlineData("http://100.64.0.1/", false)]
    [InlineData("http://[::1]/", false)]
    [InlineData("http://[fd00::1]/", false)]
    [InlineData("http://[fe80::1]/", false)]
    [InlineData("http://[::ffff:192.168.0.1]/", false)]
    public void Only_public_web_addresses_may_be_fetched(string link, bool allowed) =>
        LinkPreviews.MayFetch(new Uri(link)).ShouldBe(allowed);

    [Fact]
    public void Resolved_addresses_are_checked_too()
    {
        LinkPreviews.IsPublic(IPAddress.Parse("93.184.216.34")).ShouldBeTrue();
        LinkPreviews.IsPublic(IPAddress.Parse("2606:4700::6810:85e5")).ShouldBeTrue();
        LinkPreviews.IsPublic(IPAddress.Parse("0.0.0.0")).ShouldBeFalse();
        LinkPreviews.IsPublic(IPAddress.Parse("224.0.0.1")).ShouldBeFalse();
        LinkPreviews.IsPublic(IPAddress.Parse("::ffff:10.1.2.3")).ShouldBeFalse();
    }
}
