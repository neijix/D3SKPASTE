using D3skPaste.Core.Seams;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Hosting;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace D3skPaste.Web;

/// <summary>A part of the web host that adds middleware and routes; <see cref="WebModule"/> runs them in order.</summary>
public interface IWebPart
{
    void UseMiddleware(IApplicationBuilder app);

    void MapEndpoints(IEndpointRouteBuilder routes);
}

/// <summary>
/// The web part, composed once here: a host calls <see cref="AddServices"/>, registers the module with its
/// container, then <see cref="Configure"/>. A row that owns a stub file replaces it and never edits this list.
/// </summary>
public sealed class WebModule : IModule
{
    /// <summary>Middleware order: hosting (error handler) first, then the session gate, then the endpoints.</summary>
    public static readonly IReadOnlyList<IWebPart> Parts = [new HostingModule(), new SessionModule()];

    public string Name => "Web";

    /// <summary>Framework services: JSON, OpenAPI (no server URL), and nothing else.</summary>
    public static void AddServices(IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, JsonContext.Default);
            options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
            options.SerializerOptions.RespectRequiredConstructorParameters = true;
            options.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict;
        });

        services.AddOpenApi(options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo { Title = "D3SKPASTE page API", Version = "1" };
                // The generator fills the servers from the request it runs in: a host, a port. The contract has none.
                document.Servers = null;
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes["tabSecret"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Header,
                    Name = ApiHeaders.TabSecret,
                    Description = "Per-tab secret from the session exchange; the session cookie must come with it.",
                };
                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, context, _) =>
            {
                var isExchange = context.Description.HttpMethod == "POST"
                    && context.Description.RelativePath?.TrimEnd('/') == "api/session";
                if (!isExchange && context.Document is { } document)
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference("tabSecret", document)] = [],
                    });
                }

                return Task.CompletedTask;
            });
        });
    }

    public void Register(IModuleServices services)
    {
        foreach (var part in Parts.OfType<IModule>())
        {
            part.Register(services);
        }
    }

    /// <summary>Adds the middleware and every route. The OpenAPI document is not served: it is read in-process.</summary>
    public static void Configure(IApplicationBuilder app)
    {
        foreach (var part in Parts)
        {
            part.UseMiddleware(app);
        }

        app.UseRouting();
        app.UseEndpoints(routes =>
        {
            foreach (var part in Parts)
            {
                part.MapEndpoints(routes);
            }

            routes.MapServersEndpoints();
            routes.MapFormatsEndpoints();
            routes.MapPreviewEndpoints();
            routes.MapAppEndpoints();
        });
    }
}
