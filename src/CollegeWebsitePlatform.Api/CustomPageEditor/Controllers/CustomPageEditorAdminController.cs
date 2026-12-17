using System.Security.Claims;
using CollegeWebsitePlatform.Api.Middleware;
using CollegeWebsitePlatform.Application.Common.Models;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Application.DTOs;
using CollegeWebsitePlatform.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CollegeWebsitePlatform.Api.CustomPageEditor.Controllers;

[ApiController]
[Route("api/v1/admin/custom-page-editor")]
[Authorize]
[ServiceFilter(typeof(TenantAuthorizationFilter))]
[RequireFeature("PAGES")]
public class CustomPageEditorAdminController : ControllerBase
{
    private readonly ICustomPageEditorService _editorService;

    public CustomPageEditorAdminController(ICustomPageEditorService editorService)
        => _editorService = editorService;

    private string CurrentUser => User.FindFirstValue(ClaimTypes.Name) ?? "admin";

    // ───────────────────────────────────────────────────────────────────────────
    // Pages Endpoints
    // ───────────────────────────────────────────────────────────────────────────

    [HttpGet("pages")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<PaginatedResponse<CustomPageSummaryDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPages([FromQuery] CustomPageFilterRequest filter)
    {
        var result = await _editorService.GetPagesAsync(filter);
        return Ok(ApiResponse<PaginatedResponse<CustomPageSummaryDto>>.Ok(result));
    }

    [HttpGet("custom-field-keys")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<string>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomFieldKeys()
    {
        var keys = await _editorService.GetDistinctCustomFieldKeysAsync();
        return Ok(ApiResponse<IEnumerable<string>>.Ok(keys));
    }

    [HttpGet("pages/{id:guid}")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPageById([FromRoute] Guid id)
    {
        var page = await _editorService.GetPageByIdAsync(id);
        if (page == null) return NotFound(ApiResponse<object>.Fail("Custom page not found."));
        return Ok(ApiResponse<CustomPageDetailDto>.Ok(page));
    }

    [HttpPost("pages")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageDetailDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePage([FromBody] CreateCustomPageRequest request)
    {
        try
        {
            var created = await _editorService.CreatePageAsync(request, CurrentUser);
            return Created($"/api/v1/admin/custom-page-editor/pages/{created.Id}",
                ApiResponse<CustomPageDetailDto>.Ok(created, "Custom page draft created."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpPut("pages/{id:guid}/draft")]
    [HttpPost("pages/{id:guid}/draft")] // POST alias for environments where PUT/DELETE are filtered by IIS WebDAV
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveDraft([FromRoute] Guid id, [FromBody] SaveCustomPageDraftRequest request)
    {
        try
        {
            var updated = await _editorService.SaveDraftAsync(id, request, CurrentUser);
            return Ok(ApiResponse<CustomPageDetailDto>.Ok(updated, "Draft saved."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpPost("pages/{id:guid}/publish")]
    [Permission(PermissionCodes.PagePublish)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> PublishPage([FromRoute] Guid id, [FromBody] PublishCustomPageRequest? request = null)
    {
        try
        {
            var published = await _editorService.PublishPageAsync(id, request, CurrentUser);
            return Ok(ApiResponse<CustomPageDetailDto>.Ok(published, "Custom page published."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpPost("pages/{id:guid}/unpublish")]
    [Permission(PermissionCodes.PagePublish)]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UnpublishPage([FromRoute] Guid id)
    {
        var ok = await _editorService.UnpublishPageAsync(id, CurrentUser);
        if (!ok) return NotFound(ApiResponse<object>.Fail("Custom page not found."));
        return Ok(ApiResponse<bool>.Ok(true, "Custom page moved to Draft."));
    }

    [HttpPost("pages/{id:guid}/trash")]
    [Permission(PermissionCodes.PagePublish)]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> MoveToTrash([FromRoute] Guid id)
    {
        var ok = await _editorService.MoveToTrashAsync(id, CurrentUser);
        if (!ok) return NotFound(ApiResponse<object>.Fail("Custom page not found."));
        return Ok(ApiResponse<bool>.Ok(true, "Custom page moved to Trash."));
    }

    [HttpPost("pages/{id:guid}/restore")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RestoreFromTrash([FromRoute] Guid id)
    {
        var ok = await _editorService.RestoreFromTrashAsync(id, CurrentUser);
        if (!ok) return NotFound(ApiResponse<object>.Fail("Custom page not found in Trash."));
        return Ok(ApiResponse<bool>.Ok(true, "Custom page restored as Draft."));
    }

    [HttpDelete("pages/{id:guid}")]
    [HttpPost("pages/{id:guid}/delete")]
    [Permission(PermissionCodes.PagePublish)]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> DeletePage([FromRoute] Guid id)
    {
        var ok = await _editorService.DeletePageAsync(id, CurrentUser);
        if (!ok) return NotFound(ApiResponse<object>.Fail("Custom page not found."));
        return Ok(ApiResponse<bool>.Ok(true, "Custom page deleted."));
    }

    [HttpPost("pages/{id:guid}/duplicate")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageDetailDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> DuplicatePage([FromRoute] Guid id)
    {
        try
        {
            var copy = await _editorService.DuplicatePageAsync(id, CurrentUser);
            return Created($"/api/v1/admin/custom-page-editor/pages/{copy.Id}",
                ApiResponse<CustomPageDetailDto>.Ok(copy, "Custom page duplicated."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpGet("pages/{id:guid}/revisions")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<CustomPageRevisionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRevisions([FromRoute] Guid id)
    {
        var list = await _editorService.GetRevisionsAsync(id);
        return Ok(ApiResponse<IEnumerable<CustomPageRevisionDto>>.Ok(list));
    }

    [HttpPost("pages/{id:guid}/revisions/{revisionId:guid}/restore")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RestoreRevision([FromRoute] Guid id, [FromRoute] Guid revisionId)
    {
        try
        {
            var restored = await _editorService.RestoreRevisionToDraftAsync(id, revisionId, CurrentUser);
            return Ok(ApiResponse<CustomPageDetailDto>.Ok(restored, "Revision restored into page draft."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpPost("pages/{id:guid}/preview-token")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPagePreviewTokenDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CreatePreviewToken([FromRoute] Guid id)
    {
        try
        {
            var tokenDto = await _editorService.CreatePreviewTokenAsync(id, CurrentUser);
            return Ok(ApiResponse<CustomPagePreviewTokenDto>.Ok(tokenDto));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Templates Endpoints
    // ───────────────────────────────────────────────────────────────────────────

    [HttpGet("templates")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<CustomPageTemplateDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTemplates([FromQuery] string? type = null)
    {
        var list = await _editorService.GetTemplatesAsync(type);
        return Ok(ApiResponse<IEnumerable<CustomPageTemplateDto>>.Ok(list));
    }

    [HttpGet("templates/{id:guid}")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageTemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTemplateById([FromRoute] Guid id)
    {
        var item = await _editorService.GetTemplateByIdAsync(id);
        if (item == null) return NotFound(ApiResponse<object>.Fail("Template not found."));
        return Ok(ApiResponse<CustomPageTemplateDto>.Ok(item));
    }

    [HttpPost("templates")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageTemplateDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateTemplate([FromBody] CreateCustomPageTemplateRequest request)
    {
        try
        {
            var created = await _editorService.CreateTemplateAsync(request, CurrentUser);
            return Created($"/api/v1/admin/custom-page-editor/templates/{created.Id}",
                ApiResponse<CustomPageTemplateDto>.Ok(created, "Template created."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpPut("templates/{id:guid}")]
    [HttpPost("templates/{id:guid}/update")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageTemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTemplate([FromRoute] Guid id, [FromBody] UpdateCustomPageTemplateRequest request)
    {
        try
        {
            var updated = await _editorService.UpdateTemplateAsync(id, request, CurrentUser);
            return Ok(ApiResponse<CustomPageTemplateDto>.Ok(updated, "Template updated."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpDelete("templates/{id:guid}")]
    [HttpPost("templates/{id:guid}/delete")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteTemplate([FromRoute] Guid id)
    {
        try
        {
            var ok = await _editorService.DeleteTemplateAsync(id, CurrentUser);
            if (!ok) return NotFound(ApiResponse<object>.Fail("Template not found."));
            return Ok(ApiResponse<bool>.Ok(true, "Template deleted."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Patterns & Synced Patterns Endpoints
    // ───────────────────────────────────────────────────────────────────────────

    [HttpGet("patterns")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<CustomPagePatternDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPatterns([FromQuery] string? category = null, [FromQuery] bool? syncedOnly = null)
    {
        var list = await _editorService.GetPatternsAsync(category, syncedOnly);
        return Ok(ApiResponse<IEnumerable<CustomPagePatternDto>>.Ok(list));
    }

    [HttpGet("patterns/{id:guid}")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<CustomPagePatternDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPatternById([FromRoute] Guid id)
    {
        var item = await _editorService.GetPatternByIdAsync(id);
        if (item == null) return NotFound(ApiResponse<object>.Fail("Pattern not found."));
        return Ok(ApiResponse<CustomPagePatternDto>.Ok(item));
    }

    [HttpPost("patterns")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPagePatternDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePattern([FromBody] CreateCustomPagePatternRequest request)
    {
        try
        {
            var created = await _editorService.CreatePatternAsync(request, CurrentUser);
            return Created($"/api/v1/admin/custom-page-editor/patterns/{created.Id}",
                ApiResponse<CustomPagePatternDto>.Ok(created, "Pattern created."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpPut("patterns/{id:guid}")]
    [HttpPost("patterns/{id:guid}/update")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPagePatternDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePattern([FromRoute] Guid id, [FromBody] UpdateCustomPagePatternRequest request)
    {
        try
        {
            var updated = await _editorService.UpdatePatternAsync(id, request, CurrentUser);
            return Ok(ApiResponse<CustomPagePatternDto>.Ok(updated, "Pattern updated."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpDelete("patterns/{id:guid}")]
    [HttpPost("patterns/{id:guid}/delete")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> DeletePattern([FromRoute] Guid id)
    {
        var ok = await _editorService.DeletePatternAsync(id, CurrentUser);
        if (!ok) return NotFound(ApiResponse<object>.Fail("Pattern not found."));
        return Ok(ApiResponse<bool>.Ok(true, "Pattern deleted."));
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Global Styles Endpoints
    // ───────────────────────────────────────────────────────────────────────────

    [HttpGet("global-styles")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageStylesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGlobalStyles()
    {
        var styles = await _editorService.GetGlobalStylesAsync();
        return Ok(ApiResponse<CustomPageStylesDto>.Ok(styles));
    }

    [HttpPut("global-styles")]
    [HttpPost("global-styles")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageStylesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateGlobalStyles([FromBody] UpdateCustomPageStylesRequest request)
    {
        try
        {
            var saved = await _editorService.UpdateGlobalStylesAsync(request, CurrentUser);
            return Ok(ApiResponse<CustomPageStylesDto>.Ok(saved, "Global styles updated."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpPost("global-styles/reset")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageStylesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetGlobalStyles()
    {
        var reset = await _editorService.ResetGlobalStylesAsync(CurrentUser);
        return Ok(ApiResponse<CustomPageStylesDto>.Ok(reset, "Global styles reset to defaults."));
    }

    [HttpPost("global-styles/revisions/{revisionId}/restore")]
    [Permission(PermissionCodes.PageManage)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageStylesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RestoreStyleRevision([FromRoute] string revisionId)
    {
        try
        {
            var restored = await _editorService.RestoreStyleRevisionAsync(revisionId, CurrentUser);
            return Ok(ApiResponse<CustomPageStylesDto>.Ok(restored, "Style revision applied."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    [HttpGet("export")]
    [Permission(PermissionCodes.PageView)]
    [ProducesResponseType(typeof(ApiResponse<CustomPageSiteExportDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportSitePackage()
    {
        var exportBundle = await _editorService.ExportSitePackageAsync();
        return Ok(ApiResponse<CustomPageSiteExportDto>.Ok(exportBundle));
    }

    [HttpPost("import-screenshot")]
    [Permission(PermissionCodes.PageManage)]
    [RequestSizeLimit(10_000_000)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ApiResponse<ImportDesignFromScreenshotResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportFromScreenshot(
        [FromServices] IDesignImportService designImportService,
        IFormFile? file,
        [FromForm] string? hint,
        CancellationToken cancellationToken)
    {
        if (file == null || file.Length == 0)
            return BadRequest(ApiResponse<object>.Fail("Please upload a screenshot image."));

        try
        {
            await using var ms = new MemoryStream();
            await file.CopyToAsync(ms, cancellationToken);
            var result = await designImportService.ImportFromScreenshotAsync(
                ms.ToArray(),
                file.ContentType,
                hint,
                cancellationToken);
            return Ok(ApiResponse<ImportDesignFromScreenshotResponse>.Ok(result, result.Summary));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}
