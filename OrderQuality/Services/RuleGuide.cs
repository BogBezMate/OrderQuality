using System.Text.Json;
using OrderQuality.Models;

namespace OrderQuality.Services;

public record RuleGuideEntry(string Id, string Name, string Fields, string Applies, string Criteria);

public static class RuleGuide
{
    public static readonly RuleGuideEntry[] All =
    {
        new("identifier", OrderChecks.Identifier, "id", "Каждое сообщение.", "Должен быть GUID заказа формата D, отличный от нулевого GUID."),
        new("number", OrderChecks.Number, "number", "Каждое сообщение.", "Должна быть непустая строка."),
        new("quantity", OrderChecks.Quantity, "specification[].quantity, specification[].statusId",
            "По каждой позиции. Без массива позиций проверить количество нельзя.",
            "Число больше нуля. Ноль допустим при коде отмены 80010000000126BB. Отрицательное и отсутствующее количество считаются нарушениями."),
        new("order-interval", OrderChecks.Interval, "delivery.plannedTimeBegin, delivery.plannedTimeEnd",
            "Передана хотя бы одна граница планового интервала заказа.",
            "В пределах суток конец должен быть позже начала. При одной границе сравнение невозможно. Неправильный формат времени отображается в проверке форматов."),
        new("chronology", OrderChecks.Chronology, "delivery.shippedAt, delivery.deliveredAt, statusId",
            "Передано поле фактической даты либо статус заказа «Отгрузка завершена» или «Выполнен».",
            "Доставка не может быть раньше отгрузки. Для сравнения нужны обе фактические даты. Плановая дата не используется в этом сравнении."),
        new("status", OrderChecks.Status, "statusId", "Каждое сообщение.",
            "Код заказа сопоставляется со справочником OMS Monitoring. Для отсутствующего или незнакомого кода результат «Не проверено»."),
        new("header", OrderChecks.Header, "metadata.integrationTimestamp, shopId, managerId, paymentTypeId, stateName, organization.clientId",
            "Каждое сообщение.", "Все перечисленные реквизиты должны быть заполнены. Их формат проверяется отдельным правилом."),
        new("format", OrderChecks.Format, "Поля по схеме сообщения ALL_Order, включая вложенные объекты и массивы",
            "Передано значение известного поля. Пустые необязательные значения обычно пропускаются.",
            "Проверяются тип JSON, даты, время, GUID и ссылки по схеме. Формат календарной даты — ГГГГ-ММ-ДД. Поля с отдельным правилом проверяются в нём."),
        new("items", OrderChecks.Items, "specification[].id, nomenclatureId, isService, price, totalAmount, promotion, reserve",
            "Есть позиции заказа.",
            "У позиции должны быть заполнены идентификаторы, признак услуги, цена и сумма. У переданных скидок и резервов должны быть идентификаторы и значения."),
        new("duplicates", OrderChecks.Unique, "specification[].id", "У сообщения есть позиции.",
            "GUID позиции не должен повторяться внутри одного сообщения. При неполных или некорректных GUID проверка уникальности может быть неполной."),
        new("reserve", OrderChecks.Reserve, "specification[].quantity, specification[].reserve[].quantity",
            "У неотменённой позиции есть резерв и корректное количество товара.",
            "Суммарный резерв по позиции должен быть не больше заказанного количества. Если резерв нельзя подсчитать, результат «Не проверено»."),
        new("geo", OrderChecks.Geo, "address.latitude, address.longitude", "Передана хотя бы одна координата.",
            "Широта от −90 до 90, долгота от −180 до 180. Пара 0, 0 считается нарушением. Для сравнения нужны обе координаты."),
        new("shipping", OrderChecks.Ship, "specification[].delivery.methodId, specification[].subdivisionId",
            "Сообщение Updated по заказу на этапе оформления, обработки или планирования содержит активный товар.",
            "У каждой применимой товарной позиции должны быть назначены склад и способ доставки. Услуги и отменённые позиции исключаются."),
        new("plan", OrderChecks.Plan, "planning.plannedDate, planning.protocolId",
            "Сообщение Updated по заказу на этапе оформления, обработки или планирования содержит активный товар.",
            "Ожидаются плановая дата и идентификатор протокола. Формат каждого значения проверяется отдельно."),
        new("address", OrderChecks.Address, "address.name / streetKLADR, address.latitude, address.longitude",
            "На этапе оформления, обработки или планирования товар требует доставки по адресу.",
            "Нужны адрес или код улицы и обе координаты. Для самовывоза, ПВЗ и учтённого опта без схемы маркетплейса адрес не проверяется."),
        new("pickup-point", OrderChecks.Station, "delivery.pvzCode, specification[].delivery.methodId",
            "Для активного товара на этапе оформления, обработки или планирования указан способ доставки до ПВЗ.",
            "Код ПВЗ должен быть заполнен. Когда поле не пришло в снимке, результат «Не проверено»."),
        new("line-interval", OrderChecks.LineTime, "specification[].delivery.plannedTimeBegin, plannedTimeEnd",
            "В позиции передана хотя бы одна граница планового интервала.",
            "В пределах суток конец должен быть позже начала. Если одной границы нет, результат «Не проверено»."),
        new("history", OrderChecks.History, "statusId, statusHistory[].changeDate, statusHistory[].newStatusId",
            "Присутствуют текущий статус и непустая история.",
            "Текущий код сравнивается с последним статусом по времени. При неполной истории или разных статусах на одну дату результат «Не проверено»."),
        new("created", OrderChecks.Creation, "createdAt", "Каждое сообщение.",
            "Дата и время ISO 8601, год не раньше 2000.")
    };

    public static RuleGuideEntry? Find(string name)
    {
        return All.FirstOrDefault(rule => rule.Name == name);
    }

    public static string SkipReason(string rule, JsonElement root, bool hasNewChecks)
    {
        if (!hasNewChecks)
        {
            return "Это сохранённый результат старой версии. Для проверки этого правила заново запусти проверку выгрузки.";
        }
        var order = Child(root, "messageObject");
        var delivery = Child(order, "delivery");
        var lines = Child(order, "specification");
        string code = OrderChecks.StatusCode(order);
        string stage = OrderChecks.StatusLabel(code);
        string state = Child(order, "stateName").ToString();
        switch (rule)
        {
            case OrderChecks.Interval:
                if (Child(delivery, "plannedTimeBegin").ValueKind == JsonValueKind.Undefined
                    && Child(delivery, "plannedTimeEnd").ValueKind == JsonValueKind.Undefined)
                {
                    return "В заказе нет полей начала и конца планового интервала.";
                }
                return "Порядок времени не сравнивался. Проверь результаты форматной проверки границ интервала.";
            case OrderChecks.Chronology:
                if (Child(delivery, "shippedAt").ValueKind == JsonValueKind.Undefined
                    && Child(delivery, "deliveredAt").ValueKind == JsonValueKind.Undefined
                    && code != "8001000000000154" && code != "8001000000000118")
                {
                    return $"Для статуса «{stage}» не передано ни одного поля фактической даты.";
                }
                return "Хронология не сравнивалась. Проверь результаты форматной проверки фактических дат.";
            case OrderChecks.Items:
            case OrderChecks.Unique:
                return "Для проверки нужны позиции заказа.";
            case OrderChecks.Reserve:
                return "Нет неотменённой позиции с допустимым количеством и переданным резервом, который можно проверить.";
            case OrderChecks.Geo:
                if (OrderChecks.Missing(Child(Child(order, "address"), "latitude"))
                    && OrderChecks.Missing(Child(Child(order, "address"), "longitude")))
                {
                    return "В сообщении нет координат.";
                }
                return "Координаты не сравнивались с диапазоном. Проверь результаты проверки формата.";
            case OrderChecks.Ship:
            case OrderChecks.Plan:
            case OrderChecks.Address:
            case OrderChecks.Station:
                if (state != "Updated" || !OrderChecks.IsRegistrationStatus(code) || !HasActiveGoods(lines))
                {
                    return $"Правило ожидает снимок Updated с активным товаром на этапе оформления, обработки или планирования. Статус в сообщении — «{stage}».";
                }
                if (rule == OrderChecks.Address)
                {
                    return "В этом заказе нет применимой доставки по адресу или действует исключение для опта.";
                }
                if (rule == OrderChecks.Station)
                {
                    return "У применимых товарных позиций не указан способ доставки до ПВЗ.";
                }
                break;
            case OrderChecks.LineTime:
                if (lines.ValueKind == JsonValueKind.Array && lines.EnumerateArray().Any(line =>
                    Child(Child(line, "delivery"), "plannedTimeBegin").ValueKind != JsonValueKind.Undefined
                    || Child(Child(line, "delivery"), "plannedTimeEnd").ValueKind != JsonValueKind.Undefined))
                {
                    return "Интервалы не сравнивались. Проверь результаты проверки формата времени.";
                }
                return "В позициях заказа не переданы границы планового интервала.";
            case OrderChecks.History:
                return "Не передан текущий статус или нет записей в истории статусов.";
        }
        return "В сохранённом результате для этого правила нет отдельной проверки.";
    }

    private static bool HasActiveGoods(JsonElement lines)
    {
        return lines.ValueKind == JsonValueKind.Array && lines.EnumerateArray().Any(line =>
            Child(line, "isService").ValueKind == JsonValueKind.False
            && !Child(line, "statusId").ToString().Equals("80010000000126BB", StringComparison.OrdinalIgnoreCase));
    }

    public static JsonElement Child(JsonElement parent, string name)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value))
        {
            return value;
        }
        return default;
    }
}
