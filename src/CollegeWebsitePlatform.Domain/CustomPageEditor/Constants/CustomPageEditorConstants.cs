namespace CollegeWebsitePlatform.Domain.CustomPageEditor.Constants;

public static class CustomPageStatus
{
    public const string Draft = "DRAFT";
    public const string Published = "PUBLISHED";
    public const string Scheduled = "SCHEDULED";
    public const string Trash = "TRASH";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Draft, Published, Scheduled, Trash
    };
}

public static class CustomTemplateType
{
    public const string Page = "PAGE";
    public const string FrontPage = "FRONT_PAGE";
    public const string Home = "HOME";
    public const string Header = "HEADER";
    public const string Footer = "FOOTER";
    public const string Partial = "PARTIAL";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Page, FrontPage, Home, Header, Footer, Partial
    };
}

public static class CustomPageEditorConstants
{
    public const int MaxBlocksJsonBytes = 2 * 1024 * 1024; // 2 MB
    public const int MaxBlockNestingDepth = 12;
    public const int MaxCustomCssBytes = 100 * 1024; // 100 KB
    public const int MaxCustomFieldsCount = 100;
    public const int PreviewTokenExpiryHours = 24;

    public static readonly IReadOnlySet<string> ReservedSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "superadmin", "api", "site", "preview", "swagger", "health", "assets", "login", "logout"
    };

    public static readonly IReadOnlySet<string> AllowedEmbedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "youtube.com",
        "www.youtube.com",
        "youtu.be",
        "youtube-nocookie.com",
        "www.youtube-nocookie.com",
        "vimeo.com",
        "player.vimeo.com",
        "www.google.com",
        "maps.google.com",
        "open.spotify.com",
        "codepen.io",
        "slideshare.net",
        "www.slideshare.net",
        "dailymotion.com",
        "www.dailymotion.com",
        "geo.dailymotion.com",
        "w.soundcloud.com",
        "soundcloud.com",
        "embed.bsky.app",
        "bsky.app",
        "animoto.com",
        "survey.fm",
        "polldaddy.com",
        "flickr.com",
        "www.flickr.com"
    };

    public static readonly IReadOnlySet<string> AllowedBlockTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        // Text Blocks
        "TEXT_BLOCK", "PARAGRAPH", "HEADING", "LIST", "LIST_ITEM", "QUOTE", "PULLQUOTE", "CODE", "PREFORMATTED", "DETAILS", "FOOTNOTES", "POETRY", "MATH", "CLASSIC",
        // Design & Layout Blocks
        "GROUP", "ROW", "STACK", "GRID", "COLUMNS", "COLUMN", "BUTTONS", "BUTTON", "ACCORDION", "ACCORDION_ITEM", "ACCORDION_HEADING", "ACCORDION_PANEL", "SEPARATOR", "SPACER", "MORE", "PAGE_BREAK",
        "TABS", "TAB_LIST", "TAB_PANELS", "TAB_PANEL", "NAVIGATION_OVERLAY_CLOSE",
        // Media Blocks
        "IMAGE", "COVER", "GALLERY", "MEDIA_TEXT", "VIDEO", "AUDIO", "FILE", "ICON", "PLAYLIST", "PLAYLIST_TRACK",
        // Theme & College Data Blocks
        "SITE_LOGO", "SITE_TITLE", "SITE_TAGLINE", "NAVIGATION", "HOME_LINK", "NAVIGATION_LINK", "NAVIGATION_SUBMENU", "BREADCRUMBS", "QUERY_LOOP", "CUSTOM_FIELDS", "TEMPLATE_PART",
        "POST_TEMPLATE", "POST_TITLE", "POST_EXCERPT", "POST_DATE", "POST_FEATURED_IMAGE", "POST_CONTENT", "POST_TERMS", "POST_NAVIGATION_LINK", "PAGINATION", "NO_RESULTS",
        "QUERY_TITLE", "QUERY_TOTAL", "QUERY_PAGINATION_NEXT", "QUERY_PAGINATION_PAGE_NUMBERS", "QUERY_PAGINATION_PREVIOUS", "READ_MORE",
        "AVATAR", "AUTHOR_NAME", "AUTHOR_BIOGRAPHY",
        "COMMENTS", "COMMENT_TEMPLATE", "COMMENT_AUTHOR_NAME", "COMMENT_CONTENT", "COMMENT_DATE", "COMMENT_EDIT_LINK", "COMMENT_REPLY_LINK", "COMMENTS_PAGINATION", "COMMENTS_NEXT_PAGE", "COMMENTS_PAGE_NUMBERS", "COMMENTS_PREVIOUS_PAGE", "COMMENTS_COUNT", "COMMENTS_FORM", "COMMENTS_LINK", "COMMENTS_TITLE",
        "LOGIN_OUT", "TERMS_QUERY", "TERM_TEMPLATE", "TERM_NAME", "TERM_COUNT", "TERM_DESCRIPTION", "TIME_TO_READ",
        "COLLEGE_NEWS", "COLLEGE_EVENTS", "COLLEGE_NOTICES", "COLLEGE_DEPARTMENTS", "COLLEGE_COURSES", "COLLEGE_FACULTY",
        // Widget & Embed Blocks
        "SEARCH", "CALENDAR", "CATEGORIES_LIST", "ARCHIVES", "PAGE_LIST", "RSS", "SOCIAL_ICONS", "SOCIAL_ICON", "TAG_CLOUD", "LATEST_POSTS", "LATEST_COMMENTS", "TABLE", "CUSTOM_HTML", "SHORTCODE", "EMBED", "LEGACY_WIDGET", "WIDGET_GROUP",
        // Synced Pattern Reference Block
        "SYNCED_PATTERN"
    };
}
