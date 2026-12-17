using CollegeWebsitePlatform.Application.Common.Interfaces;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Application.DTOs;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Constants;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;
using Dapper;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Repositories;

public class CustomPageRepository : ICustomPageRepository
{
    private readonly ITenantDbConnectionFactory _db;

    public CustomPageRepository(ITenantDbConnectionFactory db) => _db = db;

    private const string SelectColumns = @"
        id AS Id,
        slug AS Slug,
        title AS Title,
        excerpt AS Excerpt,
        featured_image_url AS FeaturedImageUrl,
        status AS Status,
        template_id AS TemplateId,
        show_header_footer AS ShowHeaderFooter,
        override_legacy_page AS OverrideLegacyPage,
        blocks_json::text AS BlocksJson,
        draft_blocks_json::text AS DraftBlocksJson,
        page_settings_json::text AS PageSettingsJson,
        seo_meta_json::text AS SeoMetaJson,
        custom_fields_json::text AS CustomFieldsJson,
        custom_css AS CustomCss,
        current_revision AS CurrentRevision,
        published_at AS PublishedAt,
        scheduled_at AS ScheduledAt,
        is_deleted AS IsDeleted,
        deleted_at AS DeletedAt,
        created_by AS CreatedBy,
        updated_by AS UpdatedBy,
        created_at AS CreatedAt,
        updated_at AS UpdatedAt";

    public async Task<PaginatedResponse<CustomPage>> GetPaginatedAsync(CustomPageFilterRequest filter)
    {
        using var conn = _db.CreateConnection();
        var page = filter.Page > 0 ? filter.Page : 1;
        var pageSize = filter.PageSize > 0 ? filter.PageSize : 20;
        var offset = (page - 1) * pageSize;

        var conditions = new List<string> { "is_deleted = FALSE" };
        var param = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(filter.Status) && CustomPageStatus.All.Contains(filter.Status.Trim()))
        {
            conditions.Add("UPPER(status) = UPPER(@Status)");
            param.Add("Status", filter.Status.Trim());
        }
        else
        {
            conditions.Add("UPPER(status) <> 'TRASH'");
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            conditions.Add("(LOWER(title) LIKE LOWER(@Search) OR LOWER(slug) LIKE LOWER(@Search))");
            param.Add("Search", $"%{filter.Search.Trim()}%");
        }

        var whereClause = "WHERE " + string.Join(" AND ", conditions);
        var totalCount = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM custom_pages {whereClause};", param);

        param.Add("Limit", pageSize);
        param.Add("Offset", offset);

        var dataSql = $@"
            SELECT {SelectColumns},
                   (SELECT COUNT(*) FROM custom_page_revisions r WHERE r.page_id = custom_pages.id)::int AS RevisionCount
            FROM custom_pages
            {whereClause}
            ORDER BY updated_at DESC, created_at DESC
            LIMIT @Limit OFFSET @Offset;";

        var items = (await conn.QueryAsync<CustomPage>(dataSql, param)).ToList();
        return new PaginatedResponse<CustomPage>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<IEnumerable<CustomPage>> GetPublishedNavListAsync()
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id, slug AS Slug, title AS Title, excerpt AS Excerpt,
                   page_settings_json::text AS PageSettingsJson, published_at AS PublishedAt
            FROM custom_pages
            WHERE is_deleted = FALSE AND status = 'PUBLISHED'
            ORDER BY title ASC;";
        return await conn.QueryAsync<CustomPage>(sql);
    }

    public async Task<IEnumerable<string>> GetDistinctCustomFieldKeysAsync()
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT DISTINCT TRIM(elem->>'key') AS FieldKey
            FROM custom_pages p,
                 jsonb_array_elements(
                     CASE WHEN jsonb_typeof(p.custom_fields_json) = 'array' THEN p.custom_fields_json ELSE '[]'::jsonb END
                 ) AS elem
            WHERE p.is_deleted = FALSE
              AND NULLIF(TRIM(elem->>'key'), '') IS NOT NULL
            ORDER BY FieldKey ASC;";
        return await conn.QueryAsync<string>(sql);
    }

    public async Task<CustomPage?> GetByIdAsync(Guid id)
    {
        using var conn = _db.CreateConnection();
        var sql = $@"
            SELECT {SelectColumns},
                   (SELECT COUNT(*) FROM custom_page_revisions r WHERE r.page_id = custom_pages.id)::int AS RevisionCount
            FROM custom_pages
            WHERE id = @id AND is_deleted = FALSE;";
        return await conn.QueryFirstOrDefaultAsync<CustomPage>(sql, new { id });
    }

    public async Task<CustomPage?> GetBySlugAsync(string slug, bool includeDeleted = false)
    {
        using var conn = _db.CreateConnection();
        var deletedCondition = includeDeleted ? string.Empty : "AND is_deleted = FALSE";
        var sql = $@"
            SELECT {SelectColumns},
                   (SELECT COUNT(*) FROM custom_page_revisions r WHERE r.page_id = custom_pages.id)::int AS RevisionCount
            FROM custom_pages
            WHERE LOWER(slug) = LOWER(@slug) {deletedCondition};";
        return await conn.QueryFirstOrDefaultAsync<CustomPage>(sql, new { slug });
    }

    public async Task<bool> SlugExistsAsync(string slug, Guid? excludePageId = null)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT EXISTS (
                SELECT 1 FROM custom_pages
                WHERE LOWER(slug) = LOWER(@slug)
                  AND is_deleted = FALSE
                  AND (@excludePageId IS NULL OR id <> @excludePageId)
            );";
        return await conn.ExecuteScalarAsync<bool>(sql, new { slug, excludePageId });
    }

    public async Task<Guid> CreateAsync(CustomPage page)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            INSERT INTO custom_pages (
                id, slug, title, excerpt, featured_image_url, status, template_id,
                show_header_footer, override_legacy_page, blocks_json, draft_blocks_json,
                page_settings_json, seo_meta_json, custom_fields_json, custom_css, current_revision,
                created_by, updated_by, created_at, updated_at
            )
            VALUES (
                @Id, LOWER(@Slug), @Title, @Excerpt, @FeaturedImageUrl, @Status, @TemplateId,
                @ShowHeaderFooter, @OverrideLegacyPage, CAST(@BlocksJson AS jsonb), CAST(@DraftBlocksJson AS jsonb),
                CAST(@PageSettingsJson AS jsonb), CAST(@SeoMetaJson AS jsonb), CAST(@CustomFieldsJson AS jsonb),
                @CustomCss, @CurrentRevision,
                @CreatedBy, @UpdatedBy, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
            )
            RETURNING id;";
        return await conn.ExecuteScalarAsync<Guid>(sql, page);
    }

    public async Task<bool> SaveDraftAsync(CustomPage page)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_pages
            SET slug = LOWER(@Slug),
                title = @Title,
                excerpt = @Excerpt,
                featured_image_url = @FeaturedImageUrl,
                template_id = @TemplateId,
                show_header_footer = @ShowHeaderFooter,
                override_legacy_page = @OverrideLegacyPage,
                draft_blocks_json = CAST(@DraftBlocksJson AS jsonb),
                page_settings_json = CAST(@PageSettingsJson AS jsonb),
                seo_meta_json = CAST(@SeoMetaJson AS jsonb),
                custom_fields_json = CAST(@CustomFieldsJson AS jsonb),
                custom_css = @CustomCss,
                updated_by = @UpdatedBy,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @Id AND is_deleted = FALSE;";
        var rows = await conn.ExecuteAsync(sql, page);
        return rows > 0;
    }

    public async Task<bool> PublishAsync(
        Guid id,
        string blocksJson,
        int nextRevision,
        DateTime? publishedAt,
        DateTime? scheduledAt,
        string status,
        string updatedBy)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_pages
            SET blocks_json = CAST(@blocksJson AS jsonb),
                draft_blocks_json = NULL,
                status = @status,
                current_revision = @nextRevision,
                published_at = @publishedAt,
                scheduled_at = @scheduledAt,
                updated_by = @updatedBy,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @id AND is_deleted = FALSE;";
        var rows = await conn.ExecuteAsync(sql, new
        {
            id,
            blocksJson,
            nextRevision,
            publishedAt,
            scheduledAt,
            status,
            updatedBy
        });
        return rows > 0;
    }

    public async Task<bool> UpdateStatusAsync(Guid id, string status, string updatedBy)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_pages
            SET status = @status,
                updated_by = @updatedBy,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @id AND is_deleted = FALSE;";
        var rows = await conn.ExecuteAsync(sql, new { id, status, updatedBy });
        return rows > 0;
    }

    public async Task<bool> RestoreFromTrashAsync(Guid id, string updatedBy)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_pages
            SET status = 'DRAFT',
                updated_by = @updatedBy,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @id AND is_deleted = FALSE AND status = 'TRASH';";
        var rows = await conn.ExecuteAsync(sql, new { id, updatedBy });
        return rows > 0;
    }

    public async Task<bool> SoftDeleteAsync(Guid id, string updatedBy)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_pages
            SET is_deleted = TRUE,
                deleted_at = CURRENT_TIMESTAMP,
                updated_by = @updatedBy,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @id AND is_deleted = FALSE;";
        var rows = await conn.ExecuteAsync(sql, new { id, updatedBy });
        return rows > 0;
    }
}
