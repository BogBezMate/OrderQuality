using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderQuality.Models;
using OrderQuality.Services;
using OrderQuality.ViewModels;

namespace OrderQuality.Controllers;

public class HomeController : Controller
{
    private readonly OrderQualityContext database;
    private readonly ImportService importer;
    private readonly IWebHostEnvironment environment;

    public HomeController(OrderQualityContext database, ImportService importer, IWebHostEnvironment environment)
    {
        this.database = database;
        this.importer = importer;
        this.environment = environment;
    }

    private List<Upload> FilesList()
    {
        return database.Uploads.AsNoTracking().OrderByDescending(f => f.Id).ToList();
    }

    private Report? ReadReport(int id, string orderStatus = "")
    {
        var upload = database.Uploads.AsNoTracking().FirstOrDefault(f => f.Id == id);
        if (upload == null)
        {
            return null;
        }

        var query = database.Messages.AsNoTracking().Where(m => m.UploadId == id);
        if (orderStatus.Length > 0)
        {
            string code = orderStatus == "none" ? "" : orderStatus;
            var legacyIds = ReadLegacyStatuses(id).Where(entry => entry.Value == code)
                .Select(entry => entry.Key).ToList();
            query = query.Where(m => legacyIds.Contains(m.Id)
                || m.Results.Any(r => r.Rule == OrderChecks.Status && r.Value == code));
        }

        upload.Messages = query.Select(m => new OrderMessage
        {
            Id = m.Id,
            UploadId = m.UploadId,
            Position = m.Position,
            OrderId = m.OrderId,
            Number = m.Number,
            SentUtc = m.SentUtc,
            Results = m.Results.Select(r => new RuleResult
            {
                Rule = r.Rule,
                Field = r.Field,
                Outcome = r.Outcome,
                Value = r.Rule == OrderChecks.Status ? r.Value : "",
                Explanation = r.Outcome != Outcome.Passed ? r.Explanation : ""
            }).ToList()
        }).AsSplitQuery().ToList();
        return new Report(upload);
    }

    private List<string> ReadStatuses(params int[] ids)
    {
        var codes = database.RuleResults.AsNoTracking()
            .Where(r => r.Rule == OrderChecks.Status && r.Value != "" && ids.Contains(r.OrderMessage.UploadId))
            .Select(r => r.Value)
            .Distinct().ToHashSet();
        foreach (int id in ids)
        {
            codes.UnionWith(ReadLegacyStatuses(id).Values.Where(code => code.Length > 0));
        }
        return codes.OrderBy(code => code).ToList();
    }

    private Dictionary<int, string> ReadLegacyStatuses(int id)
    {
        var statuses = new Dictionary<int, string>();
        var messages = database.Messages.AsNoTracking()
            .Where(m => m.UploadId == id && !m.Results.Any(r => r.Rule == OrderChecks.Status))
            .Select(m => new { m.Id, m.OriginalJson });
        foreach (var message in messages)
        {
            using var json = JsonDocument.Parse(message.OriginalJson);
            statuses.Add(message.Id, OrderChecks.StatusCode(json.RootElement.GetProperty("messageObject")));
        }
        return statuses;
    }

    public IActionResult Index(int? id, string search = "", string rule = "", string status = "", int pageNumber = 1, string orderStatus = "")
    {
        var model = new DashboardViewModel { Files = FilesList() };
        if (model.Files.Count == 0)
        {
            return View(model);
        }

        int uploadId = id ?? model.Files[0].Id;
        model.StatusCodes = ReadStatuses(uploadId);
        model.OrderStatus = orderStatus ?? "";
        model.Summary = ReadReport(uploadId, model.OrderStatus);
        model.Trend = database.Uploads.AsNoTracking()
            .OrderByDescending(f => f.Id)
            .Take(10)
            .Select(f => new TrendPoint
            {
                UploadId = f.Id,
                Total = f.Messages.Count,
                Failed = f.Messages.Count(m => m.Results.Any(r => r.Outcome == Outcome.Failed))
            }).ToList();
        model.Trend.Reverse();
        if (model.Summary == null)
        {
            return NotFound();
        }

        model.Search = search?.Trim() ?? "";
        model.Rule = rule ?? "";
        model.Status = status ?? "";
        var filtered = new List<OrderMessage>();
        foreach (var message in model.Summary.Upload.Messages)
        {
            if (model.Search.Length > 0 && !MatchesOrder(message, model.Search))
            {
                continue;
            }
            var checks = message.Results.AsEnumerable();
            if (model.Rule.Length > 0)
            {
                checks = checks.Where(c => c.Rule == model.Rule);
            }
            if (model.Status.Length > 0 && ReviewOutcome.Get(checks) != model.Status)
            {
                continue;
            }
            if (model.Status.Length == 0 && model.Rule.Length > 0 && !checks.Any())
            {
                continue;
            }
            filtered.Add(message);
        }
        const int pageSize = 20;
        model.Total = filtered.Count;
        model.PageCount = Math.Max(1, (model.Total + pageSize - 1) / pageSize);
        model.Page = Math.Clamp(pageNumber, 1, model.PageCount);
        model.Rows = filtered.OrderBy(m => m.Position)
            .Skip((model.Page - 1) * pageSize).Take(pageSize).ToList();
        return View(model);
    }

    private static bool MatchesOrder(OrderMessage message, string search)
    {
        if (message.OrderId != null && message.OrderId.Contains(search, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return message.Number != null && message.Number.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(ImportService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = ImportService.MaxRequestBytes)]
    public async Task<IActionResult> Import(IFormFile? file, CancellationToken token)
    {
        if (file == null || file.Length == 0 || file.Length > ImportService.MaxBytes)
        {
            TempData["Error"] = "Выберите непустой файл JSON размером до 50 МБ.";
            return RedirectToAction("Index");
        }
        try
        {
            using var stream = file.OpenReadStream();
            int id = await importer.ImportAsync(stream, Path.GetFileName(file.FileName), token);
            return RedirectToAction("Index", new { id });
        }
        catch (JsonException error)
        {
            TempData["Error"] = $"Ошибка формата JSON. Проверьте строку {error.LineNumber + 1}.";
        }
        catch (InvalidDataException error)
        {
            TempData["Error"] = error.Message;
        }
        return RedirectToAction("Index");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Demo(CancellationToken token)
    {
        int id = 0;
        foreach (string file in new[] { "01-before.json", "02-after.json" })
        {
            string path = Path.Combine(environment.WebRootPath, "samples", file);
            using var stream = System.IO.File.OpenRead(path);
            id = await importer.ImportAsync(stream, "Пример · " + file, token);
        }
        return RedirectToAction("Index", new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Recheck(int id, CancellationToken token)
    {
        var message = database.Uploads.AsNoTracking().FirstOrDefault(f => f.Id == id);
        if (message == null)
        {
            return NotFound();
        }
        using var stream = new MemoryStream();
        await stream.WriteAsync("["u8.ToArray(), token);
        bool first = true;
        var documents = database.Messages.AsNoTracking().Where(m => m.UploadId == id)
            .OrderBy(m => m.Position).Select(m => m.OriginalJson);
        await foreach (string json in documents.AsAsyncEnumerable().WithCancellation(token))
        {
            if (!first)
            {
                await stream.WriteAsync(","u8.ToArray(), token);
            }
            first = false;
            await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(json), token);
            if (stream.Length > ImportService.MaxBytes - 1)
            {
                TempData["Error"] = "Сохранённая выгрузка превышает лимит повторной проверки.";
                return RedirectToAction("Index", new { id });
            }
        }
        await stream.WriteAsync("]"u8.ToArray(), token);
        stream.Position = 0;
        try
        {
            int newId = await importer.ImportAsync(stream, message.FileName + " · повторная проверка", token);
            return RedirectToAction("Index", new { id = newId });
        }
        catch (InvalidDataException error)
        {
            TempData["Error"] = error.Message;
        }
        catch (JsonException)
        {
            TempData["Error"] = "Не удалось прочитать сохранённый JSON выгрузки.";
        }
        return RedirectToAction("Index", new { id });
    }

    public IActionResult Details(int id, string rule = "", string search = "",
        string status = "", int pageNumber = 1, string orderStatus = "", bool showAll = false)
    {
        var message = database.Messages.AsNoTracking().Include(m => m.Results).FirstOrDefault(m => m.Id == id);
        if (message == null)
        {
            return NotFound();
        }

        using var document = JsonDocument.Parse(message.OriginalJson);
        var root = document.RootElement;
        var model = new MessageDetailsViewModel
        {
            Message = message,
            Json = JsonSerializer.Serialize(root, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }),
            Rule = rule ?? "",
            Search = search ?? "",
            Status = status ?? "",
            OrderStatus = orderStatus ?? "",
            PageNumber = pageNumber,
            ShowAll = showAll
        };

        model.SelectedRule = RuleGuide.Find(model.Rule);
        if (model.SelectedRule != null && !message.Results.Any(check => check.Rule == model.Rule))
        {
            model.SkippedReason = RuleGuide.SkipReason(model.Rule, root,
                message.Results.Any(check => check.Rule == OrderChecks.Format));
        }

        foreach (var check in message.Results)
        {
            model.Checks.Add(new DisplayedCheck { Result = check, Evidence = CheckEvidence.Describe(check, root) });
        }

        return View(model);
    }

    public IActionResult Rules()
    {
        return View(RuleGuide.All);
    }

    public IActionResult Compare(int? first, int? second, string orderStatus = "", string fieldSearch = "", bool changesOnly = true, bool? showFields = null)
    {
        var model = new ComparisonViewModel { Files = FilesList(), ShowFields = showFields ?? !string.IsNullOrWhiteSpace(fieldSearch) };
        if (model.Files.Count >= 2)
        {
            int secondId = second ?? model.Files.First(f => f.Id != first).Id;
            int firstId = first ?? model.Files.First(f => f.Id != secondId).Id;
            if (firstId == secondId)
            {
                TempData["Error"] = "Выберите две разные выгрузки.";
                return RedirectToAction("Compare");
            }
            model.StatusCodes = ReadStatuses(firstId, secondId);
            model.OrderStatus = orderStatus ?? "";
            model.FieldSearch = fieldSearch?.Trim() ?? "";
            model.ChangesOnly = changesOnly;
            model.First = ReadReport(firstId, model.OrderStatus);
            model.Second = ReadReport(secondId, model.OrderStatus);
            if (model.First == null || model.Second == null)
            {
                return NotFound();
            }
        }
        if (model.ShowFields && model.First != null && model.Second != null
            && model.First.Upload.Messages.Count > 0 && model.Second.Upload.Messages.Count > 0)
        {
            SetFieldComparison(model, model.First, model.Second);
        }
        return View(model);
    }

    private FieldInspector ReadFields(Report report, string? path = null, List<int>? withoutValue = null)
    {
        var inspector = new FieldInspector(path);
        var allowed = report.Upload.Messages.Select(m => m.Id).ToHashSet();
        var messages = database.Messages.AsNoTracking()
            .Where(m => m.UploadId == report.Upload.Id && allowed.Contains(m.Id))
            .OrderBy(m => m.Position).Select(m => new { m.Id, m.OriginalJson });
        foreach (var message in messages)
        {
            using var document = JsonDocument.Parse(message.OriginalJson);
            int before = 0;
            if (path != null && inspector.Fields.TryGetValue(path, out var existing))
            {
                before = existing.Filled;
            }
            inspector.Inspect(document.RootElement, id: message.Id);
            if (path != null && withoutValue != null && withoutValue.Count == 0)
            {
                if (!inspector.Fields.TryGetValue(path, out var after) || before == after.Filled)
                {
                    withoutValue.Add(message.Id);
                    break;
                }
            }
        }
        return inspector;
    }

    private void SetFieldComparison(ComparisonViewModel model, Report first, Report second)
    {
        var oldProfile = ReadFields(first);
        var newProfile = ReadFields(second);
        var oldFields = oldProfile.Fields;
        var newFields = newProfile.Fields;
        int oldTotal = first.Upload.Messages.Count;
        int newTotal = second.Upload.Messages.Count;
        var results = new List<FieldComparison>();
        bool exactMatchExists = oldFields.ContainsKey(model.FieldSearch) || newFields.ContainsKey(model.FieldSearch)
            || OrderCatalog.Fields.ContainsKey(model.FieldSearch);
        var paths = oldFields.Keys.Union(newFields.Keys);
        if (!model.ChangesOnly || model.FieldSearch.Length > 0)
        {
            paths = paths.Union(OrderCatalog.Fields.Keys);
        }
        foreach (string path in paths)
        {
            var oldValue = oldProfile.GetStats(path);
            var newValue = newProfile.GetStats(path);
            double? change = null;
            double? invalidChange = null;
            double? presenceChange = null;
            double? nestedChange = null;
            double score = 0;
            if (oldTotal > 0 && newTotal > 0)
            {
                change = (100.0 * newValue.Filled / newTotal) - (100.0 * oldValue.Filled / oldTotal);
                double presence = (100.0 * newValue.Present / newTotal) - (100.0 * oldValue.Present / oldTotal);
                presenceChange = presence;
                double invalid = 0;
                if (oldValue.FormatChecked > 0 && newValue.FormatChecked > 0)
                {
                    invalid = (100.0 * newValue.InvalidValues / newValue.FormatChecked)
                        - (100.0 * oldValue.InvalidValues / oldValue.FormatChecked);
                }
                invalidChange = oldValue.FormatChecked > 0 && newValue.FormatChecked > 0 ? invalid : null;
                double perEntry = 0;
                if (oldValue.Places > 0 && newValue.Places > 0)
                {
                    perEntry = (100.0 * newValue.Values / newValue.Places) - (100.0 * oldValue.Values / oldValue.Places);
                    nestedChange = perEntry;
                }
                score = Math.Max(Math.Max(Math.Abs(change.Value), Math.Abs(presence)), Math.Max(Math.Abs(invalid), Math.Abs(perEntry)));
            }
            var field = new FieldComparison
            {
                Path = path,
                Expected = OrderCatalog.Fields.GetValueOrDefault(path),
                First = oldValue,
                Second = newValue,
                Change = change,
                FormatChange = invalidChange,
                PresenceChange = presenceChange,
                NestedChange = nestedChange,
                SeenBefore = oldTotal == 0 || oldValue.Present > 0,
                SeenAfter = newTotal == 0 || newValue.Present > 0,
                TypesChanged = oldValue.Types.Count > 0 && newValue.Types.Count > 0 && !oldValue.Types.SetEquals(newValue.Types),
                FirstMissingMessage = oldValue.Present == 0 ? first.Upload.Messages.FirstOrDefault()?.Id ?? 0 : oldValue.FirstEmpty,
                SecondMissingMessage = newValue.Present == 0 ? second.Upload.Messages.FirstOrDefault()?.Id ?? 0 : newValue.FirstEmpty,
                Score = score
            };
            if (model.FieldSearch.Length > 0 && (exactMatchExists
                ? path != model.FieldSearch
                : !path.Contains(model.FieldSearch, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            if (!model.ChangesOnly || model.FieldSearch.Length > 0 || field.Score > 0.001 || field.TypesChanged || field.SeenBefore != field.SeenAfter)
            {
                results.Add(field);
            }
        }
        model.FieldCount = results.Count;
        model.Fields = results.OrderByDescending(f => f.Score).ThenByDescending(f => f.TypesChanged)
            .ThenBy(f => f.Path).Take(100).ToList();

        if (model.FieldSearch.Length > 0 && model.Fields.Count == 1)
        {
            var field = model.Fields[0];
            field.FirstMissingMessage = MissingExample(first, field.Path);
            field.SecondMissingMessage = MissingExample(second, field.Path);
        }
    }

    private int MissingExample(Report report, string path)
    {
        var examples = new List<int>();
        ReadFields(report, path, examples);
        return examples.FirstOrDefault();
    }

    public IActionResult Error()
    {
        return View();
    }
}
