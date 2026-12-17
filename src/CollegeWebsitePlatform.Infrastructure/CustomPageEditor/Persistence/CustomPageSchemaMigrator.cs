using Dapper;
using Npgsql;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Persistence;

/// <summary>
/// Idempotently creates and seeds the isolated CustomPageEditor tables inside a college tenant PostgreSQL database.
/// </summary>
public static class CustomPageSchemaMigrator
{
    public static async Task MigrateAsync(NpgsqlConnection conn)
    {
        const string schemaSql = @"
        CREATE EXTENSION IF NOT EXISTS ""pgcrypto"";

        CREATE TABLE IF NOT EXISTS custom_page_templates (
            id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
            slug VARCHAR(150) NOT NULL,
            name VARCHAR(200) NOT NULL,
            description TEXT,
            template_type VARCHAR(30) NOT NULL DEFAULT 'PAGE',
            blocks_json JSONB NOT NULL DEFAULT '[]'::jsonb,
            settings_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            is_default BOOLEAN NOT NULL DEFAULT FALSE,
            is_system BOOLEAN NOT NULL DEFAULT FALSE,
            is_deleted BOOLEAN NOT NULL DEFAULT FALSE,
            deleted_at TIMESTAMP WITH TIME ZONE NULL,
            created_by VARCHAR(100) NOT NULL DEFAULT 'system',
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            updated_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
        );

        CREATE UNIQUE INDEX IF NOT EXISTS idx_custom_page_templates_slug_active
            ON custom_page_templates (LOWER(slug)) WHERE is_deleted = FALSE;

        CREATE TABLE IF NOT EXISTS custom_pages (
            id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
            slug VARCHAR(150) NOT NULL,
            title VARCHAR(255) NOT NULL,
            excerpt TEXT,
            featured_image_url VARCHAR(500),
            status VARCHAR(20) NOT NULL DEFAULT 'DRAFT',
            template_id UUID NULL REFERENCES custom_page_templates(id) ON DELETE SET NULL,
            show_header_footer BOOLEAN NOT NULL DEFAULT TRUE,
            override_legacy_page BOOLEAN NOT NULL DEFAULT FALSE,
            blocks_json JSONB NOT NULL DEFAULT '[]'::jsonb,
            draft_blocks_json JSONB NULL,
            page_settings_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            seo_meta_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            custom_fields_json JSONB NOT NULL DEFAULT '[]'::jsonb,
            custom_css TEXT,
            current_revision INT NOT NULL DEFAULT 1,
            published_at TIMESTAMP WITH TIME ZONE NULL,
            scheduled_at TIMESTAMP WITH TIME ZONE NULL,
            is_deleted BOOLEAN NOT NULL DEFAULT FALSE,
            deleted_at TIMESTAMP WITH TIME ZONE NULL,
            created_by VARCHAR(100) NOT NULL DEFAULT 'admin',
            updated_by VARCHAR(100) NOT NULL DEFAULT 'admin',
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            updated_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
        );

        CREATE UNIQUE INDEX IF NOT EXISTS idx_custom_pages_slug_active
            ON custom_pages (LOWER(slug)) WHERE is_deleted = FALSE;

        CREATE INDEX IF NOT EXISTS idx_custom_pages_status
            ON custom_pages (status) WHERE is_deleted = FALSE;

        CREATE TABLE IF NOT EXISTS custom_page_revisions (
            id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
            page_id UUID NOT NULL REFERENCES custom_pages(id) ON DELETE CASCADE,
            revision_number INT NOT NULL,
            title VARCHAR(255) NOT NULL,
            slug VARCHAR(150) NOT NULL,
            blocks_json JSONB NOT NULL DEFAULT '[]'::jsonb,
            page_settings_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            seo_meta_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            custom_fields_json JSONB NOT NULL DEFAULT '[]'::jsonb,
            custom_css TEXT,
            note VARCHAR(255),
            created_by VARCHAR(100) NOT NULL DEFAULT 'admin',
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            CONSTRAINT uq_custom_page_revision UNIQUE (page_id, revision_number)
        );

        CREATE INDEX IF NOT EXISTS idx_custom_page_revisions_page
            ON custom_page_revisions (page_id, revision_number DESC);

        CREATE TABLE IF NOT EXISTS custom_page_patterns (
            id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
            slug VARCHAR(150) NOT NULL,
            title VARCHAR(200) NOT NULL,
            category VARCHAR(80) NOT NULL DEFAULT 'General',
            description TEXT,
            is_synced BOOLEAN NOT NULL DEFAULT FALSE,
            blocks_json JSONB NOT NULL DEFAULT '[]'::jsonb,
            thumbnail_url VARCHAR(500),
            is_deleted BOOLEAN NOT NULL DEFAULT FALSE,
            deleted_at TIMESTAMP WITH TIME ZONE NULL,
            created_by VARCHAR(100) NOT NULL DEFAULT 'admin',
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            updated_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
        );

        CREATE UNIQUE INDEX IF NOT EXISTS idx_custom_page_patterns_slug_active
            ON custom_page_patterns (LOWER(slug)) WHERE is_deleted = FALSE;

        CREATE TABLE IF NOT EXISTS custom_page_styles (
            id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
            active_preset_name VARCHAR(100) NOT NULL DEFAULT 'College Default',
            palette_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            typography_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            layout_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            blocks_default_styles_json JSONB NOT NULL DEFAULT '{}'::jsonb,
            site_identity_json JSONB NOT NULL DEFAULT '{""logoUrl"":"""",""siteIconUrl"":"""",""useLogoAsIcon"":false,""siteTitle"":"""",""siteTagline"":""""}'::jsonb,
            homepage_settings_json JSONB NOT NULL DEFAULT '{""mode"":""DEFAULT"",""homepagePageId"":null}'::jsonb,
            custom_css TEXT,
            updated_by VARCHAR(100) NOT NULL DEFAULT 'system',
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
            updated_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
        );

        ALTER TABLE custom_page_styles
            ADD COLUMN IF NOT EXISTS site_identity_json JSONB NOT NULL DEFAULT '{""logoUrl"":"""",""siteIconUrl"":"""",""useLogoAsIcon"":false,""siteTitle"":"""",""siteTagline"":""""}'::jsonb;

        ALTER TABLE custom_page_styles
            ADD COLUMN IF NOT EXISTS homepage_settings_json JSONB NOT NULL DEFAULT '{""mode"":""DEFAULT"",""homepagePageId"":null}'::jsonb;

        ALTER TABLE custom_page_styles
            ADD COLUMN IF NOT EXISTS revisions_json JSONB NOT NULL DEFAULT '[]'::jsonb;

        ALTER TABLE custom_pages
            ADD COLUMN IF NOT EXISTS custom_fields_json JSONB NOT NULL DEFAULT '[]'::jsonb;

        ALTER TABLE custom_page_revisions
            ADD COLUMN IF NOT EXISTS custom_fields_json JSONB NOT NULL DEFAULT '[]'::jsonb;

        CREATE TABLE IF NOT EXISTS custom_page_previews (
            id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
            page_id UUID NOT NULL REFERENCES custom_pages(id) ON DELETE CASCADE,
            token VARCHAR(128) UNIQUE NOT NULL,
            expires_at TIMESTAMP WITH TIME ZONE NOT NULL,
            created_by VARCHAR(100) NOT NULL DEFAULT 'admin',
            created_at TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
        );

        CREATE INDEX IF NOT EXISTS idx_custom_page_previews_expires
            ON custom_page_previews (expires_at);
        ";

        await conn.ExecuteAsync(schemaSql);

        // Seed default Global Styles singleton if none exists
        const string seedStylesSql = @"
        INSERT INTO custom_page_styles (
            active_preset_name, palette_json, typography_json, layout_json, blocks_default_styles_json, updated_by
        )
        SELECT
            'College Default',
            '{""primary"":""#1d4ed8"",""secondary"":""#0f172a"",""accent"":""#f59e0b"",""background"":""#ffffff"",""surface"":""#f8fafc"",""text"":""#0f172a"",""mutedText"":""#475569""}'::jsonb,
            '{""headingFont"":""Inter, system-ui, sans-serif"",""bodyFont"":""Inter, system-ui, sans-serif"",""baseFontSize"":""16px"",""lineHeight"":""1.6"",""customFonts"":[]}'::jsonb,
            '{""contentSize"":""840px"",""wideSize"":""1240px"",""blockGap"":""24px"",""paddingX"":""24px""}'::jsonb,
            '{}'::jsonb,
            'system'
        WHERE NOT EXISTS (SELECT 1 FROM custom_page_styles);";

        await conn.ExecuteAsync(seedStylesSql);

        // Seed system starter templates if none exist
        const string seedTemplatesSql = @"
        INSERT INTO custom_page_templates (slug, name, description, template_type, blocks_json, settings_json, is_default, is_system, created_by)
        SELECT 'standard-college-page', 'Standard College Page', 'Default constrained content layout inside college Header and Footer.', 'PAGE', '[]'::jsonb, '{""containerWidth"":""wide"",""showPageTitle"":true}'::jsonb, TRUE, TRUE, 'system'
        WHERE NOT EXISTS (SELECT 1 FROM custom_page_templates WHERE LOWER(slug) = 'standard-college-page' AND is_deleted = FALSE);

        INSERT INTO custom_page_templates (slug, name, description, template_type, blocks_json, settings_json, is_default, is_system, created_by)
        SELECT 'blank-landing-canvas', 'Blank Landing Canvas', 'Edge-to-edge full-width canvas ideal for events, admissions campaigns, and microsites.', 'PAGE', '[]'::jsonb, '{""containerWidth"":""full"",""showPageTitle"":false}'::jsonb, FALSE, TRUE, 'system'
        WHERE NOT EXISTS (SELECT 1 FROM custom_page_templates WHERE LOWER(slug) = 'blank-landing-canvas' AND is_deleted = FALSE);

        INSERT INTO custom_page_templates (slug, name, description, template_type, blocks_json, settings_json, is_default, is_system, created_by)
        SELECT 'college-header-default', 'College Block Header', 'Starter Header Template Part combining Site Logo and Navigation.', 'HEADER', '[{""id"":""hdr-row"",""type"":""ROW"",""content"":{},""styles"":{""dimensions"":{""padding"":{""top"":""12px"",""bottom"":""12px"",""left"":""24px"",""right"":""24px""}}},""layout"":{""type"":""flex"",""justifyContent"":""space-between"",""alignItems"":""center""},""children"":[{""id"":""hdr-logo"",""type"":""SITE_LOGO"",""content"":{""width"":""48px"",""showTitle"":true}},{""id"":""hdr-nav"",""type"":""NAVIGATION"",""content"":{""orientation"":""horizontal"",""items"":[{""label"":""Home"",""url"":""/""},{""label"":""About"",""url"":""/about""},{""label"":""Admissions"",""url"":""/admissions""}]}}]}]'::jsonb, '{""containerWidth"":""wide""}'::jsonb, TRUE, TRUE, 'system'
        WHERE NOT EXISTS (SELECT 1 FROM custom_page_templates WHERE LOWER(slug) = 'college-header-default' AND is_deleted = FALSE);

        INSERT INTO custom_page_templates (slug, name, description, template_type, blocks_json, settings_json, is_default, is_system, created_by)
        SELECT 'college-footer-default', 'College Block Footer', 'Starter Footer Template Part combining Site Title, Tagline, and copyright shortcode.', 'FOOTER', '[{""id"":""ftr-group"",""type"":""GROUP"",""content"":{},""styles"":{""color"":{""background"":""#0f172a"",""text"":""#f8fafc""},""dimensions"":{""padding"":{""top"":""32px"",""bottom"":""32px"",""left"":""24px"",""right"":""24px""}}},""children"":[{""id"":""ftr-title"",""type"":""SITE_TITLE"",""content"":{}},{""id"":""ftr-tag"",""type"":""SITE_TAGLINE"",""content"":{}},{""id"":""ftr-copy"",""type"":""SHORTCODE"",""content"":{""code"":""© [current_year] [site_name]. All rights reserved.""}}]}]'::jsonb, '{""containerWidth"":""wide""}'::jsonb, TRUE, TRUE, 'system'
        WHERE NOT EXISTS (SELECT 1 FROM custom_page_templates WHERE LOWER(slug) = 'college-footer-default' AND is_deleted = FALSE);";

        await conn.ExecuteAsync(seedTemplatesSql);
    }
}
