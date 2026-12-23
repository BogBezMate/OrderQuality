using System.Text.Json;
using OrderQuality.Models;
using OrderQuality.Services;
using Xunit;

namespace OrderQuality.Tests;

public class OrderChecksTests
{
    [Fact]
    public void ValidOrderIdPasses()
    {
        var message = Check("""{"id":"a686321f-59e5-4c17-99dc-18b636120891"}""");
        Assert.Contains(message.Results, result => result.Rule == OrderChecks.Identifier && result.Outcome == Outcome.Passed);
    }

    [Fact]
    public void MissingOrderIdFails()
    {
        var message = Check("{}");
        Assert.Contains(message.Results, result => result.Rule == OrderChecks.Identifier && result.Outcome == Outcome.Failed);
    }

    [Fact]
    public void CancelledItemWithZeroQuantityPasses()
    {
        var message = Check("""{"specification":[{"statusId":"80010000000126BB","quantity":0}]}""");
        Assert.Contains(message.Results, result => result.Rule == OrderChecks.Quantity && result.Outcome == Outcome.Passed);
    }

    [Fact]
    public void ActiveItemWithZeroQuantityFails()
    {
        var message = Check("""{"specification":[{"quantity":0}]}""");
        Assert.Contains(message.Results, result => result.Rule == OrderChecks.Quantity && result.Outcome == Outcome.Failed);
    }

    [Fact]
    public void NonIsoDateFailsFormatCheck()
    {
        using var date = JsonDocument.Parse(@"""07.12.2026""");
        Assert.NotNull(FieldInspector.CheckFormat("date", date.RootElement));
    }

    private static OrderMessage Check(string orderJson)
    {
        using var document = JsonDocument.Parse("""{"messageObject":""" + orderJson + "}");
        var message = new OrderMessage();
        OrderChecks.Check(message, document.RootElement);
        return message;
    }
}
