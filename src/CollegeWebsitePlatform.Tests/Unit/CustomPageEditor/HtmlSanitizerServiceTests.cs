using System.Text.Json;
using CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;
using FluentAssertions;

namespace CollegeWebsitePlatform.Tests.Unit.CustomPageEditor;

public class HtmlSanitizerServiceTests
{
    private readonly HtmlSanitizerService _sanitizer = new();

    [Fact]
    public void SanitizeHtml_StripsScriptsInlineEventsAndUnsafeLinks()
    {
        const string dirty = "<div onclick=\"evil()\"><script>alert('xss')</script><a href=\"javascript:alert(1)\">Bad</a><p>Safe Content</p></div>";

        var clean = _sanitizer.SanitizeHtml(dirty);

        clean.Should().NotContain("<script");
        clean.Should().NotContain("onclick");
        clean.Should().NotContain("javascript:");
        clean.Should().Contain("Safe Content");
    }

    [Fact]
    public void SanitizeHtml_AllowsTrustedEmbedIframeAndStripsUntrustedIframe()
    {
        const string html = "<iframe src=\"https://www.youtube.com/embed/abc123\"></iframe><iframe src=\"https://evil.example.com/steal\"></iframe>";

        var clean = _sanitizer.SanitizeHtml(html);

        clean.Should().Contain("https://www.youtube.com/embed/abc123");
        clean.Should().NotContain("evil.example.com");
    }

    [Fact]
    public void SanitizeCss_BlocksDangerousExpressionsAndImports()
    {
        const string dirtyCss = "@import url('https://evil.com/x.css'); .box { width: expression(alert(1)); color: #111; }</style><script>x</script>";

        var cleanCss = _sanitizer.SanitizeCss(dirtyCss);

        cleanCss.Should().NotContain("@import");
        cleanCss.Should().NotContain("expression(");
        cleanCss.Should().NotContain("</style");
        cleanCss.Should().Contain("color: #111;");
    }

    [Fact]
    public void ValidateAndSanitizeBlocksJson_RejectsUnsupportedBlockType()
    {
        using var doc = JsonDocument.Parse("[{\"id\":\"1\",\"type\":\"ARBITRARY_EXEC\"}]");

        var act = () => _sanitizer.ValidateAndSanitizeBlocksJson(doc.RootElement);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Unsupported block type*");
    }

    [Fact]
    public void ValidateAndSanitizeBlocksJson_RejectsExcessiveNestingDepth()
    {
        // Build 14 nested GROUP blocks (> MaxBlockNestingDepth of 12)
        var json = "{\"id\":\"leaf\",\"type\":\"PARAGRAPH\"}";
        for (var i = 0; i < 14; i++)
        {
            json = $"{{\"id\":\"g{i}\",\"type\":\"GROUP\",\"children\":[{json}]}}";
        }
        using var doc = JsonDocument.Parse($"[{json}]");

        var act = () => _sanitizer.ValidateAndSanitizeBlocksJson(doc.RootElement);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*nesting depth*");
    }

    [Fact]
    public void SanitizeHtml_AllowsExpandedWordPressEmbedHostsWhileBlockingUntrusted()
    {
        const string html = "<iframe src=\"https://geo.dailymotion.com/player.html?video=x123\"></iframe>"
                          + "<iframe src=\"https://w.soundcloud.com/player/?url=abc\"></iframe>"
                          + "<iframe src=\"https://untrusted-tracker.evil/embed\"></iframe>";

        var clean = _sanitizer.SanitizeHtml(html);

        clean.Should().Contain("geo.dailymotion.com");
        clean.Should().Contain("w.soundcloud.com");
        clean.Should().NotContain("untrusted-tracker.evil");
    }

    [Fact]
    public void ValidateAndSanitizeBlocksJson_SanitizesPerBlockCustomCss()
    {
        using var doc = JsonDocument.Parse(
            "[{\"id\":\"b1\",\"type\":\"GROUP\",\"styles\":{\"customBlockCss\":\"padding: 12px; background: expression(alert(1)); </style><script>\"}}]");

        var clean = _sanitizer.ValidateAndSanitizeBlocksJson(doc.RootElement);

        clean.Should().Contain("padding: 12px;");
        clean.Should().NotContain("</style");
        clean.Should().Contain("/* blocked */");
    }

    [Fact]
    public void ValidateAndSanitizeBlocksJson_SanitizesRichTextInlineHtmlWhilePreservingSafeTags()
    {
        using var doc = JsonDocument.Parse(
            "[{\"id\":\"p1\",\"type\":\"PARAGRAPH\",\"content\":{\"text\":\"Hello World\",\"richText\":\"<b>Hello</b> <mark>World</mark> <code>x</code> <kbd>Ctrl</kbd> <a href=\\\"javascript:alert(1)\\\" onclick=\\\"evil()\\\">bad</a> <script>alert(1)</script>\"}}]");

        var clean = _sanitizer.ValidateAndSanitizeBlocksJson(doc.RootElement);

        clean.Should().Contain("Hello");
        clean.Should().Contain("mark").And.Contain("kbd");
        clean.Should().NotContain("<script>");
        clean.Should().NotContain("onclick");
        clean.Should().NotContain("javascript:alert");
    }

    [Fact]
    public void ValidateAndSanitizeBlocksJson_AllowsAllWordPressGuideParentAndChildBlocks()
    {
        const string json = "["
            + "{\"id\":\"l1\",\"type\":\"LIST\",\"children\":[{\"id\":\"li1\",\"type\":\"LIST_ITEM\",\"content\":{\"text\":\"Item\",\"richText\":\"<b>safe</b><script>x</script>\"}}]},"
            + "{\"id\":\"t1\",\"type\":\"TABS\"},"
            + "{\"id\":\"tl1\",\"type\":\"TAB_LIST\"},"
            + "{\"id\":\"tp1\",\"type\":\"TAB_PANELS\"},"
            + "{\"id\":\"p1\",\"type\":\"TAB_PANEL\",\"content\":{\"title\":\"Overview\"}},"
            + "{\"id\":\"a1\",\"type\":\"ACCORDION\"},"
            + "{\"id\":\"ai1\",\"type\":\"ACCORDION_ITEM\",\"content\":{\"title\":\"Q\"}},"
            + "{\"id\":\"ah1\",\"type\":\"ACCORDION_HEADING\",\"content\":{\"text\":\"H\"}},"
            + "{\"id\":\"ap1\",\"type\":\"ACCORDION_PANEL\"},"
            + "{\"id\":\"n1\",\"type\":\"NAVIGATION\"},"
            + "{\"id\":\"h1\",\"type\":\"HOME_LINK\",\"content\":{\"label\":\"Home\"}},"
            + "{\"id\":\"nl1\",\"type\":\"NAVIGATION_LINK\",\"content\":{\"label\":\"Link\"}},"
            + "{\"id\":\"ns1\",\"type\":\"NAVIGATION_SUBMENU\"},"
            + "{\"id\":\"s1\",\"type\":\"SOCIAL_ICONS\"},"
            + "{\"id\":\"si1\",\"type\":\"SOCIAL_ICON\",\"content\":{\"network\":\"Website\",\"url\":\"/\"}},"
            + "{\"id\":\"c1\",\"type\":\"COMMENTS\"},"
            + "{\"id\":\"ct1\",\"type\":\"COMMENT_TEMPLATE\"},"
            + "{\"id\":\"tq1\",\"type\":\"TERMS_QUERY\"},"
            + "{\"id\":\"tt1\",\"type\":\"TERM_TEMPLATE\"},"
            + "{\"id\":\"pl1\",\"type\":\"PLAYLIST\"},"
            + "{\"id\":\"pt1\",\"type\":\"PLAYLIST_TRACK\",\"content\":{\"title\":\"Track\"}},"
            + "{\"id\":\"m1\",\"type\":\"MATH\",\"content\":{\"format\":\"latex\",\"expression\":\"E=mc^2\"}},"
            + "{\"id\":\"av1\",\"type\":\"AVATAR\",\"content\":{\"size\":48}},"
            + "{\"id\":\"lo1\",\"type\":\"LOGIN_OUT\",\"content\":{\"displayAsForm\":false}},"
            + "{\"id\":\"tr1\",\"type\":\"TIME_TO_READ\",\"content\":{\"mode\":\"number\"}},"
            + "{\"id\":\"lw1\",\"type\":\"LEGACY_WIDGET\",\"content\":{\"widget\":\"\"}},"
            + "{\"id\":\"wg1\",\"type\":\"WIDGET_GROUP\",\"content\":{\"title\":\"WG\"}},"
            + "{\"id\":\"noc1\",\"type\":\"NAVIGATION_OVERLAY_CLOSE\",\"content\":{\"displayMode\":\"icon\"}},"
            + "{\"id\":\"tabs1\",\"type\":\"TABS\",\"content\":{\"activeTab\":0}},"
            + "{\"id\":\"nc1\",\"type\":\"COMMENTS_COUNT\"},"
            + "{\"id\":\"nc2\",\"type\":\"COMMENTS_FORM\"},"
            + "{\"id\":\"nc3\",\"type\":\"COMMENTS_LINK\"},"
            + "{\"id\":\"nc4\",\"type\":\"COMMENTS_TITLE\"},"
            + "{\"id\":\"nc5\",\"type\":\"POST_CONTENT\"},"
            + "{\"id\":\"nc6\",\"type\":\"POST_TERMS\"},"
            + "{\"id\":\"nc7\",\"type\":\"POST_NAVIGATION_LINK\"},"
            + "{\"id\":\"nc8\",\"type\":\"QUERY_TITLE\"},"
            + "{\"id\":\"nc9\",\"type\":\"QUERY_TOTAL\"},"
            + "{\"id\":\"nc10\",\"type\":\"QUERY_PAGINATION_NEXT\"},"
            + "{\"id\":\"nc11\",\"type\":\"QUERY_PAGINATION_PAGE_NUMBERS\"},"
            + "{\"id\":\"nc12\",\"type\":\"QUERY_PAGINATION_PREVIOUS\"},"
            + "{\"id\":\"nc13\",\"type\":\"READ_MORE\"},"
            + "{\"id\":\"nc14\",\"type\":\"TERM_NAME\"},"
            + "{\"id\":\"nc15\",\"type\":\"TERM_COUNT\"},"
            + "{\"id\":\"nc16\",\"type\":\"TERM_DESCRIPTION\"},"
            + "{\"id\":\"nc17\",\"type\":\"AUTHOR_NAME\"},"
            + "{\"id\":\"nc18\",\"type\":\"AUTHOR_BIOGRAPHY\"},"
            + "{\"id\":\"nc19\",\"type\":\"POST_TITLE\"},"
            + "{\"id\":\"nc20\",\"type\":\"POST_EXCERPT\"},"
            + "{\"id\":\"nc21\",\"type\":\"POST_DATE\"},"
            + "{\"id\":\"nc22\",\"type\":\"POST_FEATURED_IMAGE\"},"
            + "{\"id\":\"nc23\",\"type\":\"POST_TEMPLATE\"},"
            + "{\"id\":\"nc24\",\"type\":\"PAGINATION\"},"
            + "{\"id\":\"nc25\",\"type\":\"NO_RESULTS\"},"
            + "{\"id\":\"nc26\",\"type\":\"COMMENTS_PAGINATION\"},"
            + "{\"id\":\"nc27\",\"type\":\"COMMENTS_NEXT_PAGE\"},"
            + "{\"id\":\"nc28\",\"type\":\"COMMENTS_PAGE_NUMBERS\"},"
            + "{\"id\":\"nc29\",\"type\":\"COMMENTS_PREVIOUS_PAGE\"},"
            + "{\"id\":\"nc30\",\"type\":\"COMMENT_AUTHOR_NAME\"},"
            + "{\"id\":\"nc31\",\"type\":\"COMMENT_CONTENT\"},"
            + "{\"id\":\"nc32\",\"type\":\"COMMENT_DATE\"},"
            + "{\"id\":\"nc33\",\"type\":\"COMMENT_EDIT_LINK\"},"
            + "{\"id\":\"nc34\",\"type\":\"COMMENT_REPLY_LINK\"},"
            + "{\"id\":\"nc35\",\"type\":\"COMMENTS_COUNT\"},"
            + "{\"id\":\"nc36\",\"type\":\"COMMENTS_LINK\"},"
            + "{\"id\":\"nc37\",\"type\":\"COMMENTS_TITLE\"},"
            + "{\"id\":\"nc38\",\"type\":\"TERMS_QUERY\"},"
            + "{\"id\":\"nc39\",\"type\":\"TERM_TEMPLATE\"},"
            + "{\"id\":\"nc40\",\"type\":\"COMMENTS_FORM\"}"
            + "]";

        using var doc = JsonDocument.Parse(json);
        var result = _sanitizer.ValidateAndSanitizeBlocksJson(doc.RootElement);

        result.Should().NotContain("<script");
        result.Should().Contain("LIST_ITEM");
        result.Should().Contain("TAB_PANEL");
        result.Should().Contain("ACCORDION_HEADING");
        result.Should().Contain("NAVIGATION_LINK");
        result.Should().Contain("SOCIAL_ICON");
        result.Should().Contain("PLAYLIST_TRACK");
        result.Should().Contain("MATH");
    }
}
