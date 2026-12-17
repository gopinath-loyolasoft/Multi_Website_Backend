using CollegeWebsitePlatform.Application.Common.Interfaces;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;
using Dapper;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Repositories;

public class CustomPageRevisionRepository : ICustomPageRevisionRepository
{
    private readonly ITenantDbConnectionFactory _db;

    public CustomPageRevisionRepository(ITenantDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<CustomPageRevision>> GetByPageIdAsync(Guid pageId)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id,
                   page_id AS PageId,
                   revision_number AS RevisionNumber,
                   title AS Title,
                   slug AS Slug,
                   blocks_json::text AS BlocksJson,
                   page_settings_json::text AS PageSettingsJson,
                   seo_meta_json::text AS SeoMetaJson,
                   custom_fields_json::text AS CustomFieldsJson,
                   custom_css AS CustomCss,
                   note AS Note,
                   created_by AS CreatedBy,
                   created_at AS CreatedAt
            FROM custom_page_revisions
            WHERE page_id = @pageId
            ORDER BY revision_number DESC;";
        return await conn.QueryAsync<CustomPageRevision>(sql, new { pageId });
    }

    public async Task<CustomPageRevision?> GetByIdAsync(Guid pageId, Guid revisionId)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id,
                   page_id AS PageId,
                   revision_number AS RevisionNumber,
                   title AS Title,
                   slug AS Slug,
                   blocks_json::text AS BlocksJson,
                   page_settings_json::text AS PageSettingsJson,
                   seo_meta_json::text AS SeoMetaJson,
                   custom_fields_json::text AS CustomFieldsJson,
                   custom_css AS CustomCss,
                   note AS Note,
                   created_by AS CreatedBy,
                   created_at AS CreatedAt
            FROM custom_page_revisions
            WHERE page_id = @pageId AND id = @revisionId;";
        return await conn.QueryFirstOrDefaultAsync<CustomPageRevision>(sql, new { pageId, revisionId });
    }

    public async Task<int> GetNextRevisionNumberAsync(Guid pageId)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"SELECT COALESCE(MAX(revision_number), 0) + 1 FROM custom_page_revisions WHERE page_id = @pageId;";
        return await conn.ExecuteScalarAsync<int>(sql, new { pageId });
    }

    public async Task<Guid> CreateAsync(CustomPageRevision revision)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            INSERT INTO custom_page_revisions (
                id, page_id, revision_number, title, slug, blocks_json, page_settings_json,
                seo_meta_json, custom_fields_json, custom_css, note, created_by, created_at
            )
            VALUES (
                @Id, @PageId, @RevisionNumber, @Title, @Slug,
                CAST(@BlocksJson AS jsonb), CAST(@PageSettingsJson AS jsonb),
                CAST(@SeoMetaJson AS jsonb), CAST(@CustomFieldsJson AS jsonb), @CustomCss, @Note, @CreatedBy, CURRENT_TIMESTAMP
            )
            RETURNING id;";
        return await conn.ExecuteScalarAsync<Guid>(sql, revision);
    }
}

public class CustomPageTemplateRepository : ICustomPageTemplateRepository
{
    private readonly ITenantDbConnectionFactory _db;

    public CustomPageTemplateRepository(ITenantDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<CustomPageTemplate>> GetAllAsync(string? templateType = null)
    {
        using var conn = _db.CreateConnection();
        var sql = @"
            SELECT id AS Id, slug AS Slug, name AS Name, description AS Description,
                   template_type AS TemplateType, blocks_json::text AS BlocksJson,
                   settings_json::text AS SettingsJson, is_default AS IsDefault,
                   is_system AS IsSystem, is_deleted AS IsDeleted, deleted_at AS DeletedAt,
                   created_by AS CreatedBy, created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM custom_page_templates
            WHERE is_deleted = FALSE";

        var param = new DynamicParameters();
        if (!string.IsNullOrWhiteSpace(templateType))
        {
            sql += " AND UPPER(template_type) = UPPER(@templateType)";
            param.Add("templateType", templateType.Trim());
        }

        sql += " ORDER BY is_system DESC, is_default DESC, name ASC;";
        return await conn.QueryAsync<CustomPageTemplate>(sql, param);
    }

    public async Task<CustomPageTemplate?> GetByIdAsync(Guid id)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id, slug AS Slug, name AS Name, description AS Description,
                   template_type AS TemplateType, blocks_json::text AS BlocksJson,
                   settings_json::text AS SettingsJson, is_default AS IsDefault,
                   is_system AS IsSystem, is_deleted AS IsDeleted, deleted_at AS DeletedAt,
                   created_by AS CreatedBy, created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM custom_page_templates
            WHERE id = @id AND is_deleted = FALSE;";
        return await conn.QueryFirstOrDefaultAsync<CustomPageTemplate>(sql, new { id });
    }

    public async Task<CustomPageTemplate?> GetDefaultPageTemplateAsync()
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id, slug AS Slug, name AS Name, description AS Description,
                   template_type AS TemplateType, blocks_json::text AS BlocksJson,
                   settings_json::text AS SettingsJson, is_default AS IsDefault,
                   is_system AS IsSystem, is_deleted AS IsDeleted, deleted_at AS DeletedAt,
                   created_by AS CreatedBy, created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM custom_page_templates
            WHERE is_deleted = FALSE AND template_type = 'PAGE'
            ORDER BY is_default DESC, created_at ASC
            LIMIT 1;";
        return await conn.QueryFirstOrDefaultAsync<CustomPageTemplate>(sql);
    }

    public async Task<CustomPageTemplate?> GetActiveByTypeAsync(string templateType)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id, slug AS Slug, name AS Name, description AS Description,
                   template_type AS TemplateType, blocks_json::text AS BlocksJson,
                   settings_json::text AS SettingsJson, is_default AS IsDefault,
                   is_system AS IsSystem, is_deleted AS IsDeleted, deleted_at AS DeletedAt,
                   created_by AS CreatedBy, created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM custom_page_templates
            WHERE is_deleted = FALSE AND UPPER(template_type) = UPPER(@templateType)
            ORDER BY is_default DESC, updated_at DESC, created_at DESC
            LIMIT 1;";
        return await conn.QueryFirstOrDefaultAsync<CustomPageTemplate>(sql, new { templateType });
    }

    public async Task<bool> SlugExistsAsync(string slug, Guid? excludeId = null)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT EXISTS (
                SELECT 1 FROM custom_page_templates
                WHERE LOWER(slug) = LOWER(@slug) AND is_deleted = FALSE
                  AND (@excludeId IS NULL OR id <> @excludeId)
            );";
        return await conn.ExecuteScalarAsync<bool>(sql, new { slug, excludeId });
    }

    public async Task<Guid> CreateAsync(CustomPageTemplate template)
    {
        using var conn = _db.CreateConnection();
        if (template.IsDefault)
        {
            await conn.ExecuteAsync(
                "UPDATE custom_page_templates SET is_default = FALSE WHERE template_type = @TemplateType AND is_deleted = FALSE;",
                new { template.TemplateType });
        }

        const string sql = @"
            INSERT INTO custom_page_templates (
                id, slug, name, description, template_type, blocks_json, settings_json,
                is_default, is_system, created_by, created_at, updated_at
            )
            VALUES (
                @Id, LOWER(@Slug), @Name, @Description, UPPER(@TemplateType),
                CAST(@BlocksJson AS jsonb), CAST(@SettingsJson AS jsonb),
                @IsDefault, @IsSystem, @CreatedBy, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
            )
            RETURNING id;";
        return await conn.ExecuteScalarAsync<Guid>(sql, template);
    }

    public async Task<bool> UpdateAsync(CustomPageTemplate template)
    {
        using var conn = _db.CreateConnection();
        if (template.IsDefault)
        {
            await conn.ExecuteAsync(
                "UPDATE custom_page_templates SET is_default = FALSE WHERE template_type = @TemplateType AND id <> @Id AND is_deleted = FALSE;",
                new { template.TemplateType, template.Id });
        }

        const string sql = @"
            UPDATE custom_page_templates
            SET slug = LOWER(@Slug),
                name = @Name,
                description = @Description,
                template_type = UPPER(@TemplateType),
                blocks_json = CAST(@BlocksJson AS jsonb),
                settings_json = CAST(@SettingsJson AS jsonb),
                is_default = @IsDefault,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @Id AND is_deleted = FALSE;";
        var rows = await conn.ExecuteAsync(sql, template);
        return rows > 0;
    }

    public async Task<bool> SoftDeleteAsync(Guid id)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_page_templates
            SET is_deleted = TRUE, deleted_at = CURRENT_TIMESTAMP, updated_at = CURRENT_TIMESTAMP
            WHERE id = @id AND is_deleted = FALSE AND is_system = FALSE;";
        var rows = await conn.ExecuteAsync(sql, new { id });
        return rows > 0;
    }
}
