using Microsoft.AspNetCore.Mvc;

namespace Money.Api.Controllers;

[ApiController]
[FileDropKey]
[Route("file-drop")]
public class FileDropController(IConfiguration configuration, IWebHostEnvironment environment) : ControllerBase
{
    private const int MaxFileSize = 25 * 1024 * 1024;

    private string Root => Path.GetFullPath(
        string.IsNullOrWhiteSpace(configuration["FileDrop:Path"])
            ? ".file-drop"
            : configuration["FileDrop:Path"]!,
        environment.ContentRootPath);

    [HttpPost]
    [RequestSizeLimit(MaxFileSize + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSize)]
    public async Task<ActionResult<StoredFile>> Upload(IFormFile file, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(file.FileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.Any(char.IsControl))
        {
            return BadRequest("Некорректное имя файла.");
        }

        if (file.Length > MaxFileSize)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var id = Guid.NewGuid();
        var staging = Path.Combine(Root, $"upload-{id:N}");
        Directory.CreateDirectory(staging);

        try
        {
            await using (var stream = System.IO.File.Create(Path.Combine(staging, "data")))
            {
                await file.CopyToAsync(stream, cancellationToken);
            }

            await System.IO.File.WriteAllTextAsync(Path.Combine(staging, "name"), name, cancellationToken);
            Directory.Move(staging, FileDirectory(id));
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }

        var result = Describe(id, name, file.Length);
        return Created(result.Url, result);
    }

    [HttpGet]
    public IReadOnlyList<StoredFile> List()
    {
        var files = new List<StoredFile>();
        foreach (var id in FileIds())
        {
            try
            {
                var directory = FileDirectory(id);
                var name = System.IO.File.ReadAllText(Path.Combine(directory, "name"));
                files.Add(Describe(id, name, new FileInfo(Path.Combine(directory, "data")).Length));
            }
            catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // The file was deleted during enumeration.
            }
        }

        return files;
    }

    [HttpGet("{id:guid}", Name = "DownloadFileDrop")]
    public IActionResult Download(Guid id)
    {
        try
        {
            var directory = FileDirectory(id);
            var name = System.IO.File.ReadAllText(Path.Combine(directory, "name"));
            var stream = System.IO.File.Open(Path.Combine(directory, "data"), FileMode.Open,
                FileAccess.Read, FileShare.Read | FileShare.Delete);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(stream, "application/octet-stream", name);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpDelete("{id:guid}")]
    public IActionResult Delete(Guid id) => Remove(id) ? NoContent() : NotFound();

    [HttpDelete]
    public IActionResult DeleteAll()
    {
        foreach (var id in FileIds())
        {
            Remove(id);
        }

        return NoContent();
    }

    private bool Remove(Guid id)
    {
        var removed = Path.Combine(Root, $"delete-{Guid.NewGuid():N}");
        try
        {
            Directory.Move(FileDirectory(id), removed);
        }
        catch (IOException) when (!Directory.Exists(FileDirectory(id)))
        {
            return false;
        }

        Directory.Delete(removed, recursive: true);
        return true;
    }

    private List<Guid> FileIds()
    {
        if (!Directory.Exists(Root))
        {
            return [];
        }

        return Directory.EnumerateDirectories(Root)
            .Select(path => Path.GetFileName(path))
            .Where(name => Guid.TryParseExact(name, "N", out _))
            .Select(name => Guid.ParseExact(name, "N"))
            .ToList();
    }

    private string FileDirectory(Guid id) => Path.Combine(Root, id.ToString("N"));

    private StoredFile Describe(Guid id, string name, long size) =>
        new(id, name, size, Url.RouteUrl("DownloadFileDrop", new { id })!);

    public sealed record StoredFile(Guid Id, string Name, long Size, string Url);
}
