using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Repositories;
using CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor;

public static class CustomPageEditorServiceCollectionExtensions
{
    /// <summary>
    /// Registers all repositories and services belonging to the independent CustomPageEditor module.
    /// </summary>
    public static IServiceCollection AddCustomPageEditorModule(this IServiceCollection services)
    {
        services.AddScoped<ICustomPageRepository, CustomPageRepository>();
        services.AddScoped<ICustomPageRevisionRepository, CustomPageRevisionRepository>();
        services.AddScoped<ICustomPageTemplateRepository, CustomPageTemplateRepository>();
        services.AddScoped<ICustomPagePatternRepository, CustomPagePatternRepository>();
        services.AddScoped<ICustomPageStylesRepository, CustomPageStylesRepository>();
        services.AddScoped<ICustomPagePreviewRepository, CustomPagePreviewRepository>();
        services.AddScoped<ILegacySlugLookupRepository, LegacySlugLookupRepository>();

        services.AddSingleton<IHtmlSanitizerService, HtmlSanitizerService>();
        services.AddScoped<ICustomPageEditorService, CustomPageEditorService>();
        services.AddScoped<ICustomPageSiteService, CustomPageSiteService>();
        services.AddScoped<IDesignImportService>(sp =>
            new DesignImportService(
                sp.GetRequiredService<IConfiguration>(),
                sp.GetRequiredService<IHtmlSanitizerService>()));

        return services;
    }
}
