using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Constants;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;
using CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;
using FluentAssertions;
using Moq;

namespace CollegeWebsitePlatform.Tests.Unit.CustomPageEditor;

public class CustomPageSiteServiceTests
{
    private readonly Mock<ICustomPageRepository> _pageRepoMock = new();
    private readonly Mock<ICustomPageTemplateRepository> _templateRepoMock = new();
    private readonly Mock<ICustomPagePatternRepository> _patternRepoMock = new();
    private readonly Mock<ICustomPageStylesRepository> _stylesRepoMock = new();
    private readonly Mock<ICustomPagePreviewRepository> _previewRepoMock = new();

    private CustomPageSiteService CreateService() => new(
        _pageRepoMock.Object,
        _templateRepoMock.Object,
        _patternRepoMock.Object,
        _stylesRepoMock.Object,
        _previewRepoMock.Object);

    [Fact]
    public async Task GetPublicPageBySlugAsync_ReturnsNullForUnpublishedDraftWithoutPreviewToken()
    {
        var service = CreateService();
        _pageRepoMock.Setup(r => r.GetBySlugAsync("secret-draft", false)).ReturnsAsync(new CustomPage
        {
            Id = Guid.NewGuid(),
            Slug = "secret-draft",
            Title = "Secret Draft",
            Status = CustomPageStatus.Draft,
            DraftBlocksJson = "[{\"id\":\"1\",\"type\":\"PARAGRAPH\"}]"
        });

        var result = await service.GetPublicPageBySlugAsync("secret-draft", includeDraft: false, previewToken: null);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPublicPageBySlugAsync_ReturnsDraftWhenValidPreviewTokenMatchesPage()
    {
        var service = CreateService();
        var pageId = Guid.NewGuid();
        _pageRepoMock.Setup(r => r.GetBySlugAsync("new-campus", false)).ReturnsAsync(new CustomPage
        {
            Id = pageId,
            Slug = "new-campus",
            Title = "New Campus",
            Status = CustomPageStatus.Draft,
            BlocksJson = "[]",
            DraftBlocksJson = "[{\"id\":\"1\",\"type\":\"HEADING\",\"content\":{\"text\":\"Preview Heading\"}}]"
        });
        _previewRepoMock.Setup(r => r.GetValidByTokenAsync("valid-token")).ReturnsAsync(new CustomPagePreview
        {
            PageId = pageId,
            Token = "valid-token",
            ExpiresAt = DateTime.UtcNow.AddHours(2)
        });
        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync((CustomPageStyles?)null);

        var result = await service.GetPublicPageBySlugAsync("new-campus", includeDraft: false, previewToken: "valid-token");

        result.Should().NotBeNull();
        result!.IsPreview.Should().BeTrue();
        result.Blocks.GetRawText().Should().Contain("Preview Heading");
    }

    [Fact]
    public async Task GetPublicPageBySlugAsync_ExpandsSyncedPatternsAndAvoidsCircularLoop()
    {
        var service = CreateService();
        var pageId = Guid.NewGuid();
        var patternA = Guid.NewGuid();
        var patternB = Guid.NewGuid();

        _pageRepoMock.Setup(r => r.GetBySlugAsync("landing", false)).ReturnsAsync(new CustomPage
        {
            Id = pageId,
            Slug = "landing",
            Title = "Landing",
            Status = CustomPageStatus.Published,
            BlocksJson = $"[{{\"id\":\"p1\",\"type\":\"SYNCED_PATTERN\",\"patternId\":\"{patternA}\"}}]"
        });

        _patternRepoMock.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new Dictionary<Guid, CustomPagePattern>
            {
                [patternA] = new CustomPagePattern
                {
                    Id = patternA,
                    Title = "Banner Pattern",
                    IsSynced = true,
                    BlocksJson = $"[{{\"id\":\"in1\",\"type\":\"PARAGRAPH\",\"content\":{{\"text\":\"Inside Pattern A\"}}}},{{\"id\":\"cycle\",\"type\":\"SYNCED_PATTERN\",\"patternId\":\"{patternA}\"}}]"
                },
                [patternB] = new CustomPagePattern { Id = patternB }
            });
        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync((CustomPageStyles?)null);

        var result = await service.GetPublicPageBySlugAsync("landing");

        result.Should().NotBeNull();
        var json = result!.Blocks.GetRawText();
        json.Should().Contain("resolvedBlocks");
        json.Should().Contain("Inside Pattern A");
    }

    [Fact]
    public async Task GetPublicPageBySlugAsync_HomeRespectsFrontPageTemplatePrecedenceOverStaticPage()
    {
        var service = CreateService();
        var frontId = Guid.NewGuid();
        var staticId = Guid.NewGuid();

        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync(new CustomPageStyles
        {
            HomepageSettingsJson = $"{{\"mode\":\"STATIC_PAGE\",\"homepagePageId\":\"{staticId}\"}}"
        });
        _templateRepoMock.Setup(r => r.GetActiveByTypeAsync(CustomTemplateType.FrontPage))
            .ReturnsAsync(new CustomPageTemplate
            {
                Id = frontId,
                Name = "Front Page Template",
                TemplateType = CustomTemplateType.FrontPage,
                BlocksJson = "[{\"id\":\"fp1\",\"type\":\"HEADING\",\"content\":{\"text\":\"Front Page Wins\"}}]"
            });

        var result = await service.GetPublicPageBySlugAsync("home");

        result.Should().NotBeNull();
        result!.OverrideLegacyPage.Should().BeTrue();
        result.Blocks.GetRawText().Should().Contain("Front Page Wins");
    }

    [Fact]
    public async Task GetPublicPageBySlugAsync_HomeResolvesStaticFrontPageWhenConfigured()
    {
        var service = CreateService();
        var staticId = Guid.NewGuid();

        _templateRepoMock.Setup(r => r.GetActiveByTypeAsync(CustomTemplateType.FrontPage))
            .ReturnsAsync((CustomPageTemplate?)null);
        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync(new CustomPageStyles
        {
            HomepageSettingsJson = $"{{\"mode\":\"STATIC_PAGE\",\"homepagePageId\":\"{staticId}\"}}"
        });
        _pageRepoMock.Setup(r => r.GetByIdAsync(staticId)).ReturnsAsync(new CustomPage
        {
            Id = staticId,
            Slug = "campus-home",
            Title = "Campus Welcome",
            Status = CustomPageStatus.Published,
            BlocksJson = "[{\"id\":\"sh1\",\"type\":\"PARAGRAPH\",\"content\":{\"text\":\"Static Home Page\"}}]"
        });

        var result = await service.GetPublicPageBySlugAsync("home");

        result.Should().NotBeNull();
        result!.OverrideLegacyPage.Should().BeTrue();
        result.Slug.Should().Be("campus-home");
        result.Blocks.GetRawText().Should().Contain("Static Home Page");
    }

    [Fact]
    public async Task GetPublicPageBySlugAsync_ExpandsTemplatePartBlocksAndPreventsSelfCycle()
    {
        var service = CreateService();
        var headerPartId = Guid.NewGuid();
        var patternId = Guid.NewGuid();

        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync((CustomPageStyles?)null);
        _pageRepoMock.Setup(r => r.GetBySlugAsync("campus-life", false)).ReturnsAsync(new CustomPage
        {
            Id = Guid.NewGuid(),
            Slug = "campus-life",
            Title = "Campus Life",
            Status = CustomPageStatus.Published,
            BlocksJson = $"[{{\"id\":\"tp1\",\"type\":\"TEMPLATE_PART\",\"content\":{{\"area\":\"header\",\"templatePartId\":\"{headerPartId}\"}}}}]"
        });
        _templateRepoMock.Setup(r => r.GetAllAsync(null)).ReturnsAsync(new[]
        {
            new CustomPageTemplate
            {
                Id = headerPartId,
                Name = "Main Header Part",
                TemplateType = CustomTemplateType.Header,
                BlocksJson = $"[{{\"id\":\"st1\",\"type\":\"SITE_TAGLINE\",\"content\":{{}}}},{{\"id\":\"sp1\",\"type\":\"SYNCED_PATTERN\",\"patternId\":\"{patternId}\"}},{{\"id\":\"loop\",\"type\":\"TEMPLATE_PART\",\"content\":{{\"templatePartId\":\"{headerPartId}\"}}}}]"
            }
        });
        _patternRepoMock.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new Dictionary<Guid, CustomPagePattern>
            {
                [patternId] = new CustomPagePattern
                {
                    Id = patternId,
                    Title = "Top Alert",
                    IsSynced = true,
                    BlocksJson = "[{\"id\":\"al1\",\"type\":\"PARAGRAPH\",\"content\":{\"text\":\"Admissions Open\"}}]"
                }
            });

        var result = await service.GetPublicPageBySlugAsync("campus-life");

        result.Should().NotBeNull();
        var json = result!.Blocks.GetRawText();
        json.Should().Contain("SITE_TAGLINE");
        json.Should().Contain("Admissions Open");
    }

    [Fact]
    public async Task GetPublicPageBySlugAsync_HidesPrivatePageFromPublicVisitors()
    {
        var service = CreateService();
        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync((CustomPageStyles?)null);
        _pageRepoMock.Setup(r => r.GetBySlugAsync("internal-memo", false)).ReturnsAsync(new CustomPage
        {
            Id = Guid.NewGuid(),
            Slug = "internal-memo",
            Title = "Internal Memo",
            Status = CustomPageStatus.Published,
            PageSettingsJson = "{\"visibility\":\"PRIVATE\"}",
            BlocksJson = "[{\"id\":\"b1\",\"type\":\"PARAGRAPH\",\"content\":{\"text\":\"Staff only\"}}]"
        });

        var publicResult = await service.GetPublicPageBySlugAsync("internal-memo");
        var adminPreview = await service.GetPublicPageBySlugAsync("internal-memo", includeDraft: true);

        publicResult.Should().BeNull();
        adminPreview.Should().NotBeNull();
        adminPreview!.Blocks.GetRawText().Should().Contain("Staff only");
    }

    [Fact]
    public async Task GetPublicPageBySlugAsync_LocksPasswordProtectedPageAndUnlocksWithValidPassword()
    {
        var service = CreateService();
        var securedSettings = CustomPageEditorService.SecurePageSettingsJson(
            "{\"visibility\":\"PASSWORD\",\"newPassword\":\"Campus@2026\"}", null);

        securedSettings.Should().NotContain("Campus@2026");
        securedSettings.Should().Contain("passwordHash");

        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync((CustomPageStyles?)null);
        _pageRepoMock.Setup(r => r.GetBySlugAsync("protected-results", false)).ReturnsAsync(new CustomPage
        {
            Id = Guid.NewGuid(),
            Slug = "protected-results",
            Title = "Protected Results",
            Status = CustomPageStatus.Published,
            PageSettingsJson = securedSettings,
            BlocksJson = "[{\"id\":\"b1\",\"type\":\"PARAGRAPH\",\"content\":{\"text\":\"Confidential Pass List\"}}]"
        });

        var locked = await service.GetPublicPageBySlugAsync("protected-results");
        var wrongUnlock = await service.UnlockPublicPageAsync("protected-results", "wrong");
        var unlocked = await service.UnlockPublicPageAsync("protected-results", "Campus@2026");

        locked.Should().NotBeNull();
        locked!.IsPasswordProtected.Should().BeTrue();
        locked.IsPasswordLocked.Should().BeTrue();
        locked.Blocks.GetRawText().Should().Be("[]");
        locked.PageSettings.GetRawText().Should().NotContain("passwordHash");

        wrongUnlock.Should().BeNull();

        unlocked.Should().NotBeNull();
        unlocked!.IsPasswordProtected.Should().BeTrue();
        unlocked.IsPasswordLocked.Should().BeFalse();
        unlocked.Blocks.GetRawText().Should().Contain("Confidential Pass List");
        unlocked.PageSettings.GetRawText().Should().NotContain("passwordHash");
    }
}
