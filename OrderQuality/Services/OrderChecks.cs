using System.Globalization;
using System.Text.Json;
using OrderQuality.Models;

namespace OrderQuality.Services;

public static class OrderChecks
{
    public const string Identifier = "Идентификатор заказа";
    public const string Number = "Номер заказа";
    public const string Quantity = "Количество товара";
    public const string Interval = "Интервал доставки";
    public const string Chronology = "Отгрузка и доставка";
    public const string Status = "Статус заказа";
    public const string Header = "Реквизиты сообщения";
    public const string Format = "Типы и форматы полей";
    public const string Items = "Реквизиты позиций";
    public const string Unique = "Повторы позиций";
    public const string Reserve = "Резерв сверх количества";
    public const string Geo = "Координаты";
    public const string Ship = "Способ и склад отгрузки";
    public const string Plan = "Плановая дата и протокол";
    public const string Address = "Адрес для доставки";
    public const string Station = "Код пункта выдачи";
    public const string LineTime = "Интервал позиции";
    public const string History = "История статусов";
    public const string Creation = "Дата создания";

    public static readonly string[] Rules =
    {
        Identifier, Number, Quantity, Interval, Chronology, Status, Header, Format, Items,
        Unique, Reserve, Geo, Ship, Plan, Address, Station, LineTime, History, Creation
    };

    private static readonly HashSet<string> Registration = new()
    {
        "C0008686474408E5", "8001000000003657", "8001000000003658", "800100000000365A",
        "8001000000001500", "8001000000001501", "8001000000003143",
        "800100000000011F", "8001000000000120", "80010000000020B8"
    };

    private static readonly HashSet<string> PickupPoints = new()
    {
        "80010000004540B6", "80010000004635E9", "800100000045E1C9",
        "80010000004658EC", "80010000004658EA", "800100000045A188"
    };

    private static readonly HashSet<string> Pickup = new()
    {
        "800100000044DD30", "800100000044D155", "800100000044F11F",
        "800100000000768F", "800100000045BFC7", "8001000000001A72", "80010000004548EA"
    };

    public static IEnumerable<string> RegistrationStatusCodes => Registration;

    public static bool IsRegistrationStatus(string code)
    {
        return Registration.Contains(code);
    }

    public static bool HasOwnCheck(string path)
    {
        return path == "messageObject.id" || path == "messageObject.number"
            || path == "messageObject.specification[].quantity" || path == "messageObject.createdAt"
            || path == "messageObject.statusId" || path == "messageObject.specification";
    }

    public static void Check(OrderMessage message, JsonElement item)
    {
        var order = item.GetProperty("messageObject");
        var id = Field(order, "id");
        if (FieldInspector.CheckFormat("guid", id) == null)
        {
            message.OrderId = Guid.Parse(id.GetString()!).ToString();
            Add(message, Identifier, "id", Show(id), Outcome.Passed, "GUID заказа заполнен.");
        }
        else
        {
            Add(message, Identifier, "id", Show(id), Outcome.Failed, "Нужен корректный непустой GUID заказа.");
        }

        var number = Field(order, "number");
        if (number.ValueKind == JsonValueKind.String && !Missing(number))
        {
            message.Number = number.GetString()!.Trim();
            Add(message, Number, "number", Show(number), Outcome.Passed, "Номер заполнен.");
        }
        else
        {
            Add(message, Number, "number", Show(number), Outcome.Failed, "Укажите номер заказа текстом.");
        }

        var status = Field(order, "statusId");
        string code = StatusCode(order);
        if (Missing(status))
        {
            Add(message, Status, "statusId", "", Outcome.Unknown, "Статус не передан. Проверки по этапу пропущены.");
        }
        else if (OrderCatalog.Statuses.TryGetValue(code, out var name))
        {
            Add(message, Status, "statusId", code, Outcome.Passed, name);
        }
        else
        {
            Add(message, Status, "statusId", code, Outcome.Unknown, "Кода нет в сохранённом справочнике. Проверьте источник.");
        }

        var created = Field(order, "createdAt");
        if (FieldInspector.CheckFormat("timestamp", created) != null || created.GetDateTimeOffset().Year < 2000)
        {
            Add(message, Creation, "createdAt", Show(created), Outcome.Failed, "Требуется дата и время ISO 8601 с 2000 года.");
        }
        else
        {
            Add(message, Creation, "createdAt", Show(created), Outcome.Passed, "Дата создания заполнена.");
        }

        var inspector = new FieldInspector();
        inspector.Inspect(item, message);
        Require(message, Header, "metadata.integrationTimestamp", Field(Field(item, "metadata"), "integrationTimestamp"));
        foreach (var key in new[] { "shopId", "managerId", "paymentTypeId", "stateName" })
        {
            Require(message, Header, key, Field(order, key));
        }
        Require(message, Header, "organization.clientId", Field(Field(order, "organization"), "clientId"));
        Confirm(message, Header, "messageObject", "Основные реквизиты переданы.");
        var delivery = Field(order, "delivery");
        CheckInterval(message, delivery, Interval, "delivery");
        CheckDates(message, delivery, code);
        CheckCoordinates(message, Field(order, "address"));
        CheckHistory(message, order, code);
        bool registration = IsRegistrationStatus(code) && Field(order, "stateName").ToString() == "Updated";
        CheckLines(message, order, registration);
        foreach (string rule in Rules)
        {
            if (message.Results.Any(r => r.Rule == rule && r.Outcome != Outcome.Passed))
            {
                var success = message.Results.FirstOrDefault(r => r.Rule == rule && r.Outcome == Outcome.Passed);
                if (success != null)
                {
                    message.Results.Remove(success);
                }
            }
        }
    }

    private static void CheckLines(OrderMessage message, JsonElement order, bool registration)
    {
        var lines = Field(order, "specification");
        if (lines.ValueKind != JsonValueKind.Array || lines.GetArrayLength() == 0)
        {
            var outcome = Missing(lines) || lines.ValueKind == JsonValueKind.Array ? Outcome.Unknown : Outcome.Failed;
            Add(message, Quantity, "specification", Show(lines), outcome, "Нужен массив позиций для проверки количества.");
            return;
        }
        var ids = new HashSet<Guid>();
        int position = 0;
        int activeCount = 0;
        int validIds = 0;
        bool needsAddress = false;
        bool needsPoint = false;
        foreach (var line in lines.EnumerateArray())
        {
            string path = $"specification[{position}]";
            position++;
            if (line.ValueKind != JsonValueKind.Object)
            {
                Add(message, Items, path, Show(line), Outcome.Failed, "Нужен объект позиции.");
                continue;
            }
            foreach (string key in new[] { "id", "nomenclatureId", "isService", "price", "totalAmount" })
            {
                Require(message, Items, path + "." + key, Field(line, key));
            }
            var lineId = Field(line, "id");
            if (Guid.TryParseExact(lineId.ToString(), "D", out var guid) && guid != Guid.Empty)
            {
                validIds++;
                if (!ids.Add(guid))
                {
                    Add(message, Unique, path + ".id", Show(lineId), Outcome.Failed, "GUID встречается в нескольких позициях сообщения.");
                }
            }
            foreach (var group in new[] { "reserve", "promotion" })
            {
                var array = Field(line, group);
                if (array.ValueKind == JsonValueKind.Array)
                {
                    int index = 0;
                    foreach (var part in array.EnumerateArray())
                    {
                        string key = group == "reserve" ? "MOLId" : "id";
                        string amount = group == "reserve" ? "quantity" : "discountAmount";
                        string prefix = $"{path}.{group}[{index}].";
                        Require(message, Items, prefix + key, Field(part, key));
                        Require(message, Items, prefix + amount, Field(part, amount));
                        index++;
                    }
                }
            }
            bool cancelled = Field(line, "statusId").ToString().Equals("80010000000126BB", StringComparison.OrdinalIgnoreCase);
            var quantity = Field(line, "quantity");
            if (quantity.ValueKind != JsonValueKind.Number || !quantity.TryGetDecimal(out decimal count)
                || count < 0 || (count == 0 && !cancelled))
            {
                Add(message, Quantity, path + ".quantity", Show(quantity), Outcome.Failed,
                    "Количество должно быть положительным. Ноль допустим при отмене позиции.");
            }
            else if (!cancelled)
            {
                CheckReserve(message, line, path, count);
            }

            var delivery = Field(line, "delivery");
            CheckInterval(message, delivery, LineTime, path + ".delivery");
            if (cancelled || Field(line, "isService").ValueKind != JsonValueKind.False || !registration)
            {
                continue;
            }
            activeCount++;
            var method = Field(delivery, "methodId");
            var warehouse = Field(line, "subdivisionId");
            if (!Assigned(method))
            {
                Add(message, Ship, path + ".delivery.methodId", Show(method), Outcome.Failed, "У товара не указан способ доставки.");
            }
            else
            {
                string methodId = method.ToString().ToUpperInvariant();
                if (PickupPoints.Contains(methodId))
                {
                    needsPoint = true;
                }
                else if (!Pickup.Contains(methodId))
                {
                    needsAddress = true;
                }
            }
            if (!Assigned(warehouse))
            {
                Add(message, Ship, path + ".subdivisionId", Show(warehouse), Outcome.Failed, "У товара не указан склад.");
            }
        }

        Confirm(message, Items, "specification", "Реквизиты позиций заполнены.");
        if (validIds == position)
        {
            Confirm(message, Unique, "specification[].id", "Идентификаторы не повторяются.");
        }
        else if (!message.Results.Any(r => r.Rule == Unique))
        {
            Add(message, Unique, "specification[].id", "", Outcome.Unknown, "Не все позиции имеют корректный GUID.");
        }
        if (lines.EnumerateArray().All(l => l.ValueKind == JsonValueKind.Object))
        {
            Confirm(message, Quantity, "specification[].quantity", "Количество допустимо с учётом отменённых позиций.");
        }
        if (activeCount == 0)
        {
            return;
        }
        Confirm(message, Ship, "specification", "Для товаров указаны способ и склад.");
        var planning = Field(order, "planning");
        Require(message, Plan, "planning.plannedDate", Field(planning, "plannedDate"));
        Require(message, Plan, "planning.protocolId", Field(planning, "protocolId"));
        Confirm(message, Plan, "planning", "Плановая дата и идентификатор протокола переданы.");

        var point = Field(Field(order, "delivery"), "pvzCode");
        if (needsPoint)
        {
            if (point.ValueKind == JsonValueKind.Undefined)
            {
                Add(message, Station, "delivery.pvzCode", Show(point), Outcome.Unknown, "Код ПВЗ отсутствует в снимке.");
            }
            else
            {
                Require(message, Station, "delivery.pvzCode", point);
                Confirm(message, Station, "delivery.pvzCode", "Код ПВЗ указан.");
            }
        }
        bool wholesale = OrderCatalog.Wholesale.Contains(Field(order, "shopId").ToString())
            && Missing(Field(order, "fulfillmentModelId"));
        if (needsAddress && !wholesale)
        {
            var address = Field(order, "address");
            if (Missing(Field(address, "name")) && Missing(Field(address, "streetKLADR")))
            {
                Add(message, Address, "address", "", Outcome.Failed, "Укажите адрес или код улицы для доставки.");
            }
            Require(message, Address, "address.latitude", Field(address, "latitude"));
            Require(message, Address, "address.longitude", Field(address, "longitude"));
            Confirm(message, Address, "address", "Адрес и координаты заполнены.");
        }
    }

    private static void CheckReserve(OrderMessage message, JsonElement line, string path, decimal count)
    {
        var reserves = Field(line, "reserve");
        if (reserves.ValueKind != JsonValueKind.Array || reserves.GetArrayLength() == 0)
        {
            return;
        }
        decimal sum = 0;
        foreach (var reserve in reserves.EnumerateArray())
        {
            var qty = Field(reserve, "quantity");
            if (qty.ValueKind != JsonValueKind.Number || !qty.TryGetDecimal(out var value) || value < 0)
            {
                Add(message, Reserve, path + ".reserve", "", Outcome.Unknown, "Не удалось подсчитать сумму резервов.");
                return;
            }
            if (value > decimal.MaxValue - sum)
            {
                Add(message, Reserve, path + ".reserve", "", Outcome.Failed, "Сумма резервов превышает допустимое число.");
                return;
            }
            sum += value;
        }
        if (sum > count)
        {
            Add(message, Reserve, path + ".reserve", sum.ToString(), Outcome.Failed, $"В резерве больше, чем заказано ({count}).");
        }
        else
        {
            Confirm(message, Reserve, "specification[].reserve", "Резерв в пределах количества.");
        }
    }

    private static void CheckHistory(OrderMessage message, JsonElement order, string code)
    {
        var history = Field(order, "statusHistory");
        if (history.ValueKind != JsonValueKind.Array || history.GetArrayLength() == 0 || code.Length == 0)
        {
            return;
        }
        DateTimeOffset? latest = null;
        var statuses = new HashSet<string>();
        foreach (var change in history.EnumerateArray())
        {
            if (!ReadDate(Field(change, "changeDate"), out var time) || Missing(Field(change, "newStatusId")))
            {
                Add(message, History, "statusHistory", "", Outcome.Unknown, "Недостаточно данных для определения последнего статуса.");
                return;
            }
            if (latest == null || time > latest)
            {
                latest = time;
                statuses.Clear();
            }
            if (time == latest)
            {
                statuses.Add(Field(change, "newStatusId").ToString().ToUpperInvariant());
            }
        }
        if (statuses.Count > 1)
        {
            Add(message, History, "statusHistory", "", Outcome.Unknown, "Разные статусы с одинаковым временем.");
        }
        else if (!statuses.Contains(code))
        {
            Add(message, History, "statusId", code, Outcome.Failed, "Последний статус в истории: " + statuses.First());
        }
        else
        {
            Confirm(message, History, "statusHistory", "Статус совпадает с историей.");
        }
    }

    private static void CheckCoordinates(OrderMessage message, JsonElement address)
    {
        var lat = Field(address, "latitude");
        var lon = Field(address, "longitude");
        if (Missing(lat) && Missing(lon))
        {
            return;
        }
        if (Missing(lat) || Missing(lon))
        {
            Add(message, Geo, "address", "", Outcome.Unknown, "Передана только одна координата.");
            return;
        }
        if (lat.ValueKind != JsonValueKind.Number || lon.ValueKind != JsonValueKind.Number
            || !lat.TryGetDecimal(out var x) || !lon.TryGetDecimal(out var y))
        {
            return;
        }
        if (x < -90 || x > 90 || y < -180 || y > 180 || (x == 0 && y == 0))
        {
            Add(message, Geo, "address", x + ", " + y, Outcome.Failed, "Координаты вне диапазона или указана пара 0, 0.");
        }
        else
        {
            Confirm(message, Geo, "address", "Координаты в допустимых пределах.");
        }
    }

    private static void CheckInterval(OrderMessage message, JsonElement delivery, string rule, string path)
    {
        var start = Field(delivery, "plannedTimeBegin");
        var end = Field(delivery, "plannedTimeEnd");
        if (start.ValueKind == JsonValueKind.Undefined && end.ValueKind == JsonValueKind.Undefined)
        {
            return;
        }
        if (Missing(start) || Missing(end))
        {
            Add(message, rule, path, "", Outcome.Unknown, "Для сравнения нужны обе границы интервала.");
        }
        else if (ReadTime(start, out var from) && ReadTime(end, out var to))
        {
            if (to <= from)
            {
                Add(message, rule, path, Show(start) + " → " + Show(end), Outcome.Failed, "В пределах суток конец должен быть позже начала.");
            }
            else
            {
                Confirm(message, rule, path, "Порядок времени верный.");
            }
        }
    }

    public static bool ReadTime(JsonElement value, out TimeOnly time)
    {
        string[] formats = { "HH:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF" };
        time = default;
        return value.ValueKind == JsonValueKind.String
            && TimeOnly.TryParseExact(value.GetString(), formats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out time);
    }

    private static void CheckDates(OrderMessage message, JsonElement delivery, string code)
    {
        var shipment = Field(delivery, "shippedAt");
        var arrival = Field(delivery, "deliveredAt");
        bool shippedStatus = code == "8001000000000154" || code == "8001000000000118";
        if (!shippedStatus && shipment.ValueKind == JsonValueKind.Undefined && arrival.ValueKind == JsonValueKind.Undefined)
        {
            return;
        }
        string path = "delivery.shippedAt / deliveredAt";
        if (Missing(shipment) || Missing(arrival))
        {
            Add(message, Chronology, path, "", Outcome.Unknown, "Фактические даты отгрузки и доставки не переданы полностью. Плановые даты их не заменяют.");
        }
        else if (ReadDate(shipment, out var shipped) && ReadDate(arrival, out var delivered))
        {
            if (delivered < shipped)
            {
                Add(message, Chronology, path, Show(shipment) + " → " + Show(arrival), Outcome.Failed, "Доставка раньше отгрузки.");
            }
            else
            {
                Confirm(message, Chronology, path, "Даты согласованы.");
            }
        }
    }

    public static DateTime? IntegrationTime(JsonElement item)
    {
        var value = Field(Field(item, "metadata"), "integrationTimestamp");
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long milliseconds)
            && milliseconds >= 0 && milliseconds <= 253402300799999)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime;
        }
        return null;
    }

    public static string StatusCode(JsonElement order)
    {
        return Field(order, "statusId").ToString().Trim().ToUpperInvariant();
    }

    public static string StatusLabel(string code)
    {
        if (code == "not-checked")
        {
            return "Повторите проверку";
        }
        if (code.Length == 0)
        {
            return "Без статуса";
        }
        return OrderCatalog.Statuses.GetValueOrDefault(code, code);
    }

    private static bool ReadDate(JsonElement value, out DateTimeOffset date)
    {
        date = default;
        return value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out _)
            && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out date);
    }

    private static JsonElement Field(JsonElement parent, string name)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value))
        {
            return value;
        }
        return default;
    }

    public static bool Missing(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Null || value.ValueKind == JsonValueKind.Undefined
            || value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString());
    }

    public static string Show(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            return "Поле отсутствует";
        }
        var text = value.GetRawText();
        return text.Length <= 140 ? text : text.Substring(0, 140) + "…";
    }

    private static bool Assigned(JsonElement value)
    {
        return !Missing(value) && value.ToString() != "8000000000000000";
    }

    private static void Require(OrderMessage message, string rule, string path, JsonElement value)
    {
        if (Missing(value))
        {
            Add(message, rule, path, Show(value), Outcome.Failed, "Пропущено обязательное поле.");
        }
    }

    private static void Confirm(OrderMessage message, string rule, string path, string reason)
    {
        if (!message.Results.Any(r => r.Rule == rule))
        {
            Add(message, rule, path, "", Outcome.Passed, reason);
        }
    }

    public static void Add(OrderMessage message, string rule, string field, string value, Outcome outcome, string reason)
    {
        message.Results.Add(new RuleResult
        {
            Rule = rule,
            Field = field,
            Value = value,
            Outcome = outcome,
            Explanation = reason
        });
    }
}
