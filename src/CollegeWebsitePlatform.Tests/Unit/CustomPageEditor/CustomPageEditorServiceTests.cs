using System.Text.Json;
using CollegeWebsitePlatform.Application.Common.Interfaces;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Application.Interfaces;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Constants;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;
using CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;
using FluentAssertions;
using Moq;

namespace CollegeWebsitePlatform.Tests.Unit.CustomPageEditor;

public class CustomPageEditorServiceTests
{
    private readonly Mock<ICustomPageRepository> _pageRepoMock = new();
    private readonly Mock<ICustomPageRevisionRepository> _revisionRepoMock = new();
    private readonly Mock<ICustomPageTemplateRepository> _templateRepoMock = new();
    private readonly Mock<ICustomPagePatternRepository> _patternRepoMock = new();
    private readonly Mock<ICustomPageStylesRepository> _stylesRepoMock = new();
    private readonly Mock<ICustomPagePreviewRepository> _previewRepoMock = new();
    private readonly Mock<ILegacySlugLookupRepository> _legacySlugRepoMock = new();
    private readonly Mock<IAuditService> _auditMock = new();
    private readonly Mock<ITenantContext> _tenantContextMock = new();
    private readonly HtmlSanitizerService _sanitizer = new();

    private CustomPageEditorService CreateService()
    {
        _tenantContextMock.Setup(t => t.IsResolved).Returns(true);
        _tenantContextMock.Setup(t => t.TenantId).Returns(Guid.NewGuid());

        return new CustomPageEditorService(
            _pageRepoMock.Object,
            _revisionRepoMock.Object,
            _templateRepoMock.Object,
            _patternRepoMock.Object,
            _stylesRepoMock.Object,
            _previewRepoMock.Object,
            _legacySlugRepoMock.Object,
            _sanitizer,
            _auditMock.Object,
            _tenantContextMock.Object);
    }

    [Fact]
    public async Task CreatePageAsync_NormalizesSlugAndCreatesDraftRevision()
    {
        var service = CreateService();
        CustomPage? persisted = null;

        _pageRepoMock.Setup(r => r.SlugExistsAsync("campus-life-and-events", null)).ReturnsAsync(false);
        _legacySlugRepoMock.Setup(r => r.SlugExistsInLegacyPagesAsync("campus-life-and-events")).ReturnsAsync(false);
        _templateRepoMock.Setup(r => r.GetDefaultPageTemplateAsync()).ReturnsAsync((CustomPageTemplate?)null);
        _pageRepoMock.Setup(r => r.CreateAsync(It.IsAny<CustomPage>()))
            .Callback<CustomPage>(p => persisted = p)
            .ReturnsAsync(() => persisted!.Id);
        _revisionRepoMock.Setup(r => r.CreateAsync(It.IsAny<CustomPageRevision>())).ReturnsAsync(Guid.NewGuid());
        _pageRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => persisted);

        var result = await service.CreatePageAsync(new CreateCustomPageRequest
        {
            Title = "Campus Life & Events!",
            ShowHeaderFooter = true
        }, "collegeadmin");

        result.Slug.Should().Be("campus-life-and-events");
        result.Status.Should().Be(CustomPageStatus.Draft);
        result.HasUnpublishedChanges.Should().BeTrue();
        _revisionRepoMock.Verify(r => r.CreateAsync(It.Is<CustomPageRevision>(rev => rev.RevisionNumber == 1)), Times.Once);
    }

    [Fact]
    public async Task CreatePageAsync_RejectsReservedPlatformSlug()
    {
        var service = CreateService();

        var act = () => service.CreatePageAsync(new CreateCustomPageRequest
        {
            Title = "Admin Portal",
            Slug = "admin"
        }, "collegeadmin");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*reserved*");
    }

    [Fact]
    public async Task CreatePageAsync_BlocksLegacySlugCollisionUnlessOverrideEnabled()
    {
        var service = CreateService();
        _pageRepoMock.Setup(r => r.SlugExistsAsync("admissions", null)).ReturnsAsync(false);
        _legacySlugRepoMock.Setup(r => r.SlugExistsInLegacyPagesAsync("admissions")).ReturnsAsync(true);

        var act = () => service.CreatePageAsync(new CreateCustomPageRequest
        {
            Title = "Admissions",
            Slug = "admissions",
            OverrideLegacyPage = false
        }, "collegeadmin");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*already used by an existing website page*");
    }

    [Fact]
    public async Task CreatePageAsync_AutoDeduplicatesSlug_WhenAutoDeduplicateSlugIsEnabled()
    {
        var service = CreateService();
        CustomPage? persisted = null;
        _pageRepoMock.Setup(r => r.SlugExistsAsync("untitled-page", null)).ReturnsAsync(true);
        _pageRepoMock.Setup(r => r.SlugExistsAsync("untitled-page-2", null)).ReturnsAsync(false);
        _templateRepoMock.Setup(r => r.GetDefaultPageTemplateAsync()).ReturnsAsync((CustomPageTemplate?)null);
        _pageRepoMock.Setup(r => r.CreateAsync(It.IsAny<CustomPage>()))
            .Callback<CustomPage>(p => persisted = p)
            .ReturnsAsync(() => persisted!.Id);
        _revisionRepoMock.Setup(r => r.CreateAsync(It.IsAny<CustomPageRevision>())).ReturnsAsync(Guid.NewGuid());
        _pageRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => persisted);

        var result = await service.CreatePageAsync(new CreateCustomPageRequest
        {
            Title = "Untitled Page",
            AutoDeduplicateSlug = true
        }, "collegeadmin");

        result.Slug.Should().Be("untitled-page-2");
    }

    [Fact]
    public async Task SaveDraftAsync_KeepsLiveBlocksUntouchedAndSanitizesDraft()
    {
        var service = CreateService();
        var pageId = Guid.NewGuid();
        var existing = new CustomPage
        {
            Id = pageId,
            Slug = "research",
            Title = "Research",
            Status = CustomPageStatus.Published,
            BlocksJson = "[{\"id\":\"1\",\"type\":\"HEADING\",\"content\":{\"text\":\"Live Title\"}}]",
            DraftBlocksJson = null
        };

        _pageRepoMock.Setup(r => r.GetByIdAsync(pageId)).ReturnsAsync(existing);
        _pageRepoMock.Setup(r => r.SlugExistsAsync("research", pageId)).ReturnsAsync(false);
        _legacySlugRepoMock.Setup(r => r.SlugExistsInLegacyPagesAsync("research")).ReturnsAsync(false);
        _pageRepoMock.Setup(r => r.SaveDraftAsync(It.IsAny<CustomPage>())).ReturnsAsync(true);

        using var doc = JsonDocument.Parse("[{\"id\":\"2\",\"type\":\"CUSTOM_HTML\",\"content\":{\"html\":\"<p>Updated</p><script>alert(1)</script>\"}}]");

        var result = await service.SaveDraftAsync(pageId, new SaveCustomPageDraftRequest
        {
            Title = "Research Updated",
            Slug = "research",
            Blocks = doc.RootElement.Clone(),
            CustomCss = ".hero { color: red; background: expression(alert(1)); }"
        }, "collegeadmin");

        result.Blocks.GetRawText().Should().Contain("Live Title");
        result.DraftBlocks.Should().NotBeNull();
        result.DraftBlocks!.Value.GetRawText().Should().NotContain("<script>");
        result.CustomCss.Should().NotContain("expression(");
    }

    [Fact]
    public async Task PublishPageAsync_PromotesDraftToLiveAndCreatesRevision()
    {
        var service = CreateService();
        var pageId = Guid.NewGuid();
        var page = new CustomPage
        {
            Id = pageId,
            Slug = "alumni-2026",
            Title = "Alumni Showcase",
            Status = CustomPageStatus.Draft,
            BlocksJson = "[]",
            DraftBlocksJson = "[{\"id\":\"b1\",\"type\":\"PARAGRAPH\",\"content\":{\"text\":\"Hello Alumni\"}}]",
            CurrentRevision = 1
        };

        _pageRepoMock.Setup(r => r.GetByIdAsync(pageId)).ReturnsAsync(page);
        _revisionRepoMock.Setup(r => r.GetNextRevisionNumberAsync(pageId)).ReturnsAsync(2);
        _pageRepoMock.Setup(r => r.PublishAsync(
                pageId,
                page.DraftBlocksJson!,
                2,
                It.IsAny<DateTime?>(),
                null,
                CustomPageStatus.Published,
                "collegeadmin"))
            .Callback(() =>
            {
                page.BlocksJson = page.DraftBlocksJson!;
                page.DraftBlocksJson = null;
                page.Status = CustomPageStatus.Published;
                page.CurrentRevision = 2;
            })
            .ReturnsAsync(true);
        _revisionRepoMock.Setup(r => r.CreateAsync(It.IsAny<CustomPageRevision>())).ReturnsAsync(Guid.NewGuid());

        var published = await service.PublishPageAsync(pageId, new PublishCustomPageRequest { RevisionNote = "Go live" }, "collegeadmin");

        published.Status.Should().Be(CustomPageStatus.Published);
        published.CurrentRevision.Should().Be(2);
        published.HasUnpublishedChanges.Should().BeFalse();
        published.Blocks.GetRawText().Should().Contain("Hello Alumni");
        _revisionRepoMock.Verify(r => r.CreateAsync(It.Is<CustomPageRevision>(rev => rev.RevisionNumber == 2)), Times.Once);
    }

    [Fact]
    public async Task RestoreRevisionToDraftAsync_RestoresSnapshotWithoutOverwritingPublishedLive()
    {
        var service = CreateService();
        var pageId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var page = new CustomPage
        {
            Id = pageId,
            Slug = "placements",
            Title = "Placements Current",
            Status = CustomPageStatus.Published,
            BlocksJson = "[{\"id\":\"live\",\"type\":\"PARAGRAPH\"}]"
        };
        var rev = new CustomPageRevision
        {
            Id = revId,
            PageId = pageId,
            RevisionNumber = 1,
            Title = "Placements v1",
            Slug = "placements",
            BlocksJson = "[{\"id\":\"old\",\"type\":\"HEADING\"}]"
        };

        _pageRepoMock.Setup(r => r.GetByIdAsync(pageId)).ReturnsAsync(page);
        _revisionRepoMock.Setup(r => r.GetByIdAsync(pageId, revId)).ReturnsAsync(rev);
        _pageRepoMock.Setup(r => r.SaveDraftAsync(It.IsAny<CustomPage>())).ReturnsAsync(true);

        var restored = await service.RestoreRevisionToDraftAsync(pageId, revId, "collegeadmin");

        restored.Title.Should().Be("Placements v1");
        restored.Blocks.GetRawText().Should().Contain("live");
        restored.DraftBlocks!.Value.GetRawText().Should().Contain("old");
    }

    [Fact]
    public async Task DeleteTemplateAsync_PreventsDeletingSystemTemplate()
    {
        var service = CreateService();
        var templateId = Guid.NewGuid();
        _templateRepoMock.Setup(r => r.GetByIdAsync(templateId)).ReturnsAsync(new CustomPageTemplate
        {
            Id = templateId,
            Name = "Standard College Page",
            IsSystem = true
        });

        var act = () => service.DeleteTemplateAsync(templateId, "collegeadmin");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*system templates cannot be deleted*");
    }

    [Fact]
    public async Task SaveDraftAsync_PersistsAndSanitizesRepeatingCustomFieldsPerKey()
    {
        var service = CreateService();
        var pageId = Guid.NewGuid();
        var existing = new CustomPage
        {
            Id = pageId,
            Slug = "library",
            Title = "Central Library",
            Status = CustomPageStatus.Draft,
            BlocksJson = "[]",
            CustomFieldsJson = "[]"
        };

        _pageRepoMock.Setup(r => r.GetByIdAsync(pageId)).ReturnsAsync(existing);
        _pageRepoMock.Setup(r => r.SlugExistsAsync("library", pageId)).ReturnsAsync(false);
        _legacySlugRepoMock.Setup(r => r.SlugExistsInLegacyPagesAsync("library")).ReturnsAsync(false);
        _pageRepoMock.Setup(r => r.SaveDraftAsync(It.IsAny<CustomPage>())).ReturnsAsync(true);

        using var blocksDoc = JsonDocument.Parse("[]");
        using var cfDoc = JsonDocument.Parse("["
            + "{\"id\":\"cf1\",\"key\":\"Currently Reading\",\"value\":\"Calvin and Hobbes\"},"
            + "{\"id\":\"cf2\",\"key\":\"Currently Reading\",\"value\":\"Technical Handbook\"},"
            + "{\"id\":\"cf3\",\"key\":\"<b>Today Mood</b>\",\"value\":\"Jolly and Happy\"},"
            + "{\"key\":\"\",\"value\":\"Should be ignored\"}"
            + "]");

        var saved = await service.SaveDraftAsync(pageId, new SaveCustomPageDraftRequest
        {
            Title = "Central Library",
            Slug = "library",
            Blocks = blocksDoc.RootElement.Clone(),
            CustomFields = cfDoc.RootElement.Clone()
        }, "collegeadmin");

        saved.CustomFields.GetArrayLength().Should().Be(3);
        var keys = saved.CustomFields.EnumerateArray().Select(e => e.GetProperty("key").GetString()).ToList();
        keys.Count(k => k == "Currently Reading").Should().Be(2);
        keys.Should().Contain("Today Mood");
    }

    [Fact]
    public async Task CreatePatternAsync_RejectsTemplatePartNestingInsidePattern()
    {
        var service = CreateService();
        _patternRepoMock.Setup(r => r.SlugExistsAsync("bad-pattern", null)).ReturnsAsync(false);

        using var doc = JsonDocument.Parse("[{\"id\":\"tp1\",\"type\":\"TEMPLATE_PART\",\"content\":{\"area\":\"header\"}}]");

        var act = () => service.CreatePatternAsync(new CollegeWebsitePlatform.Application.CustomPageEditor.DTOs.CreateCustomPagePatternRequest
        {
            Title = "Bad Pattern",
            IsSynced = true,
            Blocks = doc.RootElement.Clone()
        }, "collegeadmin");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Template Parts*cannot be placed inside a Pattern*");
    }

    [Fact]
    public async Task UpdateAndRestoreStyleRevisionAsync_RecordsSnapshotAndRestoresTarget()
    {
        var service = CreateService();
        var existing = new CustomPageStyles
        {
            Id = Guid.NewGuid(),
            ActivePresetName = "Starter Blue",
            PaletteJson = "{\"primary\":\"#1d4ed8\"}",
            TypographyJson = "{}",
            LayoutJson = "{}",
            BlocksDefaultStylesJson = "{}",
            SiteIdentityJson = "{}",
            HomepageSettingsJson = "{}",
            RevisionsJson = "[]",
            UpdatedBy = "initialadmin"
        };
        CustomPageStyles stored = existing;

        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync(() => stored);
        _stylesRepoMock.Setup(r => r.UpsertAsync(It.IsAny<CustomPageStyles>()))
            .Callback<CustomPageStyles>(s => stored = s)
            .ReturnsAsync(() => stored);

        var updated = await service.UpdateGlobalStylesAsync(new UpdateCustomPageStylesRequest
        {
            ActivePresetName = "Royal Crimson",
            CustomCss = ".hero { color: crimson; }"
        }, "editoradmin");

        updated.Revisions.Should().HaveCount(1);
        updated.Revisions[0].ActivePresetName.Should().Be("Starter Blue");

        var revId = updated.Revisions[0].Id;
        var restored = await service.RestoreStyleRevisionAsync(revId, "editoradmin");

        restored.ActivePresetName.Should().Be("Starter Blue");
        restored.Revisions.Should().HaveCount(2);
    }

    [Fact]
    public async Task ExportSitePackageAsync_AggregatesGlobalStylesTemplatesPatternsAndPages()
    {
        var service = CreateService();
        _stylesRepoMock.Setup(r => r.GetAsync()).ReturnsAsync(new CustomPageStyles
        {
            Id = Guid.NewGuid(),
            ActivePresetName = "College Default",
            UpdatedBy = "admin"
        });
        _templateRepoMock.Setup(r => r.GetAllAsync(null)).ReturnsAsync(new List<CustomPageTemplate>
        {
            new() { Id = Guid.NewGuid(), Slug = "college-header", Name = "College Header", TemplateType = "HEADER", BlocksJson = "[]", SettingsJson = "{}" }
        });
        _patternRepoMock.Setup(r => r.GetAllAsync(null, null)).ReturnsAsync(new List<CustomPagePattern>
        {
            new() { Id = Guid.NewGuid(), Slug = "hero-banner", Title = "Hero Banner", BlocksJson = "[]" }
        });
        _pageRepoMock.Setup(r => r.GetPaginatedAsync(It.IsAny<CustomPageFilterRequest>()))
            .ReturnsAsync(new CollegeWebsitePlatform.Application.DTOs.PaginatedResponse<CustomPage>
            {
                Items = new List<CustomPage>
                {
                    new() { Id = Guid.NewGuid(), Slug = "about-us", Title = "About Us", BlocksJson = "[]" }
                },
                Page = 1,
                PageSize = 500,
                TotalCount = 1
            });

        var bundle = await service.ExportSitePackageAsync();

        bundle.SchemaVersion.Should().Be("1.0");
        bundle.GlobalStyles.Should().NotBeNull();
        bundle.Templates.Should().HaveCount(1);
        bundle.Patterns.Should().HaveCount(1);
        bundle.Pages.Should().HaveCount(1);
        bundle.Pages[0].Slug.Should().Be("about-us");
    }
}
