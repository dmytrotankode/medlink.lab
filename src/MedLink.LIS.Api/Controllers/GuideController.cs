using Core.Security;
using MedLink.Guide;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MedLink.LIS.Api.Controllers;

[ApiController]
[Route("api/v1/guide")]
[Produces("application/json")]
[GuideErrors]
public sealed class GuideController : ControllerBase
{
    private readonly GuideService _guide;
    private readonly GuideOptions _options;
    private readonly IGuideUserResolver _users;
    private readonly PresentationCatalog _presentations;

    public GuideController(GuideService guide, GuideOptions options, IGuideUserResolver users, IWebHostEnvironment env)
    {
        _guide = guide;
        _options = options;
        _users = users;
        var dir = Path.IsPathRooted(options.PresentationsPath) ? options.PresentationsPath : Path.Combine(env.ContentRootPath, options.PresentationsPath);
        _presentations = new PresentationCatalog(dir);
    }

    private Task<GuideUser> U() => _users.ResolveAsync(HttpContext);

    private static JsonResult J(object? value, int status = 200) => new(value, GuideJson.Options) { StatusCode = status };

    private async Task<T> Body<T>() where T : new()
    {
        try
        {
            return await Request.ReadFromJsonAsync<T>(GuideJson.Options) ?? throw new GuideException(400, "Порожнє тіло запиту");
        }
        catch (System.Text.Json.JsonException ex)
        {
            throw new GuideException(400, "Некоректний JSON: " + ex.Message);
        }
    }

    [HttpGet("apps/{appCode}/catalog")]
    [OperationRight(nameof(ApplicationOperations.GuideRead))]
    public async Task<IActionResult> Catalog(string appCode, [FromQuery] string? role, [FromQuery] string? route) => J(await _guide.CatalogAsync(appCode, role, route, await U()));

    [HttpGet("scenarios/{id}/play")]
    [OperationRight(nameof(ApplicationOperations.GuideRead))]
    public async Task<IActionResult> Play(string id) => J(await _guide.PlayAsync(id, await U()));

    [HttpGet("media/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideRead))]
    public async Task<IActionResult> Media(string id)
    {
        var m = await _guide.GetMediaAsync(id);
        var mime = (m.Mime ?? "").ToLowerInvariant();
        var safe = mime.StartsWith("image/") && !mime.Contains("svg") || mime.StartsWith("audio/") || mime.StartsWith("video/");
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'";
        return safe ? File(m.Content, mime) : File(m.Content, "application/octet-stream", m.FileName ?? "file");
    }

    [HttpGet("presentations")]
    [OperationRight(nameof(ApplicationOperations.GuideRead))]
    public IActionResult Presentations() => J(_presentations.List(_options.RoutePrefix));

    [HttpGet("presentations/{code}/{kind}")]
    [OperationRight(nameof(ApplicationOperations.GuideRead))]
    public IActionResult PresentationFile(string code, string kind)
    {
        var f = _presentations.Resolve(code, kind);
        if (f == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "private, max-age=3600";
        return PhysicalFile(f.Value.Path, f.Value.Mime, enableRangeProcessing: true);
    }

    [HttpPost("progress")]
    [OperationRight(nameof(ApplicationOperations.GuideProgressSave))]
    public async Task<IActionResult> SaveProgress() => J(await _guide.SaveProgressAsync(await Body<ProgressDto>(), await U()));

    [HttpGet("progress/me")]
    [OperationRight(nameof(ApplicationOperations.GuideRead))]
    public async Task<IActionResult> MyProgress() => J(await _guide.MyProgressAsync(await U()));

    [HttpPost("anchor-reports")]
    [OperationRight(nameof(ApplicationOperations.GuideAnchorReport))]
    public async Task<IActionResult> ReportAnchor() => J(await _guide.ReportAnchorAsync(await Body<AnchorReportDto>(), await U()));

    [HttpPost("apps")]
    [OperationRight(nameof(ApplicationOperations.GuideAppSave))]
    public async Task<IActionResult> UpsertApp() => J(await _guide.UpsertAppAsync(await Body<AppDto>(), await U()));

    [HttpGet("apps/{appCode}/tree")]
    [OperationRight(nameof(ApplicationOperations.GuideEditorRead))]
    public async Task<IActionResult> Tree(string appCode) => J(await _guide.TreeAsync(appCode, await U()));

    [HttpPost("folders")]
    [OperationRight(nameof(ApplicationOperations.GuideFolderCreate))]
    public async Task<IActionResult> CreateFolder() => J(await _guide.CreateFolderAsync(await Body<FolderDto>(), await U()), 201);

    [HttpPut("folders/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideFolderUpdate))]
    public async Task<IActionResult> UpdateFolder(string id) => J(await _guide.UpdateFolderAsync(id, await Body<FolderDto>(), await U()));

    [HttpDelete("folders/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideFolderDelete))]
    public async Task<IActionResult> DeleteFolder(string id, [FromQuery] bool? cascade)
    {
        await _guide.DeleteFolderAsync(id, cascade == true, await U());
        return NoContent();
    }

    [HttpPost("folders/{id}/move")]
    [OperationRight(nameof(ApplicationOperations.GuideFolderMove))]
    public async Task<IActionResult> MoveFolder(string id) => J(await _guide.MoveFolderAsync(id, await Body<MoveFolderDto>(), await U()));

    [HttpPost("scenarios")]
    [OperationRight(nameof(ApplicationOperations.GuideScenarioCreate))]
    public async Task<IActionResult> CreateScenario() => J(await _guide.CreateScenarioAsync(await Body<ScenarioDto>(), await U()), 201);

    [HttpGet("scenarios/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideEditorRead))]
    public async Task<IActionResult> GetScenario(string id) => J(await _guide.GetScenarioAsync(id, await U()));

    [HttpPut("scenarios/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideScenarioUpdate))]
    public async Task<IActionResult> UpdateScenario(string id) => J(await _guide.UpdateScenarioAsync(id, await Body<ScenarioDto>(), await U()));

    [HttpDelete("scenarios/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideScenarioDelete))]
    public async Task<IActionResult> DeleteScenario(string id)
    {
        await _guide.DeleteScenarioAsync(id, await U());
        return NoContent();
    }

    [HttpPost("scenarios/{id}/duplicate")]
    [OperationRight(nameof(ApplicationOperations.GuideScenarioDuplicate))]
    public async Task<IActionResult> DuplicateScenario(string id) => J(await _guide.DuplicateScenarioAsync(id, await U()), 201);

    [HttpPut("scenarios/{id}/steps")]
    [OperationRight(nameof(ApplicationOperations.GuideStepsReplace))]
    public async Task<IActionResult> ReplaceSteps(string id) => J(await _guide.ReplaceStepsAsync(id, await Body<List<StepDto>>(), await U()));

    [HttpPut("scenarios/{id}/variables")]
    [OperationRight(nameof(ApplicationOperations.GuideVariablesReplace))]
    public async Task<IActionResult> ReplaceVariables(string id) => J(await _guide.ReplaceVariablesAsync(id, await Body<List<VariableDto>>(), await U()));

    [HttpPost("scenarios/{id}/publish")]
    [OperationRight(nameof(ApplicationOperations.GuideScenarioPublish))]
    public async Task<IActionResult> Publish(string id)
    {
        var body = Request.ContentLength is > 0 ? await Body<PublishDto>() : new PublishDto();
        return J(await _guide.PublishAsync(id, body.Note, await U()));
    }

    [HttpPost("scenarios/{id}/unpublish")]
    [OperationRight(nameof(ApplicationOperations.GuideScenarioUnpublish))]
    public async Task<IActionResult> Unpublish(string id) => J(await _guide.UnpublishAsync(id, await U()));

    [HttpGet("scenarios/{id}/export")]
    [OperationRight(nameof(ApplicationOperations.GuideEditorRead))]
    public async Task<IActionResult> Export(string id) => J(await _guide.ExportAsync(id, await U()));

    [HttpPost("apps/{appCode}/import")]
    [OperationRight(nameof(ApplicationOperations.GuideImport))]
    public async Task<IActionResult> Import(string appCode) => J(await _guide.ImportAsync(appCode, await Body<GuideBundle>(), await U()));

    [HttpGet("apps/{appCode}/sets")]
    [OperationRight(nameof(ApplicationOperations.GuideEditorRead))]
    public async Task<IActionResult> ListSets(string appCode) => J(await _guide.ListSetsAsync(appCode, await U()));

    [HttpPost("sets")]
    [OperationRight(nameof(ApplicationOperations.GuideSetCreate))]
    public async Task<IActionResult> CreateSet() => J(await _guide.CreateSetAsync(await Body<SetDto>(), await U()), 201);

    [HttpPut("sets/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideSetUpdate))]
    public async Task<IActionResult> UpdateSet(string id) => J(await _guide.UpdateSetAsync(id, await Body<SetDto>(), await U()));

    [HttpDelete("sets/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideSetDelete))]
    public async Task<IActionResult> DeleteSet(string id)
    {
        await _guide.DeleteSetAsync(id, await U());
        return NoContent();
    }

    [HttpPut("sets/{id}/items")]
    [OperationRight(nameof(ApplicationOperations.GuideSetItemsReplace))]
    public async Task<IActionResult> ReplaceSetItems(string id) => J(await _guide.ReplaceSetItemsAsync(id, await Body<List<SetItemDto>>(), await U()));

    [HttpGet("apps/{appCode}/anchors")]
    [OperationRight(nameof(ApplicationOperations.GuideEditorRead))]
    public async Task<IActionResult> ListAnchors(string appCode) => J(await _guide.ListAnchorsAsync(appCode, await U()));

    [HttpPut("anchors/{id}")]
    [OperationRight(nameof(ApplicationOperations.GuideAnchorUpdate))]
    public async Task<IActionResult> UpdateAnchor(string id) => J(await _guide.UpdateAnchorAsync(id, await Body<AnchorDto>(), await U()));

    [HttpGet("apps/{appCode}/anchors/health")]
    [OperationRight(nameof(ApplicationOperations.GuideEditorRead))]
    public async Task<IActionResult> AnchorHealth(string appCode) => J(await _guide.AnchorHealthAsync(appCode, await U()));

    [HttpPost("anchor-reports/{id}/accept")]
    [OperationRight(nameof(ApplicationOperations.GuideAnchorReportAccept))]
    public async Task<IActionResult> AcceptReport(string id) => J(await _guide.AcceptReportAsync(id, await U()));

    [HttpPost("media")]
    [OperationRight(nameof(ApplicationOperations.GuideMediaUpload))]
    public async Task<IActionResult> UploadMedia() => J(await _guide.UploadMediaAsync(await Body<MediaUploadDto>(), await U(), _options.MaxMediaBytes), 201);
}

public sealed class GuideErrorsAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.RouteData.Values.TryGetValue("id", out var v) && v is string id && !Guid.TryParse(id, out _))
            throw new LisException(400, "Помилка валідації", $"Некоректний ідентифікатор «{(id.Length > 40 ? id[..40] : id)}»: очікується GUID");
        var executed = await next();
        if (executed.Exception == null || executed.ExceptionHandled) return;
        if (executed.Exception is GuideException g)
        {
            executed.ExceptionHandled = true;
            throw new LisException(g.Status, g.Status switch { 400 => "Помилка валідації", 403 => "Заборонено", 404 => "Не знайдено", 409 => "Конфлікт", _ => "Помилка" }, g.Message);
        }
        if (executed.Exception is FormatException f && f.Message.Contains("Guid", StringComparison.OrdinalIgnoreCase))
        {
            executed.ExceptionHandled = true;
            throw new LisException(400, "Помилка валідації", "Некоректний ідентифікатор: очікується GUID");
        }
    }
}
