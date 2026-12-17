using CollegeWebsitePlatform.Api.CustomPageEditor.Controllers;
using CollegeWebsitePlatform.Api.Middleware;
using CollegeWebsitePlatform.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CollegeWebsitePlatform.Tests.Unit.CustomPageEditor;

public class CustomPageTenantIsolationTests
{
    [Fact]
    public void AdminController_RequiresAuthorizeTenantFilterAndPagesFeature()
    {
        var type = typeof(CustomPageEditorAdminController);

        type.GetCustomAttributes(typeof(AuthorizeAttribute), true).Should().NotBeEmpty();
        type.GetCustomAttributes(typeof(ServiceFilterAttribute), true)
            .Cast<ServiceFilterAttribute>()
            .Should().Contain(a => a.ServiceType == typeof(TenantAuthorizationFilter));

        var featureAttrs = type.GetCustomAttributes(typeof(FeatureCheckAttribute), true);
        featureAttrs.Should().NotBeEmpty();
    }

    [Fact]
    public void AdminController_EnforcesPermissionsOnPublishAndDelete()
    {
        var publishMethod = typeof(CustomPageEditorAdminController).GetMethod(nameof(CustomPageEditorAdminController.PublishPage));
        var deleteMethod = typeof(CustomPageEditorAdminController).GetMethod(nameof(CustomPageEditorAdminController.DeletePage));
        var saveDraftMethod = typeof(CustomPageEditorAdminController).GetMethod(nameof(CustomPageEditorAdminController.SaveDraft));

        publishMethod.Should().NotBeNull();
        deleteMethod.Should().NotBeNull();
        saveDraftMethod.Should().NotBeNull();

        publishMethod!.GetCustomAttributes(typeof(PermissionAttribute), true).Should().NotBeEmpty();
        deleteMethod!.GetCustomAttributes(typeof(PermissionAttribute), true).Should().NotBeEmpty();
        saveDraftMethod!.GetCustomAttributes(typeof(PermissionAttribute), true).Should().NotBeEmpty();

        PermissionCodes.CollegeAdminDefaults.Should().Contain(PermissionCodes.PageView);
        PermissionCodes.CollegeAdminDefaults.Should().Contain(PermissionCodes.PageManage);
        PermissionCodes.CollegeAdminDefaults.Should().Contain(PermissionCodes.PagePublish);
    }

    [Fact]
    public void SiteController_AllowsAnonymousTenantResolvedAccess()
    {
        var type = typeof(CustomPageSiteController);
        type.GetCustomAttributes(typeof(AllowAnonymousAttribute), true).Should().NotBeEmpty();
        type.GetCustomAttributes(typeof(AuthorizeAttribute), true).Should().BeEmpty();
    }
}
