using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrderQuality.Models;

namespace OrderQuality.Services;

public class ImportService
{
    public const int MaxMessages = 25000;
    public const int MaxResults = 250000;
    public const long MaxBytes = 50 * 1024 * 1024;
    public const long MaxRequestBytes = MaxBytes + 2 * 1024 * 1024;

    private readonly OrderQualityContext database;

    public ImportService(OrderQualityContext database)
    {
        this.database = database;
    }

    public async Task<int> ImportAsync(Stream input, string name, CancellationToken token)
    {
        int first = FindJsonStart(input);
        if (first != '[' && first != '{')
        {
            throw new InvalidDataException("Нужен объект ALL_Order или массив сообщений.");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var upload = new Upload { FileName = name, CreatedUtc = DateTime.UtcNow };
        database.Uploads.Add(upload);
        await database.SaveChangesAsync(token);
        database.ChangeTracker.Clear();

        int position = 0;
        int pending = 0;
        int results = 0;
        if (first == '[')
        {
            await foreach (var item in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(input, cancellationToken: token))
            {
                position++;
                int count = AddMessage(upload.Id, position, item);
                results += count;
                if (results > MaxResults)
                {
                    throw new InvalidDataException("В файле более 250 000 результатов проверки. Разделите выгрузку по времени.");
                }
                pending += count;
                if (pending >= 2000 || position % 100 == 0)
                {
                    await database.SaveChangesAsync(token);
                    database.ChangeTracker.Clear();
                    pending = 0;
                }
            }
        }
        else
        {
            using var document = await JsonDocument.ParseAsync(input, cancellationToken: token);
            position = 1;
            if (AddMessage(upload.Id, position, document.RootElement) > MaxResults)
            {
                throw new InvalidDataException("Сообщение дало более 250 000 результатов проверки.");
            }
        }

        if (position == 0)
        {
            throw new InvalidDataException("В выгрузке нет сообщений.");
        }
        await database.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        database.ChangeTracker.Clear();
        return upload.Id;
    }

    private static int FindJsonStart(Stream input)
    {
        long start = input.Position;
        int first = input.ReadByte();
        if (first == 239 && input.ReadByte() == 187 && input.ReadByte() == 191)
        {
            start += 3;
        }
        input.Position = start;
        do
        {
            first = input.ReadByte();
        }
        while (first == ' ' || first == '\r' || first == '\n' || first == '\t');

        if (first >= 0)
        {
            input.Position--;
        }
        return first;
    }

    private int AddMessage(int uploadId, int position, JsonElement item)
    {
        if (position > MaxMessages)
        {
            throw new InvalidDataException("В одной выгрузке допустимо до 25 000 сообщений.");
        }
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("messageObject", out var order)
            || order.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"Запись №{position} должна содержать объект messageObject.");
        }

        var message = new OrderMessage
        {
            UploadId = uploadId,
            Position = position,
            OriginalJson = item.GetRawText(),
            SentUtc = OrderChecks.IntegrationTime(item)
        };
        OrderChecks.Check(message, item);
        database.Messages.Add(message);
        return message.Results.Count;
    }
}
