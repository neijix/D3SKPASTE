using System.Text.Json.Serialization;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Web.Endpoints;

namespace D3skPaste.Web;

/// <summary>
/// Source-generated JSON for every type of the page API: camelCase, enums as strings, nulls written, and a
/// missing constructor parameter without a default refused. Add a type here when the contract gets one.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.Strict,
    UseStringEnumConverter = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ApiProblem))]
[JsonSerializable(typeof(SessionExchangeRequest))]
[JsonSerializable(typeof(SessionExchangeResponse))]
[JsonSerializable(typeof(SessionStatus))]
[JsonSerializable(typeof(ServersState))]
[JsonSerializable(typeof(JiraServer))]
[JsonSerializable(typeof(ServerInput))]
[JsonSerializable(typeof(ServerTestResult))]
[JsonSerializable(typeof(FormatsState))]
[JsonSerializable(typeof(FormatSet))]
[JsonSerializable(typeof(FormatKind))]
[JsonSerializable(typeof(FormatSampleRequest))]
[JsonSerializable(typeof(IReadOnlyList<FieldDefinition>))]
[JsonSerializable(typeof(RenderedResult))]
[JsonSerializable(typeof(PreviewRequest))]
[JsonSerializable(typeof(PreviewItem))]
[JsonSerializable(typeof(KeptPreviewRender))]
[JsonSerializable(typeof(CopyResult))]
[JsonSerializable(typeof(AppInfo))]
[JsonSerializable(typeof(AutostartRequest))]
[JsonSerializable(typeof(ExtensionInstall))]
[JsonSerializable(typeof(UpdateState))]
public sealed partial class JsonContext : JsonSerializerContext;
