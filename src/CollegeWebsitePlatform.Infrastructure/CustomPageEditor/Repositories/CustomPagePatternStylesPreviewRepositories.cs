using CollegeWebsitePlatform.Application.Common.Interfaces;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;
using Dapper;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Repositories;

public class CustomPagePatternRepository : ICustomPagePatternRepository
{
    private readonly ITenantDbConnectionFactory _db;

    public CustomPagePatternRepository(ITenantDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<CustomPagePattern>> GetAllAsync(string? category = null, bool? syncedOnly = null)
    {
        using var conn = _db.CreateConnection();
        var conditions = new List<string> { "is_deleted = FALSE" };
        var param = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(category))
        {
            conditions.Add("LOWER(category) = LOWER(@category)");
            param.Add("category", category.Trim());
        }

        if (syncedOnly.HasValue)
        {
            conditions.Add("is_synced = @syncedOnly");
            param.Add("syncedOnly", syncedOnly.Value);
        }

        var sql = $@"
            SELECT id AS Id, slug AS Slug, title AS Title, category AS Category,
                   description AS Description, is_synced AS IsSynced,
                   blocks_json::text AS BlocksJson, thumbnail_url AS ThumbnailUrl,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt,
                   created_by AS CreatedBy, created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM custom_page_patterns
            WHERE {string.Join(" AND ", conditions)}
            ORDER BY is_synced DESC, category ASC, title ASC;";

        return await conn.QueryAsync<CustomPagePattern>(sql, param);
    }

    public async Task<CustomPagePattern?> GetByIdAsync(Guid id)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id, slug AS Slug, title AS Title, category AS Category,
                   description AS Description, is_synced AS IsSynced,
                   blocks_json::text AS BlocksJson, thumbnail_url AS ThumbnailUrl,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt,
                   created_by AS CreatedBy, created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM custom_page_patterns
            WHERE id = @id AND is_deleted = FALSE;";
        return await conn.QueryFirstOrDefaultAsync<CustomPagePattern>(sql, new { id });
    }

    public async Task<Dictionary<Guid, CustomPagePattern>> GetByIdsAsync(IEnumerable<Guid> ids)
    {
        var idArray = ids.Distinct().ToArray();
        if (idArray.Length == 0) return new Dictionary<Guid, CustomPagePattern>();

        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id, slug AS Slug, title AS Title, category AS Category,
                   description AS Description, is_synced AS IsSynced,
                   blocks_json::text AS BlocksJson, thumbnail_url AS ThumbnailUrl,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt,
                   created_by AS CreatedBy, created_at AS CreatedAt, updated_at AS UpdatedAt
            FROM custom_page_patterns
            WHERE id = ANY(@idArray) AND is_deleted = FALSE;";

        var rows = await conn.QueryAsync<CustomPagePattern>(sql, new { idArray });
        return rows.ToDictionary(r => r.Id, r => r);
    }

    public async Task<bool> SlugExistsAsync(string slug, Guid? excludeId = null)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT EXISTS (
                SELECT 1 FROM custom_page_patterns
                WHERE LOWER(slug) = LOWER(@slug) AND is_deleted = FALSE
                  AND (@excludeId IS NULL OR id <> @excludeId)
            );";
        return await conn.ExecuteScalarAsync<bool>(sql, new { slug, excludeId });
    }

    public async Task<Guid> CreateAsync(CustomPagePattern pattern)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            INSERT INTO custom_page_patterns (
                id, slug, title, category, description, is_synced, blocks_json,
                thumbnail_url, created_by, created_at, updated_at
            )
            VALUES (
                @Id, LOWER(@Slug), @Title, @Category, @Description, @IsSynced,
                CAST(@BlocksJson AS jsonb), @ThumbnailUrl, @CreatedBy, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
            )
            RETURNING id;";
        return await conn.ExecuteScalarAsync<Guid>(sql, pattern);
    }

    public async Task<bool> UpdateAsync(CustomPagePattern pattern)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_page_patterns
            SET slug = LOWER(@Slug),
                title = @Title,
                category = @Category,
                description = @Description,
                is_synced = @IsSynced,
                blocks_json = CAST(@BlocksJson AS jsonb),
                thumbnail_url = @ThumbnailUrl,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @Id AND is_deleted = FALSE;";
        var rows = await conn.ExecuteAsync(sql, pattern);
        return rows > 0;
    }

    public async Task<bool> SoftDeleteAsync(Guid id)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            UPDATE custom_page_patterns
            SET is_deleted = TRUE, deleted_at = CURRENT_TIMESTAMP, updated_at = CURRENT_TIMESTAMP
            WHERE id = @id AND is_deleted = FALSE;";
        var rows = await conn.ExecuteAsync(sql, new { id });
        return rows > 0;
    }
}

public class CustomPageStylesRepository : ICustomPageStylesRepository
{
    private readonly ITenantDbConnectionFactory _db;

    public CustomPageStylesRepository(ITenantDbConnectionFactory db) => _db = db;

    public async Task<CustomPageStyles?> GetAsync()
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id,
                   active_preset_name AS ActivePresetName,
                   palette_json::text AS PaletteJson,
                   typography_json::text AS TypographyJson,
                   layout_json::text AS LayoutJson,
                   blocks_default_styles_json::text AS BlocksDefaultStylesJson,
                   site_identity_json::text AS SiteIdentityJson,
                   homepage_settings_json::text AS HomepageSettingsJson,
                   revisions_json::text AS RevisionsJson,
                   custom_css AS CustomCss,
                   updated_by AS UpdatedBy,
                   created_at AS CreatedAt,
                   updated_at AS UpdatedAt
            FROM custom_page_styles
            ORDER BY created_at ASC
            LIMIT 1;";
        return await conn.QueryFirstOrDefaultAsync<CustomPageStyles>(sql);
    }

    public async Task<CustomPageStyles> UpsertAsync(CustomPageStyles styles)
    {
        using var conn = _db.CreateConnection();
        var existing = await GetAsync();
        if (existing == null)
        {
            const string insertSql = @"
                INSERT INTO custom_page_styles (
                    id, active_preset_name, palette_json, typography_json, layout_json,
                    blocks_default_styles_json, site_identity_json, homepage_settings_json,
                    revisions_json, custom_css, updated_by, created_at, updated_at
                )
                VALUES (
                    @Id, @ActivePresetName, CAST(@PaletteJson AS jsonb), CAST(@TypographyJson AS jsonb),
                    CAST(@LayoutJson AS jsonb), CAST(@BlocksDefaultStylesJson AS jsonb),
                    CAST(@SiteIdentityJson AS jsonb), CAST(@HomepageSettingsJson AS jsonb),
                    CAST(@RevisionsJson AS jsonb), @CustomCss, @UpdatedBy, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
                );";
            await conn.ExecuteAsync(insertSql, styles);
            return (await GetAsync()) ?? styles;
        }

        styles.Id = existing.Id;
        const string updateSql = @"
            UPDATE custom_page_styles
            SET active_preset_name = @ActivePresetName,
                palette_json = CAST(@PaletteJson AS jsonb),
                typography_json = CAST(@TypographyJson AS jsonb),
                layout_json = CAST(@LayoutJson AS jsonb),
                blocks_default_styles_json = CAST(@BlocksDefaultStylesJson AS jsonb),
                site_identity_json = CAST(@SiteIdentityJson AS jsonb),
                homepage_settings_json = CAST(@HomepageSettingsJson AS jsonb),
                revisions_json = CAST(@RevisionsJson AS jsonb),
                custom_css = @CustomCss,
                updated_by = @UpdatedBy,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @Id;";
        await conn.ExecuteAsync(updateSql, styles);
        return (await GetAsync()) ?? styles;
    }
}

public class CustomPagePreviewRepository : ICustomPagePreviewRepository
{
    private readonly ITenantDbConnectionFactory _db;

    public CustomPagePreviewRepository(ITenantDbConnectionFactory db) => _db = db;

    public async Task<Guid> CreateAsync(CustomPagePreview preview)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            INSERT INTO custom_page_previews (id, page_id, token, expires_at, created_by, created_at)
            VALUES (@Id, @PageId, @Token, @ExpiresAt, @CreatedBy, CURRENT_TIMESTAMP)
            RETURNING id;";
        return await conn.ExecuteScalarAsync<Guid>(sql, preview);
    }

    public async Task<CustomPagePreview?> GetValidByTokenAsync(string token)
    {
        using var conn = _db.CreateConnection();
        const string sql = @"
            SELECT id AS Id, page_id AS PageId, token AS Token, expires_at AS ExpiresAt,
                   created_by AS CreatedBy, created_at AS CreatedAt
            FROM custom_page_previews
            WHERE token = @token AND expires_at > CURRENT_TIMESTAMP;";
        return await conn.QueryFirstOrDefaultAsync<CustomPagePreview>(sql, new { token });
    }

    public async Task<int> DeleteExpiredAsync()
    {
        using var conn = _db.CreateConnection();
        return await conn.ExecuteAsync("DELETE FROM custom_page_previews WHERE expires_at <= CURRENT_TIMESTAMP;");
    }
}

public class LegacySlugLookupRepository : ILegacySlugLookupRepository
{
    private readonly ITenantDbConnectionFactory _db;

    public LegacySlugLookupRepository(ITenantDbConnectionFactory db) => _db = db;

    public async Task<bool> SlugExistsInLegacyPagesAsync(string slug)
    {
        using var conn = _db.CreateConnection();
        const string sql = "SELECT EXISTS (SELECT 1 FROM pages WHERE LOWER(slug) = LOWER(@slug) AND is_deleted = FALSE);";
        return await conn.ExecuteScalarAsync<bool>(sql, new { slug });
    }
}
