using System.Globalization;
using System.Text.Json;
using OrderQuality.Models;

namespace OrderQuality.Services;

public class FieldStat
{
    public int Present { get; set; }
    public int Filled { get; set; }
    public int Invalid { get; set; }
    public HashSet<string> Types { get; } = new();
    public int FirstInvalid { get; set; }
    public int FirstEmpty { get; set; }
    public int FirstPresent { get; set; }
    public int Occurrences { get; set; }
    public int Values { get; set; }
    public int InvalidValues { get; set; }
    public int FormatChecked { get; set; }
    public int Places { get; set; }
}

public class FieldInspector
{
    public Dictionary<string, FieldStat> Fields { get; } = new();
    private readonly Dictionary<string, int> objects = new();
    private readonly Dictionary<string, int> elements = new();
    private bool hasFormatError;
    private readonly Dictionary<string, int> invalidPaths = new();
    private readonly Dictionary<string, int> presentPaths = new();
    private readonly Dictionary<string, int> filledPaths = new();
    private int current;
    private readonly string? onlyPath;

    public FieldInspector(string? onlyPath = null)
    {
        this.onlyPath = onlyPath;
    }
    private int messageId;
    private OrderMessage? message;

    public void Inspect(JsonElement item, OrderMessage? target = null, int id = 0)
    {
        current++;
        message = target;
        messageId = id;
        hasFormatError = false;
        objects[""] = current;
        foreach (var property in item.EnumerateObject())
        {
            Visit(property.Value, property.Name, property.Name);
        }
        if (target != null && !hasFormatError)
        {
            OrderChecks.Add(target, OrderChecks.Format, "ALL_Order", "", Outcome.Passed, "Переданные поля проверены по схеме.");
        }
    }

    private void Visit(JsonElement value, string path, string exact)
    {
        if (onlyPath != null && onlyPath != path && !onlyPath.StartsWith(path + ".", StringComparison.Ordinal)
            && !onlyPath.StartsWith(path + "[]", StringComparison.Ordinal))
        {
            return;
        }
        OrderCatalog.Fields.TryGetValue(path, out string? type);
        bool empty = OrderChecks.Missing(value);
        bool filled = !empty;
        if (value.ValueKind == JsonValueKind.Array)
        {
            filled = value.GetArrayLength() > 0;
        }
        if (value.ValueKind == JsonValueKind.Object)
        {
            filled = value.EnumerateObject().Any();
        }
        string? error = null;
        bool shouldCheck = type != null && (!empty || path.EndsWith("[]"));
        if (shouldCheck)
        {
            error = CheckFormat(type!, value);
        }

        if (message == null && (onlyPath == null || onlyPath == path))
        {
            if (!Fields.TryGetValue(path, out var stat))
            {
                stat = new FieldStat { FirstPresent = messageId };
                Fields.Add(path, stat);
            }
            stat.Occurrences++;
            if (shouldCheck)
            {
                stat.FormatChecked++;
            }
            if (error != null)
            {
                stat.InvalidValues++;
            }
            if (filled)
            {
                stat.Values++;
            }
            if (presentPaths.GetValueOrDefault(path) != current)
            {
                presentPaths[path] = current;
                stat.Present++;
            }
            if (filled && filledPaths.GetValueOrDefault(path) != current)
            {
                filledPaths[path] = current;
                stat.Filled++;
            }
            if (!filled && stat.FirstEmpty == 0)
            {
                stat.FirstEmpty = messageId;
            }
            if (error != null && invalidPaths.GetValueOrDefault(path) != current)
            {
                invalidPaths[path] = current;
                stat.Invalid++;
                if (stat.FirstInvalid == 0)
                {
                    stat.FirstInvalid = messageId;
                }
            }
            if (filled)
            {
                stat.Types.Add(TypeName(value));
            }
        }
        if (message != null && type != null
            && !OrderChecks.HasOwnCheck(path))
        {
            if (error != null)
            {
                hasFormatError = true;
                OrderChecks.Add(message, OrderChecks.Format, exact, OrderChecks.Show(value), Outcome.Failed, error);
            }
        }
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (message == null)
            {
                objects[path] = objects.GetValueOrDefault(path) + 1;
            }
            foreach (var property in value.EnumerateObject())
            {
                Visit(property.Value, path + "." + property.Name, exact + "." + property.Name);
            }
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (message == null)
            {
                elements[path + "[]"] = elements.GetValueOrDefault(path + "[]") + value.GetArrayLength();
            }
            int index = 0;
            foreach (var child in value.EnumerateArray())
            {
                Visit(child, path + "[]", exact + "[" + index + "]");
                index++;
            }
        }
    }

    public FieldStat GetStats(string path)
    {
        var stats = Fields.GetValueOrDefault(path) ?? new FieldStat();
        if (path.EndsWith("[]", StringComparison.Ordinal))
        {
            stats.Places = elements.GetValueOrDefault(path);
        }
        else
        {
            int dot = path.LastIndexOf('.');
            string parent = dot < 0 ? "" : path.Substring(0, dot);
            stats.Places = objects.GetValueOrDefault(parent);
        }
        return stats;
    }

    private static string TypeName(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String: return "строка";
            case JsonValueKind.Number: return "число";
            case JsonValueKind.Object: return "объект";
            case JsonValueKind.Array: return "массив";
            case JsonValueKind.Null: return "null";
            default: return "логическое";
        }
    }

    public static string FormatLabel(string? type)
    {
        return type switch
        {
            "date" => "Дата ГГГГ-ММ-ДД",
            "timestamp" => "Дата и время ISO 8601",
            "instant" => "Дата или дата и время ISO 8601",
            "epoch" => "Метка Unix в миллисекундах",
            "time" => "Время ЧЧ:ММ[:СС]",
            "guid" => "GUID",
            "object" => "Объект JSON",
            "array" => "Массив JSON",
            "number" => "Число",
            "integer" => "Целое число",
            "string" => "Строка",
            "boolean" => "Логическое значение",
            "url" => "Ссылка HTTP(S)",
            "state" => "Состояние сообщения",
            _ => "Формат не задан"
        };
    }

    public static string? CheckFormat(string type, JsonElement value)
    {
        var kind = value.ValueKind;
        switch (type)
        {
            case "array": return kind == JsonValueKind.Array ? null : "Ожидается массив.";
            case "object": return kind == JsonValueKind.Object ? null : "Ожидается объект.";
            case "number": return kind == JsonValueKind.Number && value.TryGetDecimal(out _) ? null : "Ожидается число.";
            case "integer": return kind == JsonValueKind.Number && value.TryGetInt64(out _) ? null : "Ожидается целое число.";
            case "boolean": return kind == JsonValueKind.True || kind == JsonValueKind.False ? null : "Ожидается true или false.";
            case "epoch":
                return kind == JsonValueKind.Number && value.TryGetInt64(out var ms) && ms >= 0 && ms <= 253402300799999
                    ? null : "Ожидается время Unix в миллисекундах.";
        }
        if (kind != JsonValueKind.String)
        {
            return "Ожидается строка.";
        }
        string text = value.GetString()!;
        switch (type)
        {
            case "guid":
                return Guid.TryParseExact(text, "D", out var guid) && guid != Guid.Empty ? null : "Некорректный или нулевой GUID.";
            case "date":
                return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                    ? null : "Ожидается календарная дата ГГГГ-ММ-ДД.";
            case "time":
                return OrderChecks.ReadTime(value, out _) ? null : "Некорректное время.";
            case "timestamp":
                if (text.Length < 16 || !text.Contains('T'))
                {
                    return "Ожидаются дата и время ISO 8601.";
                }
                return value.TryGetDateTimeOffset(out _) ? null : "Ошибка даты и времени ISO 8601.";
            case "instant":
                return value.TryGetDateTimeOffset(out _) ? null : "Ошибка даты или времени ISO 8601.";
            case "url":
                if (!Uri.TryCreate(text, UriKind.Absolute, out var url) || (url.Scheme != "http" && url.Scheme != "https")
                    || !url.Host.Contains('.') || !url.IsWellFormedOriginalString())
                {
                    return "Проверьте ссылку и полное доменное имя.";
                }
                break;
            case "state":
                if (text != "Updated" && text != "Deleted" && text != "PendingProcessing" && text != "ProcessingFailed")
                {
                    return "Неизвестное состояние сообщения.";
                }
                break;
        }
        return null;
    }
}
