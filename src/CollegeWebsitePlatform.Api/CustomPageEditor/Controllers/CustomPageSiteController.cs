using CollegeWebsitePlatform.Application.Common.Models;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CollegeWebsitePlatform.Api.CustomPageEditor.Controllers;

[ApiController]
[Route("api/v1/site/custom-page-editor")]
[AllowAnonymous]
public class CustomPageSiteController : ControllerBase
{
    private readonly ICustomPageSiteService _siteService;

    public CustomPageSiteController(ICustomPageSiteService siteService)
        => _siteService = siteService;

    [HttpGet("pages/{slug}")]
    [ProducesResponseType(typeof(ApiResponse<PublicCustomPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublicPage(
        [FromRoute] string slug,
        [FromQuery] bool preview = false,
        [FromQuery] string? preview_token = null)
    {
        var isAuthorizedAdminPreview = false;
        if (preview && User.Identity?.IsAuthenticated == true)
        {
            var perms = User.FindAll("permissions")
                .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            isAuthorizedAdminPreview = perms.Contains(PermissionCodes.PageView)
                || perms.Contains(PermissionCodes.PageManage)
                || perms.Contains(PermissionCodes.PagePublish)
                || User.IsInRole(UserRole.SuperAdmin)
                || User.IsInRole(UserRole.CollegeAdmin)
                || User.IsInRole("COLLEGEADMIN");
        }

        var page = await _siteService.GetPublicPageBySlugAsync(
            slug,
            includeDraft: isAuthorizedAdminPreview,
            previewToken: preview_token);

        if (page == null)
            return NotFound(ApiResponse<object>.Fail($"Custom page '{slug}' not found or is not published."));

        return Ok(ApiResponse<PublicCustomPageDto>.Ok(page));
    }

    [HttpPost("pages/{slug}/unlock")]
    [ProducesResponseType(typeof(ApiResponse<PublicCustomPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnlockProtectedPage(
        [FromRoute] string slug,
        [FromBody] UnlockCustomPageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Password))
            return Unauthorized(ApiResponse<object>.Fail("Password is required."));

        var unlocked = await _siteService.UnlockPublicPageAsync(slug, request.Password);
        if (unlocked == null)
            return Unauthorized(ApiResponse<object>.Fail("Incorrect page password or page unavailable."));

        return Ok(ApiResponse<PublicCustomPageDto>.Ok(unlocked));
    }

    [HttpGet("pages-nav")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<CustomPageNavItemDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublishedNavList()
    {
        var list = await _siteService.GetPublishedNavListAsync();
        return Ok(ApiResponse<IEnumerable<CustomPageNavItemDto>>.Ok(list));
    }

    [HttpGet("styles")]
    [ProducesResponseType(typeof(ApiResponse<CustomPageStylesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicGlobalStyles()
    {
        var styles = await _siteService.GetPublicGlobalStylesAsync();
        return Ok(ApiResponse<CustomPageStylesDto>.Ok(styles));
    }
}
