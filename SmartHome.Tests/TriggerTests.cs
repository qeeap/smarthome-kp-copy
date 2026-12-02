using SmartHome.Domain.Entities;
using Xunit;

namespace SmartHome.Tests;

public class TriggerTests
{
    [Fact(DisplayName = "Показание 28 °C не превышает порог 28 °C")]
    public void CheckCondition_ValueEqualToStrictThreshold_ReturnsFalse()
    {
        var trigger = new Trigger { Operator = ">", Threshold = 28 };

        Assert.False(trigger.CheckCondition(28));
    }

    [Fact(DisplayName = "Показание 29 °C превышает порог 28 °C")]
    public void CheckCondition_ValueAboveStrictThreshold_ReturnsTrue()
    {
        var trigger = new Trigger { Operator = ">", Threshold = 28 };

        Assert.True(trigger.CheckCondition(29));
    }
}
