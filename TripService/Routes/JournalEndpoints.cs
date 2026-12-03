using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using TripService.Data;

namespace TripService.Routes;

public static class JournalEndpoints
{
    private const int FileLimit = 5 * 1024 * 1024;
    private const int RequestLimit = 6 * 1024 * 1024;

    public static void MapTripJournal(this RouteGroupBuilder trips)
    {
        var documents = trips.MapGroup("/{tripId:int}/documents");
        documents.MapGet("", Documents);
        documents.MapPost("", UploadDocument);
        documents.MapGet("/{id:int}/download", DownloadDocument);
        documents.MapDelete("/{id:int}", DeleteDocument);

        var impressions = trips.MapGroup("/{tripId:int}/impressions");
        impressions.MapGet("", Impressions);
        impressions.MapPost("", AddImpression);
        impressions.MapPut("/{id:int}", EditImpression);
        impressions.MapGet("/{id:int}/photo", DownloadPhoto);
        impressions.MapDelete("/{id:int}", DeleteImpression);
    }

    private static async Task<IResult> Documents(int tripId, ClaimsPrincipal user, TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        var items = await db.Documents.AsNoTracking().Where(item => item.TripId == tripId)
            .OrderByDescending(item => item.Id)
            .Select(item => new DocumentView(item.Id, item.Title, item.DocumentType, item.FileName, Utc(item.CreatedUtc)))
            .ToListAsync(ct);
        return Results.Ok(items);
    }

    private static async Task<IResult> UploadDocument(int tripId, HttpRequest request, ClaimsPrincipal user,
        TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        var (form, error) = await ReadForm(request, ct);
        if (form is null) return error!;
        var title = form["title"].ToString().Trim();
        var type = form["documentType"].ToString().Trim();
        var file = form.Files.GetFile("file");
        if (title.Length is < 1 or > 200 || type.Length is < 1 or > 80 || file is null)
            return Invalid("Укажите название, тип документа и файл.");
        if (CheckFile(file) is { } invalid) return invalid;

        var document = new TripDocument
        {
            TripId = tripId, Title = title, DocumentType = type, FileName = SafeName(file.FileName),
            Content = await ReadFile(file, ct), CreatedUtc = DateTime.UtcNow
        };
        db.Documents.Add(document);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/trips/{tripId}/documents/{document.Id}/download",
            new DocumentView(document.Id, document.Title, document.DocumentType, document.FileName, document.CreatedUtc));
    }

    private static async Task<IResult> DownloadDocument(int tripId, int id, ClaimsPrincipal user,
        HttpContext context, TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        var file = await db.Documents.AsNoTracking().Where(item => item.TripId == tripId && item.Id == id)
            .Select(item => new { item.Content, item.FileName }).SingleOrDefaultAsync(ct);
        return file is null ? Results.NotFound() : Attachment(context, file.Content, file.FileName);
    }

    private static async Task<IResult> DeleteDocument(int tripId, int id, ClaimsPrincipal user, TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        int deleted = await db.Documents.Where(item => item.TripId == tripId && item.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> Impressions(int tripId, ClaimsPrincipal user, TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        var items = await db.Impressions.AsNoTracking().Where(item => item.TripId == tripId)
            .OrderByDescending(item => item.Id)
            .Select(item => new ImpressionView(item.Id, item.Comment, item.PhotoFileName, Utc(item.CreatedUtc)))
            .ToListAsync(ct);
        return Results.Ok(items);
    }

    private static async Task<IResult> AddImpression(int tripId, HttpRequest request, ClaimsPrincipal user,
        TripDbContext db, CancellationToken ct)
    {
        var trip = await FindTrip(tripId, user, db, ct);
        if (trip is null) return Results.NotFound();
        if (DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)) <= trip.EndDate)
            return Results.Conflict("Впечатление можно добавить после окончания поездки.");
        var (form, error) = await ReadForm(request, ct);
        if (form is null) return error!;
        var comment = form["comment"].ToString().Trim();
        var file = form.Files.GetFile("photo");
        if (comment.Length > 4000 || (comment.Length == 0 && file is null))
            return Invalid("Добавьте заметку до 4000 символов, фотографию или и то и другое.");
        byte[]? photo = null;
        if (file is not null)
        {
            if (CheckFile(file) is { } invalid) return invalid;
            photo = await ReadFile(file, ct);
            if (!IsSupportedPhoto(photo))
                return Invalid("Фотография должна быть в формате JPEG или PNG.");
        }

        var impression = new TripImpression
        {
            TripId = tripId, Comment = comment, PhotoFileName = file is null ? null : SafeName(file.FileName),
            Photo = photo, CreatedUtc = DateTime.UtcNow
        };
        db.Impressions.Add(impression);
        await db.SaveChangesAsync(ct);
        return Results.Json(new ImpressionView(impression.Id, impression.Comment, impression.PhotoFileName,
            impression.CreatedUtc), statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> EditImpression(int tripId, int id, ImpressionInput input,
        ClaimsPrincipal user, TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        var impression = await db.Impressions.AsNoTracking().Where(item => item.TripId == tripId && item.Id == id)
            .Select(item => new { item.PhotoFileName }).SingleOrDefaultAsync(ct);
        if (impression is null) return Results.NotFound();

        var comment = input.Comment?.Trim() ?? "";
        if (comment.Length > 4000 || (comment.Length == 0 && impression.PhotoFileName is null))
            return Invalid("Заметка без фотографии должна содержать от 1 до 4000 символов.");
        int updated = await db.Impressions.Where(item => item.TripId == tripId && item.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Comment, comment), ct);
        return updated == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> DownloadPhoto(int tripId, int id, ClaimsPrincipal user,
        HttpContext context, TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        var file = await db.Impressions.AsNoTracking().Where(item => item.TripId == tripId && item.Id == id)
            .Select(item => new { item.Photo, item.PhotoFileName }).SingleOrDefaultAsync(ct);
        return file is { Photo: { } bytes, PhotoFileName: { } name }
            ? Attachment(context, bytes, name)
            : Results.NotFound();
    }

    private static async Task<IResult> DeleteImpression(int tripId, int id, ClaimsPrincipal user, TripDbContext db, CancellationToken ct)
    {
        if (await FindTrip(tripId, user, db, ct) is null) return Results.NotFound();
        int deleted = await db.Impressions.Where(item => item.TripId == tripId && item.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static Task<Trip?> FindTrip(int tripId, ClaimsPrincipal user, TripDbContext db, CancellationToken ct) =>
        TripEndpoints.OwnedTrips(user, db).SingleOrDefaultAsync(trip => trip.Id == tripId, ct);

    private static async Task<(IFormCollection? Form, IResult? Error)> ReadForm(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasFormContentType || request.ContentType?.StartsWith("multipart/form-data;", StringComparison.OrdinalIgnoreCase) != true)
            return (null, Results.StatusCode(StatusCodes.Status415UnsupportedMediaType));
        if (request.ContentLength > RequestLimit) return (null, TooLarge());
        var size = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (size is { IsReadOnly: false }) size.MaxRequestBodySize = RequestLimit;
        try { return (await request.ReadFormAsync(ct), null); }
        catch (BadHttpRequestException error) { return (null, Results.StatusCode(error.StatusCode)); }
        catch (InvalidDataException) { return (null, Invalid("Не удалось прочитать форму загрузки.")); }
    }

    private static IResult? CheckFile(IFormFile file)
    {
        if (file.Length > FileLimit) return TooLarge();
        var name = SafeName(file.FileName);
        return file.Length == 0 || name.Length is < 1 or > 255 || name.Any(char.IsControl)
            ? Invalid("Укажите непустой файл с допустимым именем.")
            : null;
    }

    private static string SafeName(string name) => Path.GetFileName(name.Replace('\\', '/')).Trim();

    private static async Task<byte[]> ReadFile(IFormFile file, CancellationToken ct)
    {
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    private static bool IsSupportedPhoto(ReadOnlySpan<byte> file) =>
        file.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) || file.StartsWith(new byte[] { 255, 216, 255 });

    private static IResult Attachment(HttpContext context, byte[] bytes, string name)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(bytes, "application/octet-stream", name);
    }

    private static DateTime Utc(DateTime date) => DateTime.SpecifyKind(date, DateTimeKind.Utc);
    private static IResult Invalid(string detail) => Results.Problem(statusCode: 400, detail: detail);
    private static IResult TooLarge() => Results.Problem(statusCode: 413, detail: "Размер файла ограничен 5 МБ.");

    private sealed record DocumentView(int Id, string Title, string DocumentType, string FileName, DateTime CreatedUtc);
    private sealed record ImpressionView(int Id, string Comment, string? PhotoFileName, DateTime CreatedUtc);
    private sealed record ImpressionInput(string? Comment);
}
