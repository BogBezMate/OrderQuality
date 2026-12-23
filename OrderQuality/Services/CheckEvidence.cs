using System.Text.Json;
using OrderQuality.Models;

namespace OrderQuality.Services;

public static class CheckEvidence
{
    public static string Describe(RuleResult result, JsonElement root)
    {
        var order = RuleGuide.Child(root, "messageObject");
        var address = RuleGuide.Child(order, "address");
        var delivery = RuleGuide.Child(order, "delivery");
        var lines = RuleGuide.Child(order, "specification");
        var planning = RuleGuide.Child(order, "planning");

        if (result.Rule == OrderChecks.Status)
        {
            return OrderChecks.Show(RuleGuide.Child(order, "statusId"));
        }
        if (!string.IsNullOrWhiteSpace(result.Value))
        {
            return result.Value;
        }
        if (result.Rule == OrderChecks.Geo || result.Rule == OrderChecks.Address && result.Field == "address")
        {
            string coordinates = Pair(address, "latitude", "longitude", " / ");
            if (result.Rule == OrderChecks.Geo)
            {
                return coordinates;
            }
            var street = RuleGuide.Child(address, "name");
            if (OrderChecks.Missing(street))
            {
                street = RuleGuide.Child(address, "streetKLADR");
            }
            return OrderChecks.Show(street) + " · " + coordinates;
        }
        if (result.Rule == OrderChecks.Interval)
        {
            return Pair(delivery, "plannedTimeBegin", "plannedTimeEnd", " → ");
        }
        if (result.Rule == OrderChecks.LineTime && result.Field.EndsWith(".delivery", StringComparison.Ordinal))
        {
            return Pair(Resolve(root, order, result.Field), "plannedTimeBegin", "plannedTimeEnd", " → ");
        }
        if (result.Rule == OrderChecks.Chronology)
        {
            return Pair(delivery, "shippedAt", "deliveredAt", " → ");
        }
        if (result.Rule == OrderChecks.Plan && result.Field == "planning")
        {
            return Pair(planning, "plannedDate", "protocolId", " · ");
        }
        if (result.Rule == OrderChecks.History && result.Outcome == Outcome.Passed)
        {
            return "Текущий и последний статус — " + OrderChecks.StatusLabel(OrderChecks.StatusCode(order));
        }
        if (result.Rule == OrderChecks.Header && result.Field == "messageObject")
        {
            var metadata = RuleGuide.Child(root, "metadata");
            return "ЦО " + OrderChecks.Show(RuleGuide.Child(order, "shopId"))
                + " · оплата " + OrderChecks.Show(RuleGuide.Child(order, "paymentTypeId"))
                + " · " + RuleGuide.Child(order, "stateName").ToString()
                + " · метка " + OrderChecks.Show(RuleGuide.Child(metadata, "integrationTimestamp"));
        }
        if (result.Rule == OrderChecks.Format && result.Field == "ALL_Order")
        {
            var fields = new FieldInspector();
            fields.Inspect(root);
            int count = fields.Fields.Where(field => !OrderChecks.HasOwnCheck(field.Key))
                .Sum(field => field.Value.FormatChecked);
            return $"Значений по схеме: {count}";
        }
        if (result.Field.StartsWith("specification[]", StringComparison.Ordinal) || result.Field == "specification")
        {
            return LineSummary(result.Rule, lines);
        }
        return OrderChecks.Show(Resolve(root, order, result.Field));
    }

    private static string Pair(JsonElement parent, string first, string second, string separator)
    {
        return OrderChecks.Show(RuleGuide.Child(parent, first)) + separator
            + OrderChecks.Show(RuleGuide.Child(parent, second));
    }

    private static string LineSummary(string rule, JsonElement lines)
    {
        if (lines.ValueKind != JsonValueKind.Array)
        {
            return "Список позиций отсутствует";
        }

        int count = lines.GetArrayLength();
        if (rule == OrderChecks.Quantity)
        {
            var values = new List<string>();
            foreach (var line in lines.EnumerateArray().Take(5))
            {
                var quantity = RuleGuide.Child(line, "quantity");
                string value = OrderChecks.Show(quantity);
                if (RuleGuide.Child(line, "statusId").ToString().Equals("80010000000126BB", StringComparison.OrdinalIgnoreCase))
                {
                    value += " (отменена)";
                }
                values.Add(value);
            }
            return "Количество по позициям: " + string.Join(", ", values)
                + (count > values.Count ? $" · ещё {count - values.Count} в JSON" : "");
        }
        if (rule == OrderChecks.Unique)
        {
            var ids = lines.EnumerateArray().Take(2).Select(line => RuleGuide.Child(line, "id").ToString());
            return $"{count} GUID · " + string.Join(", ", ids) + (count > 2 ? " …" : "");
        }
        if (rule == OrderChecks.Reserve)
        {
            var examples = new List<string>();
            int withReserve = 0;
            int position = 0;
            foreach (var line in lines.EnumerateArray())
            {
                position++;
                var reserve = RuleGuide.Child(line, "reserve");
                var quantity = RuleGuide.Child(line, "quantity");
                if (reserve.ValueKind != JsonValueKind.Array || reserve.GetArrayLength() == 0
                    || quantity.ValueKind != JsonValueKind.Number || !quantity.TryGetDecimal(out var ordered)
                    || ordered <= 0
                    || RuleGuide.Child(line, "statusId").ToString().Equals("80010000000126BB", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                withReserve++;
                if (examples.Count >= 3)
                {
                    continue;
                }
                decimal total = 0;
                bool readable = true;
                foreach (var part in reserve.EnumerateArray())
                {
                    var value = RuleGuide.Child(part, "quantity");
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var amount)
                        || amount < 0 || amount > decimal.MaxValue - total)
                    {
                        readable = false;
                        break;
                    }
                    total += amount;
                }
                if (readable)
                {
                    examples.Add($"№{position} — {total} / {ordered}");
                }
            }
            if (examples.Count == 0)
            {
                return $"Позиций с резервом: {withReserve}";
            }
            return "В резерве / заказано · " + string.Join(", ", examples)
                + (withReserve > examples.Count ? $" · ещё {withReserve - examples.Count} в JSON" : "");
        }
        if (rule == OrderChecks.Ship)
        {
            var methods = lines.EnumerateArray().Where(line =>
                    RuleGuide.Child(line, "isService").ValueKind == JsonValueKind.False
                    && !RuleGuide.Child(line, "statusId").ToString().Equals("80010000000126BB", StringComparison.OrdinalIgnoreCase))
                .Take(3).Select(line => OrderChecks.Show(RuleGuide.Child(line, "subdivisionId")) + " / "
                    + OrderChecks.Show(RuleGuide.Child(RuleGuide.Child(line, "delivery"), "methodId")));
            return "Склады и способы по первым товарным позициям: " + string.Join("; ", methods);
        }
        return $"Позиций в сообщении: {count}";
    }

    private static JsonElement Resolve(JsonElement root, JsonElement order, string path)
    {
        var current = order;
        if (path == "messageObject" || path.StartsWith("messageObject.", StringComparison.Ordinal)
            || path.StartsWith("metadata", StringComparison.Ordinal))
        {
            current = root;
        }
        foreach (var segment in path.Split('.'))
        {
            int bracket = segment.IndexOf('[');
            if (bracket < 0)
            {
                current = RuleGuide.Child(current, segment);
                continue;
            }
            current = RuleGuide.Child(current, segment.Substring(0, bracket));
            int close = segment.IndexOf(']', bracket);
            if (current.ValueKind != JsonValueKind.Array || close < 0
                || !int.TryParse(segment.Substring(bracket + 1, close - bracket - 1), out var index)
                || index < 0 || index >= current.GetArrayLength())
            {
                return default;
            }
            current = current[index];
        }
        return current;
    }
}
